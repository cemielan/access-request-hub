using System.Text.Json;
using System.Text.Json.Serialization;
using AccessHub.Api.Api;
using AccessHub.Api.Data;
using AccessHub.Api.Domain;
using AccessHub.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
                       ?? "Data Source=accesshub.db";

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddScoped<AccessRequestService>();
builder.Services.AddProblemDetails();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

// The frontend runs on its own origin in development.
const string DevCors = "dev-cors";
builder.Services.AddCors(o => o.AddPolicy(DevCors, p => p
    .WithOrigins("http://localhost:3000", "http://127.0.0.1:3000")
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseCors(DevCors);

// Business-rule failures arrive here as ApiException and leave as RFC 7807 ProblemDetails,
// so the client can branch on status alone: 400 validation, 403 forbidden, 404 missing, 409 conflict.
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    var error = feature?.Error;

    var (status, title, detail) = error switch
    {
        ApiException api => (api.StatusCode, api.Title, api.Message),
        _ => (StatusCodes.Status500InternalServerError, "Unexpected error",
              "The request could not be processed.")
    };

    if (status == StatusCodes.Status500InternalServerError)
    {
        app.Logger.LogError(error, "Unhandled error on {Method} {Path}.",
            context.Request.Method, context.Request.Path);
    }

    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = context.Request.Path
    });
}));

// Simulated authentication: the header names the user, the database decides whether they exist.
// Replacing this with a real token check is a change to this middleware alone; every authorization
// rule downstream already works from the resolved User entity.
app.Use(async (context, next) =>
{
    var email = context.Request.Headers["X-User-Email"].ToString();
    if (!string.IsNullOrWhiteSpace(email))
    {
        var db = context.RequestServices.GetRequiredService<AppDbContext>();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email.Trim());
        if (user is not null)
        {
            context.Items[HttpContextExtensions.Key] = user;
        }
    }

    await next();
});

var api = app.MapGroup("/api");

api.MapGet("/users", async (AppDbContext db) =>
    Results.Ok((await db.Users.OrderBy(u => u.Email).ToListAsync()).Select(u => u.ToDto())));

api.MapGet("/users/me", async (HttpContext ctx, AppDbContext db) =>
{
    var me = ctx.CurrentUser();
    var isManager = await db.Users.AnyAsync(u => u.ManagerId == me.Id);
    var owned = await db.Applications
        .Where(a => a.SystemOwnerId == me.Id)
        .Select(a => a.Name)
        .ToListAsync();

    return Results.Ok(new CurrentUserDto(me.Id, me.Email, me.DisplayName, me.IsAuditor, isManager, owned));
});

api.MapGet("/applications", async (AppDbContext db) =>
    Results.Ok((await db.Applications
            .Include(a => a.SystemOwner)
            .OrderBy(a => a.Name)
            .ToListAsync())
        .Select(a => a.ToDto())));

api.MapPost("/access-requests", async (
    HttpContext ctx, CreateAccessRequestDto dto, AccessRequestService service) =>
{
    var (request, created) = await service.CreateAsync(ctx.CurrentUser(), dto);

    // A replay returns 200 with the original request; only the first call returns 201.
    return created
        ? Results.Created($"/api/access-requests/{request.Id}", request)
        : Results.Ok(request);
});

api.MapGet("/access-requests", async (
    HttpContext ctx, AccessRequestService service, string? scope) =>
{
    var me = ctx.CurrentUser();
    return Results.Ok(scope == "all"
        ? await service.ListAllAsync(me)
        : await service.ListForRequesterAsync(me));
});

api.MapGet("/access-requests/{id:int}", async (HttpContext ctx, int id, AccessRequestService service) =>
    Results.Ok(await service.GetAsync(ctx.CurrentUser(), id)));

api.MapGet("/approvals/inbox", async (HttpContext ctx, AccessRequestService service) =>
    Results.Ok(await service.InboxAsync(ctx.CurrentUser())));

api.MapPost("/access-requests/{id:int}/approve", async (
        HttpContext ctx, int id, DecisionDto dto, AccessRequestService service) =>
    Results.Ok(await service.ApproveAsync(ctx.CurrentUser(), id, dto)));

api.MapPost("/access-requests/{id:int}/reject", async (
        HttpContext ctx, int id, DecisionDto dto, AccessRequestService service) =>
    Results.Ok(await service.RejectAsync(ctx.CurrentUser(), id, dto)));

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Migrate and seed on startup so a fresh clone needs one command, not three.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await Seeder.SeedAsync(db);
}

app.Run();

public static class HttpContextExtensions
{
    public const string Key = "CurrentUser";

    /// <summary>
    /// The resolved caller, or 401 if the header named nobody. Authorization decisions are made
    /// from this entity, never from anything in the request payload.
    /// </summary>
    public static User CurrentUser(this HttpContext ctx) =>
        ctx.Items[Key] as User
        ?? throw new ApiException(StatusCodes.Status401Unauthorized, "Not authenticated",
            "Send a seeded user's address in the X-User-Email header.");
}

/// <summary>Exposed so the integration tests can host the same pipeline.</summary>
public partial class Program;
