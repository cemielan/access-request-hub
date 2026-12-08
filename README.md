# Access Request Hub

An MVP that makes internal application access requests traceable: one place to submit a request,
route it through the approvers who are actually allowed to decide, and read back an audit trail of
everything that happened.

Phase 1 scope. Runs locally with seeded users; no SSO, provisioning, email, or deployment.

- **Frontend** — Next.js 16 (App Router) + TypeScript
- **Backend** — ASP.NET Core 10 minimal API
- **Database** — SQLite via EF Core 10, created from a migration and seeded on startup

**To run it on your machine, go to [section 2](#2-run-it-locally).** Two commands in two terminals;
the database creates and seeds itself.

---

## 1. Prerequisites

| Tool | Version used |
|---|---|
| .NET SDK | 10.0 |
| Node.js | 20 or newer (24 used here) |

Check with `dotnet --version` and `node --version`.

> If your machine has a private NuGet feed configured, the `NuGet.config` in the repository root
> pins restore to nuget.org so a clone restores identically everywhere.

## 2. Run it locally

Clone the repository, then open **two terminals** and leave both running. Nothing else to install or
configure — no database server, no connection string to edit, no account to create.

**Terminal 1 — backend** (http://localhost:5080)

```bash
cd backend/src/AccessHub.Api
dotnet run
```

Wait for `Now listening on: http://localhost:5080`. The first run restores packages, so give it a
minute.

The database is created from the EF migration and seeded on startup, so there is no separate setup
step. The file lands at `backend/src/AccessHub.Api/accesshub.db` and is git-ignored.

Check it is up:

```bash
curl http://localhost:5080/health
```

→ `{"status":"ok"}`

**Terminal 2 — frontend** (http://localhost:3000)

```bash
cd frontend
npm install
npm run dev
```

`npm install` is only needed the first time.

Then open **http://localhost:3000**. The user switcher is top right in the header — pick a user from
section 5 and follow the demo flow in section 6. Start as **alice@example.local**.

The frontend talks to `http://localhost:5080` by default. To point it elsewhere, copy
`frontend/.env.local.example` to `frontend/.env.local` and edit `NEXT_PUBLIC_API_BASE_URL`.

To stop: `Ctrl+C` in each terminal.

### Start over with empty data

The database keeps whatever you create, so after a demo run the lists are no longer empty. To get
back to a clean install — seeded users and applications, zero access requests, ids starting at 1:

```bash
# 1. stop the backend (Ctrl+C), then
rm backend/src/AccessHub.Api/accesshub.db*
# 2. start it again
cd backend/src/AccessHub.Api
dotnet run
```

PowerShell: `Remove-Item backend\src\AccessHub.Apiccesshub.db*`

The file must be deleted while the backend is stopped — a running API holds it open. The seed only
creates the five users and the two applications; it never creates access requests, so a fresh
database always starts with an empty list.

### Windows PowerShell

The commands above work unchanged in PowerShell, with two differences:

- Windows PowerShell 5.1 has no `&&`. Run one command per line, not `cd x && dotnet run`.
- `curl` in PowerShell is an alias for `Invoke-WebRequest`. Use `curl.exe` when you want the flags
  from the examples in section 6, for example `curl.exe -i -X POST ...`.

### If something does not start

| Symptom | Fix |
|---|---|
| `Failed to bind to address http://localhost:5080` | Something else holds the port. Stop it, or run `dotnet run --urls http://localhost:5081` and set `NEXT_PUBLIC_API_BASE_URL` to match. |
| Frontend loads but every call fails | The backend is not running, or it is on another port. Check `curl http://localhost:5080/health` first. |
| `MSB3027` / file in use on `dotnet run` or `dotnet test` | A previous backend is still alive and holds `AccessHub.Api.exe`. Stop it, then run again. On Windows: `Get-NetTCPConnection -LocalPort 5080 -State Listen` gives the PID for `Stop-Process -Id <pid>`. |
| Restore fails against a private feed | The root `NuGet.config` pins restore to nuget.org. Run from the repository root so it is picked up. |
| Data looks wrong after experimenting | Stop the backend, delete `backend/src/AccessHub.Api/accesshub.db`, start it again. It re-creates and re-seeds. |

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

Stop the backend first: a running API locks `AccessHub.Api.exe` and the build fails with `MSB3027`.

| File | Covers |
|---|---|
| `WorkflowTests.cs` | Standard flow, Production flow, Admin flow, audit trail, rejection, terminal states |
| `AuthorizationTests.cs` | Wrong approver, self-approval, auditor restrictions, spoofed payload, unknown caller, 404 |
| `IdempotencyAndConcurrencyTests.cs` | Repeated submit, two simultaneous submits, stale version, two simultaneous decisions |
| `ValidationTests.cs` | Missing and malformed input, unknown application, ProblemDetails shape |

**There is no frontend test suite.** Every rule worth testing is a server-side rule, and the server
is where it is enforced and tested; the frontend hides buttons the current user cannot use, which is
ergonomics, not a security boundary. Frontend component tests are recorded as a deliberate omission
in `REVIEW.md` §2.3 and as deferred work in §3.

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
