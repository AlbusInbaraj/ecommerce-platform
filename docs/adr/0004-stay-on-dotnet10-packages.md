# ADR-0004: Pin framework packages to 10.x although .NET 11 has shipped

- **Status:** Accepted (2026-11-26)
- **Context:** By P0, .NET 11 (STS) packages were the latest on NuGet (ASP.NET Core, EF Core, Npgsql EF provider,
  Npgsql.OpenTelemetry 11.0). TD-01 targets .NET 10 LTS. Mixing majors breaks builds (e.g. Npgsql 10 vs 11).
- **Decision:** `Directory.Packages.props` pins ASP.NET Core, EF Core, Microsoft.Extensions.*, Npgsql and
  EFCore.NamingConventions to the latest **10.x**. Dependabot ignores their major updates.
- **Consequences:** Upgrade deliberately to .NET 12 LTS (Nov 2027) as a planned task.
