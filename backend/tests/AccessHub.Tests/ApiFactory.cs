using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace AccessHub.Tests;

/// <summary>
/// Hosts the real application pipeline against a throwaway SQLite file. Tests go through HTTP, so
/// authorization, status-code mapping and the database constraints are all exercised for real —
/// a mocked repository would prove none of the three rules this assessment cares about.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"accesshub-test-{Guid.NewGuid():N}.db");

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = $"Data Source={_dbPath};Default Timeout=30"
            }));

        return base.CreateHost(builder);
    }

    /// <summary>A client that presents itself as the given seeded user.</summary>
    public HttpClient ClientAs(string email)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Email", email);
        return client;
    }

    public async Task<int> ApplicationIdAsync(string name)
    {
        var apps = await ClientAs(Users.Erin).GetFromJsonAsync<List<ApplicationResponse>>("/api/applications");
        return apps!.Single(a => a.Name == name).Id;
    }

    public Task InitializeAsync()
    {
        // Touching the server forces startup, which runs the migration and the seed.
        _ = Server;
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        TryDeleteDatabase();
    }

    private void TryDeleteDatabase()
    {
        foreach (var path in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // A still-pooled connection can hold the file briefly; the temp folder gets it later.
            }
        }
    }

    public sealed record ApplicationResponse(int Id, string Name, string SystemOwnerName);
}

public static class Users
{
    public const string Alice = "alice@example.local";
    public const string Bob = "bob@example.local";
    public const string Carol = "carol@example.local";
    public const string Dana = "dana@example.local";
    public const string Erin = "erin@example.local";
}

public sealed record AccessRequestResponse(
    int Id,
    string ClientRequestId,
    string RequesterName,
    string RequesterEmail,
    string ApplicationName,
    string Environment,
    string AccessLevel,
    string Justification,
    string Status,
    bool IsHighRisk,
    string PolicyVersion,
    int Version,
    string? DecisionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    List<AuditEventResponse>? AuditEvents);

public sealed record AuditEventResponse(
    int Id,
    string EventType,
    string ActorName,
    string? FromStatus,
    string ToStatus,
    string? Reason,
    DateTimeOffset CreatedAt);
