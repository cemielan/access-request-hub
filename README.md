# Access Request Hub

An MVP that makes internal application access requests traceable: one place to submit a request,
route it through the approvers who are actually allowed to decide, and read back an audit trail of
everything that happened.

Phase 1 scope. Runs locally with seeded users; no SSO, provisioning, email, or deployment.

- **Frontend** — Next.js 16 (App Router) + TypeScript
- **Backend** — ASP.NET Core 10 minimal API
- **Database** — SQLite via EF Core 10, created from a migration and seeded on startup

---

## 1. Prerequisites

| Tool | Version used |
|---|---|
| .NET SDK | 10.0 |
| Node.js | 20 or newer (24 used here) |

Check with `dotnet --version` and `node --version`.

> If your machine has a private NuGet feed configured, the `NuGet.config` in the repository root
> pins restore to nuget.org so a clone restores identically everywhere.

## 2. Run it

Two terminals.

**Terminal 1 — backend** (http://localhost:5080)

```bash
cd backend/src/AccessHub.Api
dotnet run
```

The database is created from the EF migration and seeded on startup, so there is no separate setup
step. The file lands at `backend/src/AccessHub.Api/accesshub.db` and is git-ignored.

**Terminal 2 — frontend** (http://localhost:3000)

```bash
cd frontend
npm install
npm run dev
```

Open http://localhost:3000. The user switcher in the header is top right.

The frontend talks to `http://localhost:5080` by default. To point it elsewhere, copy
`frontend/.env.local.example` to `frontend/.env.local` and edit `NEXT_PUBLIC_API_BASE_URL`.

## 3. Database: migrate, re-seed, reset

The application runs `Database.Migrate()` and then an idempotent seed at startup, so the normal path
is just `dotnet run`. To do it explicitly:

```bash
cd backend
dotnet tool install --global dotnet-ef        # once, if you do not have it
dotnet ef database update -p src/AccessHub.Api -s src/AccessHub.Api
```

To start from scratch, delete `backend/src/AccessHub.Api/accesshub.db` and run the app again.

The schema lives in `backend/src/AccessHub.Api/Data/Migrations/`. It carries the primary keys,
foreign keys, the unique index behind idempotency, and CHECK constraints for the enum values, the
non-empty justification, and the rule that a rejection must have a reason.

## 4. Tests

```bash
cd backend
dotnet test
```

24 tests, all integration tests over the real HTTP pipeline and a real SQLite file, so authorization,
status codes and the database constraints are exercised rather than mocked.

| File | Covers |
|---|---|
| `WorkflowTests.cs` | Standard flow, Production flow, Admin flow, audit trail, rejection, terminal states |
| `AuthorizationTests.cs` | Wrong approver, self-approval, auditor restrictions, spoofed payload, unknown caller, 404 |
| `IdempotencyAndConcurrencyTests.cs` | Repeated submit, two simultaneous submits, stale version, two simultaneous decisions |
| `ValidationTests.cs` | Missing and malformed input, unknown application, ProblemDetails shape |

## 5. Demo users

Sign-in is simulated: the frontend sends `X-User-Email` and the backend resolves it against the
seeded users. Authorization is enforced on the server in every case.

| User | Role |
|---|---|
| alice@example.local | Requester. Reports to Bob. |
| bob@example.local | Alice's manager. Handles manager approval. |
| carol@example.local | System Owner for CRM. |
| dana@example.local | System Owner for Finance Portal. |
| erin@example.local | Auditor. Reads every request and audit trail; approves nothing. |

Master data: applications **CRM** (Carol) and **Finance Portal** (Dana); environments
**NonProduction** and **Production**; access levels **Read** and **Admin**; policy version **v1**.

A request is **high risk** when the environment is Production **or** the access level is Admin.
High-risk requests need the system owner's approval after the manager's; everything else is approved
once the manager approves.

## 6. Demo flow

Switch users with the dropdown in the header.

1. **Standard request** — As Alice: New request → CRM, NonProduction, Read → submit.
   As Bob: Approval inbox → open it → Approve. Status becomes **Approved**.
2. **Production request** — As Alice: CRM, Production, Read → submit.
   As Bob: Approve → status becomes **Waiting for system owner**.
   As Carol: Approve → **Approved**.
3. **Admin access** — As Alice: Finance Portal, NonProduction, Admin → submit.
   As Bob: Approve → waits for **Dana**, because Admin is high risk even outside Production.
4. **Unauthorized approval** — With a request still waiting on Bob, call the endpoint as Carol:
   ```bash
   curl -i -X POST http://localhost:5080/api/access-requests/1/approve \
     -H "Content-Type: application/json" \
     -H "X-User-Email: carol@example.local" \
     -d '{"version":1}'
   ```
   → `403 Forbidden`. Hiding the button in the UI is not what stops this.
5. **Duplicate submit** — Send the same `clientRequestId` twice:
   ```bash
   curl -i -X POST http://localhost:5080/api/access-requests \
     -H "Content-Type: application/json" -H "X-User-Email: alice@example.local" \
     -d '{"clientRequestId":"demo-key-1","applicationId":1,"environment":"NonProduction","accessLevel":"Read","justification":"Retry demo."}'
   ```
   First call → `201 Created`. Every repeat → `200 OK` with the same request id, and **one** row.
6. **Concurrent action** — Two decisions carrying the same `version`: the first returns `200`, the
   second `409 Conflict`. The UI reloads and shows what actually happened.
7. **Rejected request** — As Bob, reject with a reason. The reason is stored, appears in the audit
   timeline, and any later decision on that request returns `409`.

## 7. API

All endpoints require the `X-User-Email` header. Errors are RFC 7807 ProblemDetails.

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/users` | Seeded users, for the switcher |
| GET | `/api/users/me` | Current user and their capabilities |
| GET | `/api/applications` | Applications and their system owners |
| POST | `/api/access-requests` | Create. Idempotent on `clientRequestId` |
| GET | `/api/access-requests` | My requests (`?scope=all` for auditors) |
| GET | `/api/access-requests/{id}` | Detail with the audit timeline |
| GET | `/api/approvals/inbox` | Requests waiting on me right now |
| POST | `/api/access-requests/{id}/approve` | Approve. Body: `{ "version": n }` |
| POST | `/api/access-requests/{id}/reject` | Reject. Body: `{ "version": n, "reason": "…" }` |

| Status | Meaning |
|---|---|
| 400 | Validation — missing justification, unknown enum value, unknown application |
| 401 | No seeded user matched the header |
| 403 | Authenticated, but not allowed to do this |
| 404 | No such request |
| 409 | Stale version, terminal state, or a duplicate key belonging to someone else |

## 8. Documentation

| File | Contents |
|---|---|
| `PLAN.md` | Problem understanding, architecture, implementation order, test strategy, trade-offs |
| `AI_USAGE.md` | The AI interactions that shaped the result, and what the AI got wrong |
| `REVIEW.md` | Self-review: findings with severity, action, status, evidence; limitations and deferred work |
| `INTEGRITY.md` | Ownership declaration |
