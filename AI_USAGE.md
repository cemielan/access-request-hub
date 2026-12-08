# AI_USAGE.md

AI assistance was used throughout: planning, code generation, test writing, and review. The tool was
**Claude Opus (Claude Code)**. What follows is the handful of exchanges that actually changed the
shape of the submission, and the things the AI got wrong that I had to catch.

Everything below was verified by running it. Where I say a test caught something, that test is in
the repository and fails if the fix is reverted.

---

## 1. Idempotency: read-then-insert → insert-then-catch

**Ask.** "Create must be idempotent on `ClientRequestId`, including two requests arriving at the same
instant."

**Suggestion.** Look the key up first; if nothing is found, insert.

**Decision — rejected.** That is the race it is meant to prevent. Two concurrent callers both read
nothing, both insert, and you get two rows — exactly the duplicate the business case complains about.

**What I did instead.** Always attempt the insert and let a UNIQUE index decide. On a constraint
violation, re-read the winning row and return it with `200` instead of `201`. The database settles
the race; application timing never gets a vote.

**Why it matters.** `IdempotencyAndConcurrencyTests.ConcurrentSubmissions_WithTheSameKey_CreateOneRow`
fires two submissions in parallel and asserts exactly one `201` and one distinct id. Under the
original suggestion that test fails.

---

## 2. Optimistic concurrency: whose version is in the WHERE clause?

**Ask.** "Two approvers act on the same request at nearly the same time. Only one may win."

**Suggestion.** Mark `Version` as an EF concurrency token and increment it on save.

**Decision — accepted, then corrected.** The token was right; the usage was not. Because the entity
is loaded fresh inside the request, EF puts the *just-read* version in the `WHERE` clause. Both
approvers then read the current value and both succeed in turn — the second silently overwrites the
first, which is the bug, not the fix.

**What I did instead.** Override the original value with the version the **client** supplied:

```csharp
db.Entry(request).Property(r => r.Version).OriginalValue = dto.Version;
```

Now the `UPDATE` carries the version the approver actually saw on screen. The loser gets a
`DbUpdateConcurrencyException`, which becomes a `409` with a message that says to reload.

**Why it matters.** This is the difference between a concurrency token that looks right in a code
review and one that works. `ADecision_AgainstAStaleVersion_IsRefused` proves it both ways: stale
version → `409`, same call with the current version → `200`.

---

## 3. Which invariants belong in the database

**Ask.** "Which rules should the database enforce rather than the application?"

**Suggestion.** Foreign keys and the unique index; keep enum and reason checks in C#.

**Decision — changed.** The brief asks for constraints that survive a bug in the application layer,
and the application layer is exactly what I would be trusting. I added CHECK constraints for the
enum values, a non-empty justification, a positive version, and the rule that a `Rejected` row must
carry a non-empty `decision_reason`.

**What I did instead.** Declared them in the model so they end up in the generated migration's
`CREATE TABLE`, rather than appended as raw SQL — SQLite cannot `ALTER TABLE ADD CONSTRAINT`, so an
append-afterwards approach would not have survived a rebuild from scratch.

**Follow-on.** The constraints referenced snake_case columns that did not exist, because EF was
still generating PascalCase names. I added a naming convention that maps every column to snake_case,
which made the schema and the hand-written SQL agree.

---

## 4. The audit event's shape

**Ask.** "Generate an audit event record for each transition."

**Suggestion.** Event type, actor, timestamp, resulting status.

**Decision — changed.** Fine until I built the timeline and read it: *"Bob approved → Waiting for
system owner"* is a sentence a user can act on; *"Bob approved"* on a request that is still pending
reads like a bug report. I added `from_status`, so each entry explains the move rather than just the
destination.

**Why it matters.** The audit trail exists to answer "why is this request where it is". A
destination alone does not answer that for a two-step approval.

---

## 5. Scope of the idempotency key

**Ask.** "What happens if a different user submits with a `ClientRequestId` that already exists?"

**Suggestion.** Keep the key globally unique and return the existing request.

**Decision — rejected, then redesigned.** Returning it would hand one user another user's request —
a data leak reachable by guessing keys. My first fix was a global unique index plus an explicit
ownership check, which worked but added a branch that existed only to apologise for the index.

**What I did instead.** Made the index composite: `(requester_id, client_request_id)`. The key is
scoped to its submitter, so a collision across users is not possible and the branch disappeared.
A retry by the same user still collapses to one row, which is what the requirement asks for.

---

## Three things AI got wrong

**1. `ORDER BY` on a `DateTimeOffset` in SQLite.** Every list endpoint was generated with
`OrderByDescending(r => r.CreatedAt)`. It compiles, and it throws at runtime:
*"SQLite does not support expressions of type 'DateTimeOffset' in ORDER BY clauses."* Three tests
went red with a `500` before any of this reached a browser. The fix is to order by the identity
column, which increases with creation order anyway. The lesson is that "it builds" says nothing
about a provider-specific translation — only running it does.

**2. A concurrency test that was not testing concurrency.** The generated test approved a request as
Bob, then had Bob act again with a stale version and asserted `409`. It failed with `403` — because
after Bob's approval the request belongs to the system owner, so authorization refused him before
the version was ever checked. The assertion was right about the status code it wanted and wrong
about why, which is the kind of test that passes for the wrong reason once someone "fixes" it. I
rewrote it so the stale caller is genuinely authorized (Carol, the system owner) and the only thing
that can refuse her is the version — and added the positive case, so the test proves staleness was
the cause rather than some unrelated rejection.

**3. A vulnerable transitive dependency, left silent.** The generated project files pulled
`SQLitePCLRaw.lib.e_sqlite3` 2.1.11 through EF Core, which carries a known high-severity advisory
(GHSA-2m69-gcr7-jv3q). The AI never mentioned it; it was in the build output as `NU1903` every
single time, under a "Build succeeded". I pinned `SQLitePCLRaw.bundle_e_sqlite3` 3.0.5 explicitly
and re-ran the suite. Build warnings are not noise to scroll past, and an assistant that is quiet
about one is not the same as there not being one.

**Underlying pattern.** The AI was reliably good at the shape of a solution and unreliable about the
places where the shape meets a specific runtime: this database's SQL translation, this ORM's
change-tracking semantics, this package graph. Those are the places I had to read the code and run
it rather than accept it.
