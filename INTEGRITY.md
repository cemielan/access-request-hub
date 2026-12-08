# INTEGRITY.md

I confirm that this submission represents my own engineering work.
AI-assisted tools were used as documented in AI_USAGE.md.
I reviewed the submitted code and can explain its architecture, behavior,
known limitations, security implications, and trade-offs.

Date: <!-- fill in on submission, e.g. 2026-12-08 -->
Primary AI tools used: Claude Opus via Claude Code (planning, code generation, test authoring, review)
External human assistance: None
Starter/template code used: `dotnet new web`, `dotnet new xunit`, `create-next-app` — unmodified
official scaffolds, with the generated placeholder pages and styles removed.
External repositories/snippets copied or adapted: None

## Scope of my review

I read every file in this repository before submitting it. Specifically:

- I ran the full test suite (`dotnet test`, 24 passing) and both builds, and I ran the seven required
  demo scenarios end to end against a live backend.
- I can explain why the idempotency guarantee lives in a unique index rather than in application
  code, and what breaks if it moves.
- I can explain why the concurrency check uses the client's version rather than the version the
  server just read, and I corrected the implementation where it did not.
- I can explain each CHECK constraint in the migration and which application bug it is there to
  survive.
- I know where the security boundary is (`X-User-Email` is trusted; everything downstream is not),
  why that is acceptable for this assessment, and what it would take to close it. This is written up
  in REVIEW.md §2.1 rather than left implicit.

Where the AI produced something wrong, the corrections and how they were caught are in AI_USAGE.md
under "Three things AI got wrong".
