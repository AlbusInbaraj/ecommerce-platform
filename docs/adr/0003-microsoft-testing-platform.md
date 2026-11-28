# ADR-0003: xUnit v3 on Microsoft Testing Platform; coverlet.MTP for coverage

- **Status:** Accepted (2026-11-26)
- **Context:** xUnit v3 (4.x) runs on Microsoft Testing Platform (MTP). The .NET 10 SDK no longer runs MTP tests
  through the VSTest bridge, so `dotnet test` failed until MTP mode was enabled. `coverlet.collector` only works with VSTest.
- **Decision:** Enable MTP in `backend/global.json` (`"test": { "runner": "Microsoft.Testing.Platform" }`); use
  `coverlet.MTP` (MIT) for coverage. Test commands use the MTP syntax:
  `dotnet test --project <path> --filter-trait "Category=Unit" --coverlet --coverlet-output-format cobertura`.
- **Consequences:** Test projects are executables (`OutputType=Exe`). The design docs' generic `--filter Category=Unit`
  examples should be read as `--filter-trait "Category=Unit"`.
