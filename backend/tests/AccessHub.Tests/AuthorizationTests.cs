using System.Net;
using System.Net.Http.Json;

namespace AccessHub.Tests;

/// <summary>
/// Authorization is a server-side boundary. These tests call the endpoints directly as the wrong
/// user — exactly what a hidden button in the UI does not prevent.
/// </summary>
public sealed class AuthorizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task AnUnrelatedApprover_CannotProcessARequest()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        // Carol owns CRM, but the request is still waiting on the manager.
        var response = await factory.ApproveAsync(Users.Carol, request.Id, request.Version);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("PendingManager", (await factory.GetAsync(Users.Erin, request.Id)).Status);
    }

    [Fact]
    public async Task ARequester_CannotApproveTheirOwnRequest()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, requester: Users.Alice);

        var response = await factory.ApproveAsync(Users.Alice, request.Id, request.Version);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnAuditor_ReadsEverything_ButApprovesNothing()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        var approve = await factory.ApproveAsync(Users.Erin, request.Id, request.Version);
        Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);

        var all = await factory.ClientAs(Users.Erin)
            .GetFromJsonAsync<List<AccessRequestResponse>>("/api/access-requests?scope=all");
        Assert.Contains(all!, r => r.Id == request.Id);
    }

    [Fact]
    public async Task ANonAuditor_CannotListEveryRequest()
    {
        var response = await factory.ClientAs(Users.Bob).GetAsync("/api/access-requests?scope=all");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnUninvolvedUser_CannotReadARequest()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        var response = await factory.ClientAs(Users.Dana).GetAsync($"/api/access-requests/{request.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnUnknownCaller_IsRejected()
    {
        var crm = await factory.ApplicationIdAsync("CRM");

        var response = await factory.ClientAs("mallory@example.local")
            .PostAsJsonAsync("/api/access-requests", new
            {
                clientRequestId = Guid.NewGuid().ToString(),
                applicationId = crm,
                environment = "NonProduction",
                accessLevel = "Read",
                justification = "Trying my luck."
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TheRequesterComesFromTheSession_NotThePayload()
    {
        var crm = await factory.ApplicationIdAsync("CRM");

        var response = await factory.ClientAs(Users.Alice).PostAsJsonAsync("/api/access-requests", new
        {
            clientRequestId = Guid.NewGuid().ToString(),
            applicationId = crm,
            environment = "NonProduction",
            accessLevel = "Read",
            justification = "Checking that a spoofed requester is ignored.",
            requesterEmail = Users.Bob,
            requesterId = 999,
            status = "Approved"
        });

        var created = await response.ReadAsync();

        Assert.Equal(Users.Alice, created.RequesterEmail);
        Assert.Equal("PendingManager", created.Status);
    }

    [Fact]
    public async Task AMissingRequest_Is404()
    {
        var response = await factory.ClientAs(Users.Erin).GetAsync("/api/access-requests/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
