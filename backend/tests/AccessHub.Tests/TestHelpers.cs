using System.Net.Http.Json;

namespace AccessHub.Tests;

public static class TestHelpers
{
    /// <summary>Submits a request as Alice and asserts it was accepted.</summary>
    public static async Task<AccessRequestResponse> SubmitAsync(
        this ApiFactory factory,
        int applicationId,
        string environment = "NonProduction",
        string accessLevel = "Read",
        string? clientRequestId = null,
        string requester = Users.Alice)
    {
        var response = await factory.ClientAs(requester).PostAsJsonAsync("/api/access-requests", new
        {
            clientRequestId = clientRequestId ?? Guid.NewGuid().ToString(),
            applicationId,
            environment,
            accessLevel,
            justification = "Needed to complete the quarterly reconciliation."
        });

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccessRequestResponse>())!;
    }

    public static Task<HttpResponseMessage> ApproveAsync(
        this ApiFactory factory, string actor, int id, int version) =>
        factory.ClientAs(actor).PostAsJsonAsync($"/api/access-requests/{id}/approve", new { version });

    public static Task<HttpResponseMessage> RejectAsync(
        this ApiFactory factory, string actor, int id, int version, string? reason) =>
        factory.ClientAs(actor).PostAsJsonAsync($"/api/access-requests/{id}/reject", new { version, reason });

    public static async Task<AccessRequestResponse> GetAsync(
        this ApiFactory factory, string actor, int id)
    {
        var response = await factory.ClientAs(actor).GetAsync($"/api/access-requests/{id}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccessRequestResponse>())!;
    }

    public static async Task<AccessRequestResponse> ReadAsync(this HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AccessRequestResponse>())!;
    }
}
