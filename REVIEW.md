# REVIEW.md — Phase 1 self-review

A pass over the submission asking one question: what would stop this from being deployed, and what
have I deliberately chosen not to do within the timebox.

Severity: **High** = would block a release. **Medium** = must be fixed before real users.
**Low** = worth doing, not urgent.

---

## 1. Findings

| # | Finding | Severity | Action | Status | Evidence |
|---|---|---|---|---|---|
| 1 | Idempotency originally used read-then-insert, which two concurrent submits defeat | High | Always insert; let the UNIQUE index pick the winner and return the existing row on violation | **Fixed** | `ConcurrentSubmissions_WithTheSameKey_CreateOneRow` — two parallel POSTs, one `201`, one id |
| 2 | Concurrency token compared the freshly-read version, so a second approver could silently overwrite the first | High | Set the EF original value from the client-supplied version before saving | **Fixed** | `ADecision_AgainstAStaleVersion_IsRefused`, `ConcurrentDecisions_AgainstTheSameVersion_OnlyOneWins` |
| 3 | A globally unique `ClientRequestId` would return another user's request to whoever guessed their key | High | Scope the unique index to `(requester_id, client_request_id)` | **Fixed** | Migration `InitialSchema`; cross-user collision is now impossible by construction |
| 4 | List endpoints returned `500`: SQLite cannot `ORDER BY` a `DateTimeOffset` | High | Order by the identity column, which follows creation order | **Fixed** | Three tests went from `500` to green; `dotnet test` is 24/24 |
| 5 | `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 carries a known high-severity advisory (GHSA-2m69-gcr7-jv3q) via EF Core | High | Pin `SQLitePCLRaw.bundle_e_sqlite3` 3.0.5 explicitly | **Fixed** | `dotnet build` no longer emits `NU1903`; suite re-run after the pin |
| 6 | Identity is a request header, so any caller can claim any seeded user | High (production) / Accepted (assessment) | Confined to one middleware; every authorization decision reads the resolved entity, never the payload | **Accepted, documented** | See §2.1; `AnUnknownCaller_IsRejected`, `TheRequesterComesFromTheSession_NotThePayload` |
| 7 | A rejection could in principle be written without a reason if a future code path forgot the check | Medium | Added a CHECK constraint: a `Rejected` row must have a non-empty `decision_reason` | **Fixed** | Migration `ck_access_requests_reject_reason`; `Rejection_WithoutAReason_IsRejectedAsInvalid` |
| 8 | Enum columns were plain text and could hold any string if the application misbehaved | Medium | CHECK constraints on `status`, `environment`, `access_level` | **Fixed** | Migration `InitialSchema` |
| 9 | An uninvolved user could read any request by id | Medium | `GetAsync` allows the requester, their manager, the application's system owner, and auditors only | **Fixed** | `AnUninvolvedUser_CannotReadARequest` |
| 10 | Erin is an auditor, but nothing stopped her from being treated as an approver | Medium | Explicit refusal in `AuthorizeDecision`, plus auditor-only access to `?scope=all` | **Fixed** | `AnAuditor_ReadsEverything_ButApprovesNothing`, `ANonAuditor_CannotListEveryRequest` |
| 11 | A 500 would have returned the exception message to the caller | Medium | The handler returns a generic detail for unexpected errors and logs the exception server-side | **Fixed** | `Program.cs` exception handler |
| 12 | CORS allowed any origin in the generated scaffold | Low | Restricted to `localhost:3000` | **Fixed** | `Program.cs` |
| 13 | The audit timeline showed only the destination status, which does not explain a two-step approval | Low | Added `from_status` to every event | **Fixed** | `AuditTrail_RecordsEveryTransition_WithBothStatuses` |
| 14 | A user with no manager could submit a request that could never be routed | Low | Rejected at creation with a `400` that says why | **Fixed** | `AccessRequestService.CreateAsync` |

**Test status at submission:** `dotnet test` → 24 passed, 0 failed.
**Build status:** backend and `next build` both clean, no advisories.

---

## 2. Known limitations

### 2.1 Authentication is simulated

`X-User-Email` is trusted as an identity claim. Anyone who can reach the API can present any seeded
address. This is what the brief allows, and it is the single largest gap between this and something
deployable.

What makes it a contained gap rather than a structural one: identity resolution happens in exactly
one middleware, and everything downstream works from the resolved `User` entity. Replacing it with a
validated token means changing that middleware; no authorization rule moves. The rules themselves
are already enforced server-side and tested by calling endpoints as the wrong user.

### 2.2 SQLite

Chosen so the assessor runs one command. It brings real constraints, which is what this submission
needs from a database. It does not bring a server-generated `rowversion` (the token is an
application-incremented `int`), and it serialises writers, so the concurrency tests prove the
semantics rather than behaviour under load. Moving to PostgreSQL or SQL Server is a connection
string, a provider package, and a regenerated migration.

### 2.3 Not built, on purpose

- **No pagination or search.** The brief says they are not required, and with seeded data they would
  be scaffolding around an empty table.
- **No frontend component tests.** Every critical business rule is proved in the backend integration
  tests, where the rule actually lives. Frontend tests here would assert that a button calls a
  function.
- **No refresh or polling on the inbox.** The inbox has a manual Refresh button. Live updates are a
  real feature with real cost; a stale list that reloads on demand is honest and small.
- **No structured logging sink, metrics, or tracing.** Console logging at the transition boundaries
  is enough to follow a request through, which is what section 3.2 asks for.
- **No rate limiting.** Nothing here is reachable from outside localhost.

### 2.4 Smaller rough edges

- **Error messages are English only.** The UI is English throughout; no localisation layer.
- **Switching users reloads the page.** It is the cheapest way to guarantee no list belonging to the
  previous user survives in memory. A router refresh plus cache invalidation would be smoother and is
  not worth the complexity at this size.
- **The audit trail is append-only by convention and by access path**, not by database permission.
  The application never issues `UPDATE` or `DELETE` against `audit_events`, but a privileged
  connection could. A production deployment would enforce this with table permissions or triggers.
- **`GET /api/users` is unauthenticated**, because the switcher needs it before anyone is signed in.
  It exposes the five seeded display names and addresses. With real authentication this endpoint
  disappears along with the switcher.

---

## 3. Deferred work

Ordered by what I would do first with more time.

1. **Replace the header with real session handling** — a signed cookie or bearer token, validated in
   the existing middleware. Highest value, smallest blast radius.
2. **Enforce append-only on `audit_events` at the database level** — revoke `UPDATE`/`DELETE` or add
   a trigger, so the guarantee does not depend on application discipline.
3. **A conflict-aware reload in the UI** — the detail page reloads after a `409`, but the user has to
   re-read the page to see what changed. A diff ("Carol approved this 2 seconds ago") would make the
   conflict explicable rather than merely visible.
4. **Move to PostgreSQL** and use a real `xmin`/`rowversion` token, removing the one place where the
   application rather than the database owns the concurrency value.
5. **A few frontend component tests** around the create form's validation and the detail page's
   conflict branch — the two places where UI logic is more than rendering.
6. **Policy versioning that does something** — `policy_version` is stored on every request and never
   read. It is there so Phase 2 can change the routing rules without rewriting history. Until Phase 2
   defines the change, reading it would be speculative.

---

## 4. What I would want a reviewer to check first

- `AccessRequestService.DecideAsync` — the ordering of the terminal check, the self-approval check,
  the role check, and the version check. The order determines which status code a caller gets when
  more than one rule applies, and it is a deliberate choice: authorization before staleness, so a
  stale version never reveals that a request exists to someone not involved in it.
- The composite unique index in `InitialSchema`, which is the whole of the idempotency guarantee.
- `AuthorizeDecision` against §2.6 of the brief, rule by rule.
