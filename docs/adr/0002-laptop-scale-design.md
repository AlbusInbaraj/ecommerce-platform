# ADR-0002: Laptop-scale design (v0.2) is the implementation baseline

- **Status:** Accepted (2026-11-26)
- **Context:** The only machine is a 2-core / 15 GB laptop. Design v0.2 (5 services with modules, one Angular app,
  Aspire Dashboard, k3d) was approved; v0.1 is archived in `docs/archive/v0.1-full-scale/` as the scale-up path.
- **Decision:** Implement v0.2. Defaults taken for open decisions: USD/en-US (D1), Wolverine (D3, to be validated
  by spike S3), no guest checkout (D4), identity first (D7), 5 services (D8). The repository currently stays on the
  NTFS data partition (D9 not applied); it can be moved later without changes.
- **Consequences:** Memory is measured every phase (`scripts/mem-report.sh`, budget 5 GB).
