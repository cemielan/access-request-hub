using AccessHub.Api.Api;
using AccessHub.Api.Data;
using AccessHub.Api.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AccessHub.Api.Services;

/// <summary>
/// Every business rule in Phase 1 lives here. Endpoints only translate the outcome into HTTP.
/// </summary>
public sealed class AccessRequestService(AppDbContext db, ILogger<AccessRequestService> logger)
{
    /// <summary>SQLite error code for a constraint violation.</summary>
    private const int SqliteConstraintError = 19;

    public async Task<(AccessRequestDto Request, bool Created)> CreateAsync(
        User actor, CreateAccessRequestDto dto, CancellationToken ct = default)
    {
        if (actor.ManagerId is null)
        {
            throw ApiException.Validation(
                "You have no manager assigned, so a request cannot enter manager approval.");
        }

        if (string.IsNullOrWhiteSpace(dto.ClientRequestId))
        {
            throw ApiException.Validation("clientRequestId is required.");
        }

        if (string.IsNullOrWhiteSpace(dto.Justification))
        {
            throw ApiException.Validation("justification is required.");
        }

        if (!Enum.TryParse<TargetEnvironment>(dto.Environment, ignoreCase: false, out var environment))
        {
            throw ApiException.Validation("environment must be 'NonProduction' or 'Production'.");
        }

        if (!Enum.TryParse<AccessLevel>(dto.AccessLevel, ignoreCase: false, out var accessLevel))
        {
            throw ApiException.Validation("accessLevel must be 'Read' or 'Admin'.");
        }

        var application = await db.Applications
            .Include(a => a.SystemOwner)
            .FirstOrDefaultAsync(a => a.Id == dto.ApplicationId, ct)
            ?? throw ApiException.Validation($"application {dto.ApplicationId} does not exist.");

        // The requester is the authenticated user. A requesterId in the payload is never trusted.
        var now = DateTimeOffset.UtcNow;
        var request = new AccessRequest
        {
            ClientRequestId = dto.ClientRequestId.Trim(),
            RequesterId = actor.Id,
            ApplicationId = application.Id,
            Environment = environment,
            AccessLevel = accessLevel,
            Justification = dto.Justification.Trim(),
            Status = RequestStatus.PendingManager,
            PolicyVersion = Seeder.CurrentPolicyVersion,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };

        request.AuditEvents.Add(new AuditEvent
        {
            EventType = "Created",
            ActorId = actor.Id,
            FromStatus = null,
            ToStatus = RequestStatus.PendingManager,
            CreatedAt = now
        });

        db.AccessRequests.Add(request);

        try
        {
            // One SaveChanges: the request row and its first audit event share a transaction.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Idempotency. We always attempt the insert and let the unique index decide the winner;
            // a read-then-insert would let two concurrent callers both read nothing and both insert.
            db.ChangeTracker.Clear();
            logger.LogInformation(
                "Duplicate clientRequestId {ClientRequestId}; returning the existing request.",
                dto.ClientRequestId);

            var existing = await LoadAsync(actor.Id, request.ClientRequestId, ct)
                ?? throw ApiException.Conflict(
                    "clientRequestId is already in use but the existing request could not be read.");

            return (existing.ToDto(includeAudit: true), false);
        }

        logger.LogInformation(
            "Access request {RequestId} created by {Email} for {Application}/{Environment}/{AccessLevel} (high risk: {HighRisk}).",
            request.Id, actor.Email, application.Name, environment, accessLevel, request.IsHighRisk);

        var created = await LoadAsync(request.Id, ct);
        return (created!.ToDto(includeAudit: true), true);
    }

    public Task<AccessRequestDto> ApproveAsync(User actor, int id, DecisionDto dto, CancellationToken ct = default) =>
        DecideAsync(actor, id, dto, approve: true, ct);

    public Task<AccessRequestDto> RejectAsync(User actor, int id, DecisionDto dto, CancellationToken ct = default) =>
        DecideAsync(actor, id, dto, approve: false, ct);

    private async Task<AccessRequestDto> DecideAsync(
        User actor, int id, DecisionDto dto, bool approve, CancellationToken ct)
    {
        if (!approve && string.IsNullOrWhiteSpace(dto.Reason))
        {
            throw ApiException.Validation("A rejection requires a reason.");
        }

        var request = await LoadAsync(id, ct)
            ?? throw ApiException.NotFound($"Access request {id} was not found.");

        AuthorizeDecision(actor, request);

        var from = request.Status;
        var to = NextStatus(request, approve);
        var now = DateTimeOffset.UtcNow;

        request.Status = to;
        request.UpdatedAt = now;
        request.Version += 1;
        if (!approve)
        {
            request.DecisionReason = dto.Reason!.Trim();
        }

        request.AuditEvents.Add(new AuditEvent
        {
            EventType = approve ? "Approved" : "Rejected",
            ActorId = actor.Id,
            FromStatus = from,
            ToStatus = to,
            Reason = approve ? null : dto.Reason!.Trim(),
            CreatedAt = now
        });

        // The UPDATE must match the version the *client* last saw, not the one we just read.
        // Two approvers who both loaded version 1 therefore race, and exactly one wins.
        db.Entry(request).Property(r => r.Version).OriginalValue = dto.Version;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            logger.LogWarning(
                "Stale decision on request {RequestId} by {Email}: client version {ClientVersion}.",
                id, actor.Email, dto.Version);

            throw ApiException.Conflict(
                "This request was changed by someone else. Reload it and try again.");
        }

        logger.LogInformation(
            "Request {RequestId} moved {From} -> {To} by {Email}.", id, from, to, actor.Email);

        var updated = await LoadAsync(id, ct);
        return updated!.ToDto(includeAudit: true);
    }

    /// <summary>
    /// Server-side authorization. Hiding a button in the UI is not a security boundary, so every
    /// one of these rules is also covered by a test that calls the endpoint as the wrong user.
    /// </summary>
    private static void AuthorizeDecision(User actor, AccessRequest request)
    {
        if (request.IsTerminal)
        {
            throw ApiException.Conflict(
                $"Request is already {request.Status} and cannot be processed again.");
        }

        if (request.RequesterId == actor.Id)
        {
            throw ApiException.Forbidden("You cannot approve or reject your own request.");
        }

        if (actor.IsAuditor)
        {
            throw ApiException.Forbidden("Auditors can read requests but cannot approve or reject them.");
        }

        switch (request.Status)
        {
            case RequestStatus.PendingManager when request.Requester.ManagerId != actor.Id:
                throw ApiException.Forbidden(
                    "Only the requester's direct manager can process this request.");

            case RequestStatus.PendingSystemOwner when request.Application.SystemOwnerId != actor.Id:
                throw ApiException.Forbidden(
                    "Only the system owner of this application can process this request.");
        }
    }

    private static RequestStatus NextStatus(AccessRequest request, bool approve)
    {
        if (!approve)
        {
            return RequestStatus.Rejected;
        }

        return request.Status switch
        {
            // Non-high-risk requests are done once the manager approves.
            RequestStatus.PendingManager when !request.IsHighRisk => RequestStatus.Approved,
            RequestStatus.PendingManager => RequestStatus.PendingSystemOwner,
            RequestStatus.PendingSystemOwner => RequestStatus.Approved,
            _ => throw ApiException.Conflict($"No approval transition exists from {request.Status}.")
        };
    }

    public async Task<IReadOnlyList<AccessRequestDto>> ListForRequesterAsync(
        User actor, CancellationToken ct = default)
    {
        var rows = await BaseQuery()
            .Where(r => r.RequesterId == actor.Id)
            // SQLite cannot ORDER BY a DateTimeOffset column. The identity column increases with
            // creation order, so it sorts identically without a client-side sort.
            .OrderByDescending(r => r.Id)
            .ToListAsync(ct);

        return rows.Select(r => r.ToDto(includeAudit: false)).ToList();
    }

    /// <summary>Auditors only. Everyone else gets 403.</summary>
    public async Task<IReadOnlyList<AccessRequestDto>> ListAllAsync(User actor, CancellationToken ct = default)
    {
        if (!actor.IsAuditor)
        {
            throw ApiException.Forbidden("Only auditors can list every request.");
        }

        var rows = await BaseQuery().OrderByDescending(r => r.Id).ToListAsync(ct);
        return rows.Select(r => r.ToDto(includeAudit: false)).ToList();
    }

    /// <summary>Requests this user is the assigned approver for, right now.</summary>
    public async Task<IReadOnlyList<AccessRequestDto>> InboxAsync(User actor, CancellationToken ct = default)
    {
        var rows = await BaseQuery()
            .Where(r => r.RequesterId != actor.Id)
            .Where(r =>
                (r.Status == RequestStatus.PendingManager && r.Requester.ManagerId == actor.Id) ||
                (r.Status == RequestStatus.PendingSystemOwner && r.Application.SystemOwnerId == actor.Id))
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

        return rows.Select(r => r.ToDto(includeAudit: false)).ToList();
    }

    public async Task<AccessRequestDto> GetAsync(User actor, int id, CancellationToken ct = default)
    {
        var request = await LoadAsync(id, ct)
            ?? throw ApiException.NotFound($"Access request {id} was not found.");

        var mayRead =
            actor.IsAuditor ||
            request.RequesterId == actor.Id ||
            request.Requester.ManagerId == actor.Id ||
            request.Application.SystemOwnerId == actor.Id;

        if (!mayRead)
        {
            throw ApiException.Forbidden("You are not involved in this request.");
        }

        return request.ToDto(includeAudit: true);
    }

    private IQueryable<AccessRequest> BaseQuery() =>
        db.AccessRequests
            .Include(r => r.Requester).ThenInclude(u => u.Manager)
            .Include(r => r.Application).ThenInclude(a => a.SystemOwner);

    private Task<AccessRequest?> LoadAsync(int id, CancellationToken ct) =>
        BaseQuery()
            .Include(r => r.AuditEvents).ThenInclude(e => e.Actor)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

    /// <summary>The idempotency key is scoped to its submitter, matching the unique index.</summary>
    private Task<AccessRequest?> LoadAsync(int requesterId, string clientRequestId, CancellationToken ct) =>
        BaseQuery()
            .Include(r => r.AuditEvents).ThenInclude(e => e.Actor)
            .FirstOrDefaultAsync(
                r => r.RequesterId == requesterId && r.ClientRequestId == clientRequestId, ct);

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqliteException { SqliteErrorCode: SqliteConstraintError };
}
