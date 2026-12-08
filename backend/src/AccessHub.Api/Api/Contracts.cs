using System.ComponentModel.DataAnnotations;
using AccessHub.Api.Domain;

namespace AccessHub.Api.Api;

public sealed record CreateAccessRequestDto
{
    [Required(AllowEmptyStrings = false), MaxLength(128)]
    public string ClientRequestId { get; init; } = "";

    [Range(1, int.MaxValue)]
    public int ApplicationId { get; init; }

    [Required]
    public string Environment { get; init; } = "";

    [Required]
    public string AccessLevel { get; init; } = "";

    [Required(AllowEmptyStrings = false), MaxLength(2000)]
    public string Justification { get; init; } = "";
}

public sealed record DecisionDto
{
    /// <summary>Version the client last saw. A mismatch means somebody else already acted.</summary>
    [Range(0, int.MaxValue)]
    public int Version { get; init; }

    /// <summary>Required on reject, ignored on approve.</summary>
    [MaxLength(2000)]
    public string? Reason { get; init; }
}

public sealed record UserDto(int Id, string Email, string DisplayName, bool IsAuditor);

public sealed record CurrentUserDto(
    int Id,
    string Email,
    string DisplayName,
    bool IsAuditor,
    bool IsManager,
    IReadOnlyList<string> OwnedApplications);

public sealed record ApplicationDto(int Id, string Name, string SystemOwnerName);

public sealed record AuditEventDto(
    int Id,
    string EventType,
    string ActorName,
    string? FromStatus,
    string ToStatus,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record AccessRequestDto(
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
    /// <summary>Email of the user this request is waiting on, or null when it is terminal.</summary>
    string? PendingApproverEmail,
    IReadOnlyList<AuditEventDto>? AuditEvents);

public static class Mapping
{
    public static UserDto ToDto(this User u) => new(u.Id, u.Email, u.DisplayName, u.IsAuditor);

    public static ApplicationDto ToDto(this Application a) =>
        new(a.Id, a.Name, a.SystemOwner?.DisplayName ?? "");

    public static AuditEventDto ToDto(this AuditEvent e) =>
        new(e.Id, e.EventType, e.Actor?.DisplayName ?? "", e.FromStatus?.ToString(),
            e.ToStatus.ToString(), e.Reason, e.CreatedAt);

    public static AccessRequestDto ToDto(this AccessRequest r, bool includeAudit) =>
        new(
            r.Id,
            r.ClientRequestId,
            r.Requester?.DisplayName ?? "",
            r.Requester?.Email ?? "",
            r.Application?.Name ?? "",
            r.Environment.ToString(),
            r.AccessLevel.ToString(),
            r.Justification,
            r.Status.ToString(),
            r.IsHighRisk,
            r.PolicyVersion,
            r.Version,
            r.DecisionReason,
            r.CreatedAt,
            r.UpdatedAt,
            r.Status switch
            {
                RequestStatus.PendingManager => r.Requester?.Manager?.Email,
                RequestStatus.PendingSystemOwner => r.Application?.SystemOwner?.Email,
                _ => null
            },
            includeAudit
                ? r.AuditEvents.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).Select(ToDto).ToList()
                : null);
}
