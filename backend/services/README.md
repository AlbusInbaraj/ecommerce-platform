# Service template

Every service follows the same layout (docs/MICROSERVICES_DESIGN.md §2). Catalog is the reference implementation.

```text
services/<name>/
├── src/
│   ├── <Name>.Domain/          # Aggregates, value objects, domain events, errors. References only BuildingBlocks.Core.
│   │   └── <Module>/           # One folder per module (e.g. Products, Inventory, Reviews)
│   ├── <Name>.Application/     # Use cases as vertical slices: <Module>/<UseCase>/{Command|Query, Handler, Validator, Dto}
│   │   └── Abstractions/       # Ports (repositories, read stores, publishers) implemented by Infrastructure
│   ├── <Name>.Infrastructure/  # One DbContext (one schema per module), configurations, migrations, adapters
│   └── <Name>.Api/             # Program.cs (composition root) + Endpoints/<Module>/*.cs
└── tests/<Name>.Tests/         # Unit/ (Category=Unit) and Integration/ (Category=Integration, Testcontainers)
```

## Checklist for a new service

1. Create the 4 projects + test project (copy Catalog's `.csproj` files; references only, versions are central).
2. `Program.cs`: `AddServiceDefaults()`, `AddApiDefaults(...)`, `UseServiceDefaults()`, `MapApiDocs()`, `MapApiV1()...`.
3. Every endpoint: explicit `.AllowAnonymous()` or `.RequireAuthorization(...)`, `WithName`, `WithSummary`, `Produces...`.
4. Return `Result<T>` from handlers; map with `result.ToHttpResult(...)` (one place maps errors → status codes).
5. DbContext via `AddServiceDbContext<T>(configuration, schema)`; first migration with
   `dotnet ef migrations add Initial<Name>Schema --project ...Infrastructure --startup-project ...Api --output-dir Persistence/Migrations`.
6. Add the service to `tests/ArchitectureTests/LayerRules.Services`, a solution filter in `backend/filters/`,
   a caller workflow `.github/workflows/svc-<name>.yml`, a route in the gateway, and a launch profile port (510x).
7. Tests: domain unit tests, handler unit tests, and an integration test per endpoint using `PostgresContainerFixture`.

## Conventions

- IDs: `Guid.CreateVersion7()`. Times: `DateTimeOffset` UTC (`IAuditable` timestamps are set automatically).
- Errors: `Error.NotFound/Validation/Conflict/BusinessRule/Forbidden("<service>.<code>", message)`.
- No mediator library: endpoints call `IQueryHandler<,>` / `ICommandHandler<,>` directly.
- Dev-only behaviour behind settings (`Database:MigrateOnStartup`, `Database:SeedDevelopmentData`), never environment checks scattered in code.
