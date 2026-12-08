using System.Net;
using System.Net.Http.Json;

namespace AccessHub.Tests;

public sealed class ValidationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    public static TheoryData<string, string, string, string> InvalidPayloads() => new()
    {
        { "", "NonProduction", "Read", "A justification is still needed." },
        { Guid.NewGuid().ToString(), "NonProduction", "Read", "   " },
        { Guid.NewGuid().ToString(), "Staging", "Read", "Unknown environment." },
        { Guid.NewGuid().ToString(), "NonProduction", "Superuser", "Unknown access level." }
    };

    [Theory]
    [MemberData(nameof(InvalidPayloads))]
    public async Task InvalidPayloads_Are400(
        string clientRequestId, string environment, string accessLevel, string justification)
    {
        var crm = await factory.ApplicationIdAsync("CRM");

        var response = await factory.ClientAs(Users.Alice).PostAsJsonAsync("/api/access-requests", new
        {
            clientRequestId,
            applicationId = crm,
            environment,
            accessLevel,
            justification
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnUnknownApplication_Is400()
    {
        var response = await factory.ClientAs(Users.Alice).PostAsJsonAsync("/api/access-requests", new
        {
            clientRequestId = Guid.NewGuid().ToString(),
            applicationId = 424242,
            environment = "NonProduction",
            accessLevel = "Read",
            justification = "Pointing at an application that does not exist."
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ErrorResponses_AreProblemDetails()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        var response = await factory.ApproveAsync(Users.Carol, request.Id, request.Version);
        var problem = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(problem!.ContainsKey("title"));
        Assert.True(problem.ContainsKey("detail"));
    }
}
