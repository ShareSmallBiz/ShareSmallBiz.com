# ShareSmallBiz.com Constitution

A community web application for small businesses.

## Core Principles

### I. Thin Controllers, Logic in Services

- Business logic MUST live in provider or service classes. Controllers delegate to them.
- Register services through `AddXyzServices()` extension methods, not inline in `Program.cs`.

### II. Protected Accounts

- Confirmed email and unique email requirements MUST NOT be weakened without explicit owner instruction.
- Keys and passwords MUST come from configuration and MUST NOT be committed.

### III. Safe Data Changes

- Schema changes MUST use timestamped EF Core migrations in the `Migrations` folder.
- `npm run ef:migration:check` MUST pass before a new migration is added.

### IV. Reuse Before Adding

- Reuse existing helpers for slugs, paging, email and HTTP calls.
- Large frontend bundlers and new dependencies need a stated reason.

### V. Useful, Quiet Logging

- Use injected `ILogger<T>` and include key identifiers for complex operations.
- Keep routine logging moderate.

## Technology

- ASP.NET Core on .NET 10, with MVC, Razor Pages and Identity
- EF Core with SQLite
- Bootstrap 5 and Node.js asset scripts

## Governance

- Reviews check changes against these principles.
- The repository owner approves amendments. Record the new version and date below.

**Version**: 0.1.0 (draft, drawn from this repository's documentation) | **Ratified**: pending owner approval | **Last Amended**: 2026-12-16
