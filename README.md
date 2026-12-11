> **Shared snapshot.** This repository holds only the main source code of NepalBlastDesigner, taken from `master` at commit `379ced3`. Work branches, history, internal notes, private field data and reference PDFs are not included, so a few links and scripts mentioned below are absent here.
>
> **Just want to run it?** Go to [Releases](../../releases), download the newest `RoundCAD-beta-...-win-x64.zip`, extract it and run `NepalBlastDesigner.UI.exe` (Windows 10/11, 64-bit, no install). If SmartScreen warns, click More info > Run anyway.

# NepalBlastDesigner

NepalBlastDesigner is an offline Windows desktop application for hydropower tunnel and shaft drill-and-blast design, focused on Nepal Himalayan geology.

The software helps engineers prepare blast design documentation: tunnel section geometry, rock/geology basis, drilling and explosive inputs, cut selection, hole pattern layout, charging/delay schedule, DXF drawing, CSV schedule, HTML blast-passport report, field-result logging, and local data-driven calibration support.

It is an engineering decision-support and documentation tool. Final design, approval, and execution remain the responsibility of a qualified blasting engineer under applicable statutory requirements.

## Current executable

Version numbers advance often - check `SESSION_HANDOFF.md`'s latest entry (or `ls dist\`) for the
current highest `dist\NepalBlastDesigner_vNNN` rather than trusting a hardcoded number here.

## Build from source

Requirements: Windows 10/11, a .NET SDK 8.0.422 or newer (`global.json` sets `rollForward:
latestMajor`; known good: 8.0.4xx and 10.0.4xx) and the .NET 8 runtime, which runs the `net8.0` tests and app.

```powershell
dotnet build NepalBlastDesigner.sln -c Release
dotnet test NepalBlastDesigner.sln -c Release --no-build   # known no-op, see below
dotnet tests\NepalBlastDesigner.Engine.Tests\bin\Release\net8.0\NepalBlastDesigner.Engine.Tests.dll   # the real assertions
dotnet tests\NepalBlastDesigner.Engine.Tests\bin\Release\net8.0\NepalBlastDesigner.Engine.Tests.dll --probe all   # or --probe <case> / --probe-sweep; writes verification\results\current\probe_<case>.md (VAL-0)
dotnet publish src\NepalBlastDesigner.UI -c Release -r win-x64 -o dist\NepalBlastDesigner_vNNN
```

`NepalBlastDesigner.Engine.Tests` is a console app (`OutputType=Exe`), not a VSTest project, so
`dotnet test` on the solution silently runs nothing - run its built `.dll` directly for the real
pass/fail output. Or run `pwsh -File scripts\release.ps1`, which does build + both test paths +
the required UI smokes + publish to the next free `dist\NepalBlastDesigner_vNNN` folder in one
step, and never overwrites an existing dist folder.

## Current product direction

The project now follows one unified development path:

Project Settings -> Geometry -> Geology -> Drilling & Explosives/Charging/Firing -> Compute -> Results/Export -> Field Result/Learning

Primary current targets:

- Deterministic blast pattern calculation for two production methods: NTNU parallel cut and Swedish-Holmberg/Olofsson/Langefors wedge/V-cut.
- Clean CAD-style canvas with local tunnel coordinates, rulers, section drawing, hole labels, delay labels, and readable legends/details outside the main face drawing where practical.
- Fixed bottom/right drilling section panes with movable horizontal and vertical section cut lines on the face. Double-click a section line to reset it to the centre.
- Engineering output tables modeled on field drawing practice, including field-style grouped blast-parameter schedules.
- DXF, HTML, and CSV exports with clear title blocks, delay tables, MethodTrace audit content, and approval disclaimer.
- SQLite/.nbdproj project persistence, explosive/geology reference data, field-result logging, and local engineer-approved calibration suggestions.

## Source layout

- `src/NepalBlastDesigner.Core` - domain models, enums, geometry profiles, reference catalogs.
- `src/NepalBlastDesigner.Engine` - calculation engines, pattern layout, warnings, predicted outcomes.
- `src/NepalBlastDesigner.Export` - DXF, HTML, CSV/XLSX/PDF-style output helpers.
- `src/NepalBlastDesigner.UI` - WinForms desktop UI and smoke commands.
- `src/NepalBlastDesigner.Data` - SQLite persistence.
- `src/NepalBlastDesigner.Intelligence` - local analytics and calibration support.
- `tests/NepalBlastDesigner.Engine.Tests` - engine regression tests.

## Verification commands

Useful smoke checks:

```powershell
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-report-set
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-dxf-cut-stage-table
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-basic-shapes
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-pattern-audit
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-ui-startup
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-quick-design-wizard
dotnet src\NepalBlastDesigner.UI\bin\Release\net8.0-windows\NepalBlastDesigner.UI.dll --smoke-sheet-furniture artifacts
```

`scripts\release.ps1` runs the full required set (`--smoke-ui-startup`, `--smoke-pattern-audit`,
`--smoke-report-set`, `--smoke-quick-design-wizard`, `--smoke-dxf-cut-stage-table`,
`--smoke-sheet-furniture`) against both the build output and the published exe.

## Legacy files

The August 2026 browser prototype (`index.html`, `app.js`, `styles.css`) now lives in
`docs/archive/web-prototype-2026-08/`. Current development goes under `src/`.

## Documentation map

The repository root keeps only the files you need every session: this README, `AGENTS.md`,
`SESSION_HANDOFF.md`, `PRODUCT_BACKLOG.md` and `DEFECT_LEDGER.md`. Everything else is under
`docs/`, grouped by purpose; `docs/README.md` lists every document and where each one moved from.
## Plan and standards

The November 2026 v1.0 plan is `docs/ROADMAP_2026-11.md` (ticket specs in `docs/TICKETS_2026-11.md`).
All work follows the binding `docs/ENGINEERING_STANDARDS.md`.
