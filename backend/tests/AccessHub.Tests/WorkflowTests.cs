using System.Net;
using System.Net.Http.Json;

namespace AccessHub.Tests;

/// <summary>The happy paths from section 2.7 of the brief: standard, Production, and Admin level.</summary>
public sealed class WorkflowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task StandardRequest_IsApproved_WhenTheManagerApproves()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, "NonProduction", "Read");

        Assert.Equal("PendingManager", request.Status);
        Assert.False(request.IsHighRisk);
        Assert.Equal("v1", request.PolicyVersion);

        var approved = await (await factory.ApproveAsync(Users.Bob, request.Id, request.Version)).ReadAsync();

        Assert.Equal("Approved", approved.Status);
        Assert.Equal(request.Version + 1, approved.Version);
    }

    [Fact]
    public async Task ProductionRequest_WaitsForTheSystemOwner_AfterTheManagerApproves()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, "Production", "Read");

        Assert.True(request.IsHighRisk);

        var afterManager = await (await factory.ApproveAsync(Users.Bob, request.Id, request.Version)).ReadAsync();
        Assert.Equal("PendingSystemOwner", afterManager.Status);

        // Dana owns Finance Portal, not CRM, so she must not be able to finish this one.
        var wrongOwner = await factory.ApproveAsync(Users.Dana, request.Id, afterManager.Version);
        Assert.Equal(HttpStatusCode.Forbidden, wrongOwner.StatusCode);

        var approved = await (await factory.ApproveAsync(Users.Carol, request.Id, afterManager.Version)).ReadAsync();
        Assert.Equal("Approved", approved.Status);
    }

    [Fact]
    public async Task AdminAccess_IsHighRisk_EvenOnNonProduction()
    {
        var finance = await factory.ApplicationIdAsync("Finance Portal");
        var request = await factory.SubmitAsync(finance, "NonProduction", "Admin");

        Assert.True(request.IsHighRisk);

        var afterManager = await (await factory.ApproveAsync(Users.Bob, request.Id, request.Version)).ReadAsync();
        Assert.Equal("PendingSystemOwner", afterManager.Status);

        var inbox = await factory.ClientAs(Users.Dana)
            .GetFromJsonAsync<List<AccessRequestResponse>>("/api/approvals/inbox");

        Assert.Contains(inbox!, r => r.Id == request.Id);
    }

    [Fact]
    public async Task AuditTrail_RecordsEveryTransition_WithBothStatuses()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm, "Production", "Admin");

        var afterManager = await (await factory.ApproveAsync(Users.Bob, request.Id, request.Version)).ReadAsync();
        await (await factory.ApproveAsync(Users.Carol, request.Id, afterManager.Version)).ReadAsync();

        var detail = await factory.GetAsync(Users.Erin, request.Id);
        var audit = detail.AuditEvents!;

        Assert.Equal(3, audit.Count);
        Assert.Equal(new[] { "Created", "Approved", "Approved" }, audit.Select(e => e.EventType));
        Assert.Equal(new[] { "PendingManager", "PendingSystemOwner", "Approved" },
            audit.Select(e => e.ToStatus));
        Assert.Null(audit[0].FromStatus);
        Assert.Equal("PendingManager", audit[1].FromStatus);
    }

    [Fact]
    public async Task Rejection_StoresTheReason_AndFreezesTheRequest()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        var rejected = await (await factory.RejectAsync(
            Users.Bob, request.Id, request.Version, "Access is not required for this role.")).ReadAsync();

        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal("Access is not required for this role.", rejected.DecisionReason);
        Assert.Contains(rejected.AuditEvents!, e => e.EventType == "Rejected" && e.Reason is not null);

        // Terminal: a later decision must be refused, not silently applied.
        var again = await factory.ApproveAsync(Users.Bob, request.Id, rejected.Version);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Rejection_WithoutAReason_IsRejectedAsInvalid()
    {
        var crm = await factory.ApplicationIdAsync("CRM");
        var request = await factory.SubmitAsync(crm);

        var response = await factory.RejectAsync(Users.Bob, request.Id, request.Version, reason: "   ");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("PendingManager", (await factory.GetAsync(Users.Erin, request.Id)).Status);
    }
}
