# PLAN.md — Access Request Hub (Phase 1)

## 1. Problem understanding

Internal application access is requested over email/chat today. Three concrete failures are named in
the brief, and each one maps to a technical requirement:

| Business problem | Technical requirement |
|---|---|
| Approvals are hard to trace | Append-only audit trail written atomically with every state change |
| A request can be submitted twice | Idempotent create keyed on a client-supplied `ClientRequestId` |
| Two approvers act on the same request at nearly the same time | Optimistic concurrency on a version token; exactly one writer wins |

Everything else (SSO, provisioning, email, deployment) is explicitly out of scope. The deliverable is
one vertical slice: **create → approve/reject → audit**, correct and defensible, running locally.

The state model:

```
Draft submit -> PendingManager
PendingManager --approve--> (high risk ? PendingSystemOwner : Approved)
PendingManager --reject---> Rejected
PendingSystemOwner --approve--> Approved
PendingSystemOwner --reject---> Rejected
Approved / Rejected = terminal
```

High risk = `Environment == Production || AccessLevel == Admin`.

## 2. Architecture

```
Next.js 15 (App Router, TypeScript)   -- fetch + X-User-Email header -->   ASP.NET Core 10 Minimal API
         localStorage user switcher                                               |
                                                                           EF Core 10 + SQLite
                                                                           (migrations + seed)
```

Three projects:

- `backend/src/AccessHub.Api` — minimal API, EF Core, SQLite. One `AccessRequestService` holds all
  business rules; endpoints are thin and only translate results into HTTP status codes.
- `backend/tests/AccessHub.Tests` — xUnit + `WebApplicationFactory`, real SQLite file per test class.
  Tests go through HTTP, so authorization and error mapping are covered, not bypassed.
- `frontend` — Next.js App Router, server-free (client components + fetch), no state library.

Why minimal API and not controllers: the surface is eight endpoints. Controllers would add a layer
whose only job is to forward to the same service.

Why SQLite: file-based, zero install, real relational engine with foreign keys, unique indexes and
CHECK constraints — everything the brief asks the database to enforce. `dotnet ef database update`
rebuilds it anywhere.

### Data model

```
users(id PK, email UNIQUE, display_name, manager_id FK->users.id NULL, is_auditor)
applications(id PK, name UNIQUE, system_owner_id FK->users.id)
access_requests(
  id PK,
  client_request_id,                   -- idempotency key, UNIQUE per requester
  requester_id FK->users.id,
  application_id FK->applications.id,
  environment  CHECK IN ('NonProduction','Production'),
  access_level CHECK IN ('Read','Admin'),
  justification CHECK length(trim(...)) > 0,
  status       CHECK IN ('PendingManager','PendingSystemOwner','Approved','Rejected'),
  policy_version,                      -- 'v1', captured at creation time
  version INT,                         -- EF concurrency token
  decision_reason, created_at, updated_at
)
audit_events(id PK, access_request_id FK, event_type, actor_id FK, from_status, to_status, reason, created_at)

UNIQUE (requester_id, client_request_id)
```

`(requester_id, client_request_id)` is UNIQUE at the database level, not just checked in code — that
is what makes two concurrent identical submits collapse into one row. `version` is an EF Core concurrency token:
the UPDATE carries `WHERE version = @expected`, and zero affected rows becomes a 409.

Audit is append-only by construction: the application never issues UPDATE or DELETE against
`audit_events`, and the write happens inside the same transaction as the state change.

### Authorization (server-side, always)

Identity is simulated with an `X-User-Email` header resolved against the seeded `users` table — a
stand-in for a session, nothing more. Every rule below is enforced in the service, never in the UI:

- Manager may act only on a request whose requester reports to them **and** whose status is `PendingManager`.
- System Owner may act only on a request for an application they own **and** whose status is `PendingSystemOwner`.
- A requester can never approve their own request, whatever role they hold.
- Auditor (Erin) may read everything and approve nothing.
- Terminal states reject every further transition.

The frontend hides buttons the current user cannot use. That is ergonomics. The backend returns 403
regardless, and there is a test that calls the endpoint as the wrong user.

### Error contract

RFC 7807 `ProblemDetails` everywhere, so the frontend branches on status alone:

| Status | Meaning |
|---|---|
| 400 | validation — missing justification, unknown enum value |
| 403 | authenticated but not the assigned approver |
| 404 | request or user does not exist |
| 409 | stale version, or a transition illegal for the current status |

## 3. Implementation order

1. Repository skeleton, `PLAN.md`, tag `assessment-start`.
2. Domain model + `DbContext` + EF migration + seed (users, applications, policy v1).
3. `AccessRequestService`: create (idempotent), approve, reject, plus the audit write.
4. Minimal API endpoints + user-resolution middleware + ProblemDetails mapping.
5. Tests: standard flow, high-risk flow, authorization failure, idempotency, stale concurrency.
6. Frontend: user switcher, create form, my requests, detail + audit timeline, approval inbox.
7. Documentation pass, run the full suite, tag `phase-1-complete`.

Backend before frontend deliberately: the business rules are the part being assessed, and the
frontend is a client of an interface that must already be settled.

## 4. Test strategy

Integration tests over unit tests. The rules worth proving (idempotency, concurrency, authorization)
only exist as the combination of service logic plus database constraints, and a mocked repository
would prove none of them. Each test class gets its own SQLite file, migrated and seeded on startup.

Required coverage:

| Test | Proves |
|---|---|
| Standard flow | Non-high-risk request is `Approved` directly after the manager approves |
| High-risk flow (Production) | Routes to `PendingSystemOwner`, then `Approved` by the system owner |
| High-risk flow (Admin level) | `Admin` on NonProduction also routes to the system owner |
| Authorization | A non-assigned approver gets 403 and the state does not move |
| Self-approval | The requester cannot approve their own request |
| Idempotency | Same `ClientRequestId` twice, and two parallel submits, yield one row |
| Stale version | Two approvals against the same version: one 200, one 409 |
| Terminal state | Acting on an approved or rejected request is rejected |
| Reject | Reason is required, stored, and present in the audit trail |

## 5. Trade-offs

**1. SQLite instead of PostgreSQL or SQL Server.** Costs: no real `rowversion`, weaker concurrent-write
throughput, `DateTimeOffset` stored as text. Buys: the assessor runs one command and has a working
database, with foreign keys, unique indexes and CHECK constraints intact. The concurrency token is an
`int` the application increments rather than a server-generated value — the EF-level semantics
(`WHERE version = @expected`, zero rows → conflict) are identical, and the provider swap is a
connection-string change plus a regenerated migration.

**2. Simulated identity via a request header.** Costs: anyone can claim any identity, which would be a
critical hole in production. Buys: zero auth infrastructure, and — more usefully — it keeps
*authorization* honest. The header says who you claim to be; the backend still decides what you may
do, and the authorization tests pass by sending the wrong header on purpose. The replacement point is
one middleware that today reads a header and tomorrow reads a validated token. This is written down
in `REVIEW.md` as a known limitation, not left implicit.

**3. Optimistic concurrency, not row locking.** Costs: the losing approver's work is discarded and
they must re-read. Buys: no lock held across a human decision, no deadlock surface, and the losing
caller gets a 409 that names the problem rather than a silent overwrite. For approval workflows the
conflict rate is low and a visible conflict is the correct outcome — the second approver *should* be
told the request already moved rather than have their click silently vanish.

**4. Business rules in one service class, not a formal state machine library.** Costs: transitions are
`switch` statements, not a declarative table. Buys: four states and three transitions fit on a screen,
and the next reader does not have to learn a framework to audit the rules. Revisit if Phase 2 adds
branching that makes the `switch` hard to read.

## 6. Plan changes during implementation

- **Added `GET /api/users/me`.** The frontend needs the current user's capabilities (is a manager, owns
  applications) to decide which navigation to show. Originally the plan was to derive this from the
  user list; a single endpoint is smaller and keeps the capability definition on the server.
- **Idempotency moved from "check then insert" to "insert then catch".** The original plan read by
  `ClientRequestId` first and inserted on a miss. That is a race: two concurrent requests both read
  nothing and both insert. The implementation now always attempts the insert and catches the unique
  constraint violation, re-reading the winning row and returning it with 200 instead of 201. The
  database, not application timing, decides the winner.
- **Audit event carries `from_status` as well as `to_status`.** Added once the timeline UI was built:
  "Bob approved" is not useful on its own; "Bob approved: PendingManager → PendingSystemOwner" explains
  why the request did not become Approved.
- **The idempotency key is scoped to its submitter.** The plan had one global unique index on
  `client_request_id`. That meant a key collision across users had to be handled by an explicit
  ownership check, because returning the existing request would have handed one user another user's
  data. Making the index composite on `(requester_id, client_request_id)` removes the collision
  instead of apologising for it, and a retry by the same user still collapses to one row.
- **List endpoints order by the identity column, not by `created_at`.** SQLite cannot `ORDER BY` a
  `DateTimeOffset`; the generated queries threw at runtime and three tests caught it as a 500. The
  identity column increases with creation order, so it sorts identically without a client-side sort.
- **`CHECK` constraints added to the migration by hand.** EF Core generates nullability and foreign
  keys but not value constraints. The enum and non-empty-justification constraints are appended in the
  migration so an invariant survives a bug in the application layer, as section 3.3 of the brief asks.
