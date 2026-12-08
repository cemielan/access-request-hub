# Suggested commit and tag sequence

You are making every commit yourself, so nothing in this repository is committed yet. The assessment
requires a Git history with the tags `assessment-start` and `phase-1-complete`, with `PLAN.md`
written before the main implementation.

This sequence reproduces that order from the current working tree. Run it from the repository root.

```bash
git add .gitignore NuGet.config PLAN.md
git commit -m "chore: repository skeleton, plan before implementation"
git tag assessment-start

git add backend/AccessHub.slnx backend/src/AccessHub.Api/Domain backend/src/AccessHub.Api/Data \
        backend/src/AccessHub.Api/AccessHub.Api.csproj
git commit -m "feat(db): domain model, EF Core schema with check constraints, migration and seed"

git add backend/src/AccessHub.Api
git commit -m "feat(api): access request endpoints with idempotent create and optimistic concurrency"

git add backend/tests
git commit -m "test: workflow, authorization, idempotency and concurrency integration tests"

git add frontend
git commit -m "feat(web): user switcher, request form, my requests, approval inbox and audit timeline"

git add README.md AI_USAGE.md REVIEW.md INTEGRITY.md COMMITS.md
git commit -m "docs: README, AI usage, self-review and integrity declaration"

git tag phase-1-complete
```

Before tagging `phase-1-complete`, confirm the suite is green:

```bash
cd backend && dotnet test
```

Delete this file before submitting if you would rather it not appear in the repository.
