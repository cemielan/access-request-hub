namespace AccessHub.Api.Domain;

public enum RequestStatus
{
    PendingManager,
    PendingSystemOwner,
    Approved,
    Rejected
}

public enum TargetEnvironment
{
    NonProduction,
    Production
}

public enum AccessLevel
{
    Read,
    Admin
}

public sealed class User
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string DisplayName { get; set; }

    /// <summary>Direct manager. Null for users at the top of the reporting line.</summary>
    public int? ManagerId { get; set; }
    public User? Manager { get; set; }

    /// <summary>Auditors read everything and approve nothing.</summary>
    public bool IsAuditor { get; set; }

    public ICollection<Application> OwnedApplications { get; set; } = new List<Application>();
}

public sealed class Application
{
    public int Id { get; set; }
    public required string Name { get; set; }

    public int SystemOwnerId { get; set; }
    public User SystemOwner { get; set; } = null!;
}

public sealed class AccessRequest
{
    public int Id { get; set; }

    /// <summary>
    /// Client-supplied idempotency key. Unique at the database level: that constraint, not
    /// application timing, is what collapses two concurrent identical submissions into one row.
    /// </summary>
    public required string ClientRequestId { get; set; }

    public int RequesterId { get; set; }
    public User Requester { get; set; } = null!;

    public int ApplicationId { get; set; }
    public Application Application { get; set; } = null!;

    public TargetEnvironment Environment { get; set; }
    public AccessLevel AccessLevel { get; set; }
    public required string Justification { get; set; }
    public RequestStatus Status { get; set; }

    /// <summary>Policy in force when the request was created, so old requests stay explainable.</summary>
    public required string PolicyVersion { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Configured as an EF concurrency token, so an UPDATE carries
    /// <c>WHERE version = @expected</c> and a stale caller affects zero rows.
    /// </summary>
    public int Version { get; set; }

    /// <summary>Reason supplied with a rejection. Required on reject, null otherwise.</summary>
    public string? DecisionReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<AuditEvent> AuditEvents { get; set; } = new List<AuditEvent>();

    /// <summary>Production access or Admin level needs a second pair of eyes from the system owner.</summary>
    public bool IsHighRisk =>
        Environment == TargetEnvironment.Production || AccessLevel == AccessLevel.Admin;

    public bool IsTerminal =>
        Status is RequestStatus.Approved or RequestStatus.Rejected;
}

/// <summary>
/// Append-only. The application never updates or deletes rows in this table; every row is written
/// in the same transaction as the state change it describes.
/// </summary>
public sealed class AuditEvent
{
    public int Id { get; set; }

    public int AccessRequestId { get; set; }
    public AccessRequest AccessRequest { get; set; } = null!;

    public required string EventType { get; set; }

    public int ActorId { get; set; }
    public User Actor { get; set; } = null!;

    public RequestStatus? FromStatus { get; set; }
    public RequestStatus ToStatus { get; set; }
    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
