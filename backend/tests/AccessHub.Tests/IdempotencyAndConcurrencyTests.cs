using System.Net;
using System.Net.Http.Json;

namespace AccessHub.Tests;

/// <summary>
/// The two race conditions the brief calls out by name: a submission sent twice, and two approvers
/// acting on the same version.
/// </summary>
public sealed class IdempotencyAndConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task TheSameClientRequestId_Twice_YieldsOneRequest()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var key = Guid.NewGuid().ToString();
        var client = factory.ClientAs(Users.Alice);

        var body = new
        {
            clientRequestId = key,
            applicationId = crm,
            environment = "NonProduction",
            accessLevel = "Read",
            justification = "Submitted once, retried after a timeout."
        };

        var first = await client.PostAsJsonAsync("/api/access-requests", body);
        var second = await client.PostAsJsonAsync("/api/access-requests", body);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        // The retry is not a new request, so it is not a 201.
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal((await first.ReadAsync()).Id, (await second.ReadAsync()).Id);

        var mine = await client.GetFromJsonAsync<List<AccessRequestResponse>>("/api/access-requests");
        Assert.Single(mine!, r => r.ClientRequestId == key);
    }

    [Fact]
    public async Task ConcurrentSubmissions_WithTheSameKey_CreateOneRow()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var key = Guid.NewGuid().ToString();

        object Body() => new
        {
            clientRequestId = key,
            applicationId = crm,
            environment = "Production",
            accessLevel = "Admin",
            justification = "Double-clicked submit."
        };

        // Both calls are in flight at once: the unique index, not application timing, picks a winner.
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 2).Select(_ =>
                factory.ClientAs(Users.Alice).PostAsJsonAsync("/api/access-requests", Body())));

        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode, $"unexpected {r.StatusCode}"));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));

        var ids = await Task.WhenAll(responses.Select(async r => (await r.ReadAsync()).Id));
        Assert.Single(ids.Distinct());
    }

    [Fact]
    public async Task ADecision_AgainstAStaleVersion_IsRefused()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, "Production", "Read");
        var staleVersion = request.Version;

        // Bob moves it to the system owner, so Carol's cached copy is now one version behind.
        var afterManager = await (await factory.ApproveAsync(Users.Bob, request.Id, staleVersion)).ReadAsync();
        Assert.Equal(staleVersion + 1, afterManager.Version);

        var stale = await factory.ApproveAsync(Users.Carol, request.Id, staleVersion);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var current = await factory.GetAsync(Users.Erin, request.Id);
        Assert.Equal("PendingSystemOwner", current.Status);
        Assert.Equal(staleVersion + 1, current.Version);

        // The refused call left no trace: creation plus one approval, nothing else.
        Assert.Equal(2, current.AuditEvents!.Count);

        // With the current version the same call succeeds, so the refusal was about staleness only.
        var fresh = await (await factory.ApproveAsync(Users.Carol, request.Id, current.Version)).ReadAsync();
        Assert.Equal("Approved", fresh.Status);
    }

    [Fact]
    public async Task ConcurrentDecisions_AgainstTheSameVersion_OnlyOneWins()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, "Production", "Admin");
        await (await factory.ApproveAsync(Users.Bob, request.Id, request.Version)).ReadAsync();

        var current = await factory.GetAsync(Users.Erin, request.Id);

        // Carol owns CRM; both of her clicks carry the same version.
        var responses = await Task.WhenAll(
            factory.ApproveAsync(Users.Carol, request.Id, current.Version),
            factory.RejectAsync(Users.Carol, request.Id, current.Version, "Simultaneous second click."));

        Assert.Equal(1, responses.Count(r => r.IsSuccessStatusCode));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }
}
