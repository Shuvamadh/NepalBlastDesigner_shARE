# NepalBlastDesigner - Engineering Standards (BINDING)

Adopted 2026-10-31 (owner request: "make sure the codebase will follow standards so that it will be robust
on the long term ... so we will have less errors and bugs"). Applies to every change by any person or
agent, on any PC. A violation is a defect: log it in `DEFECT_LEDGER.md` like any other.

How each rule is enforced is marked: **[CI]** automated in the pipeline, **[Test]** by the test harness,
**[Review]** by the reviewer tier in sec. 5.4. Rules marked *(to enforce: TICKET)* are binding now and
become automatic when that ticket lands (`docs/TICKETS_2026-11.md`).

Order of precedence when rules conflict: safety boundary > engineering correctness > data integrity >
architecture > code style.

---

## 1. Engineering correctness (the most important section)

1.1 **Every formula, constant and table value has a source** - publication + section/page/table, recorded
in the code comment *and* in the `MethodTrace` entry's `Source`. A value that is a project rule or an
approximation says so ("engineering approximation", "project layout rule") and names the ADR that approved
it (sec. 5.3). [Review] [Test: trace-coverage case]

1.2 **Evidence hierarchy.** Published method > issued design document > site record > owner judgement
recorded as an ADR > agent assumption (never). Two lessons from 2026-10-31 make this a rule:
- A remark in conversation is not data. The "3-4 kg/m3 on small faces" wording was cited as field
  evidence in code and tests; the owner says it was general wording (DEF-12).
- A trial calculation is not a field reference. The "trial-workbook" matrix row mixed two trial workbooks (DEF-11).
Every field reference carries `record_type` = `site_record` | `design_document` | `trial`; only the first two
may calibrate, validate or justify an acceptance (VAL-5). [Review]

1.3 **Golden cases before formula changes.** A change to an engine formula, constant or catalog value lands
only after a test pins the relevant published worked example or table (VAL-1/2/3 style), and the PR shows
the before/after numbers. [Review] [Test]

1.4 **Independent verification.** Oracle and golden-case expectations are derived from the sources, never
from engine code or engine constants (VAL-4). [Review]

1.5 **No silent changes to the engineer's input.** Every clamp, default or substitution of a user value
produces a trace entry and a warning (ENG-20). [Review] [Test]

1.6 **No tuning to hit a target.** If a result misses its target band, report the residual (warning,
`DEFECT_LEDGER.md`); only the engineer-of-record accepts it, in writing, with a count limit
(`DEVELOPMENT_LIFECYCLE.md` sec. 9). [Review]

1.7 **Units.** SI inside the engine (m, kg, s, m2, m3); millimetres only for diameters at the model
boundary, named `...Mm`; ambiguous quantities carry a unit suffix (`LengthM`, `DiameterMm`, `ChargeKg`,
`TimeMs`, `AngleDeg`). Conversions go through named helpers, never inline factors. [Review]

1.8 **Numerics and determinism.** `double` throughout; equality with named tolerances; stable ordering
(every `OrderBy` on a geometric key has a tie-breaker); `CultureInfo.InvariantCulture` for every parse and
format; no randomness and no clock reads in engine results (only `ComputedAt`). The same input gives the
same output on Windows, macOS and Linux. [Test: cross-platform CI, INF-15]

1.9 **The MethodTrace is an API.** Item names are a contract (downstream modules read them by name): add,
never rename or reuse; `Formula` and `Source` are mandatory; trace the value actually applied, not the
value intended. [Test]

1.10 **Warning codes** live in one registry (code, severity, phase, meaning, the test that triggers it).
Append only; never renumber or reuse; every code has a test that fires it. *(to enforce: INF-22)*

1.11 **Domain invariants are tests** - containment, symmetry, drillability floor, empty holes never
charged, firing order, specific-charge sanity band, and (once ENG-17/18/19 land) one hole per interval in
cut quadrangles 1-2, expansion ratio >= 1.8, empty-to-first-charged-hole distance >= 1.5 dg. [Test]

1.12 **Safety boundary** (non-negotiable): design-level civil tunnel blasting only - no explosive
formulation or device content; the engineering disclaimer and the approval workflow are never weakened.

---

## 2. Architecture

2.1 **Dependency direction** is fixed: Core <- Engine <- Export; Data and Intelligence depend on Core only;
UI may depend on everything; nothing depends on UI. Never add a reverse reference. [CI: build]

2.2 **The engine is pure**: input in, `BlastDesign` out; no file, network, UI or clock access; no mutable
static state. New engine work is split into named stages with typed results (`CutDesign`, `FiringPlan`,
zone geometry with provenance) so each stage can be tested alone. [Review]

2.3 **No engineering arithmetic in the UI.** The UI collects input, calls the engine, shows results. [Review]

2.4 **Size limits for new code**: no new file over ~600 lines, no new method over ~80 lines without a
comment explaining why; `MainForm.cs` and `Program.cs` may only shrink (INF-17). [Review]

2.5 **Persistence**: every new or changed `DesignInput`/project field bumps the schema version, loads old
files with a documented default, and has a save -> load round-trip test. [Test]

2.6 **Dependencies**: offline only - no network calls, no telemetry. No new NuGet package beyond the SQLite
stack without an ADR. SDK-built-in analyzers are allowed (they are not packages). [Review]

---

## 3. Code quality

3.1 C# 12, file-scoped namespaces, **nullable enabled everywhere**: no `#nullable disable`; the
null-forgiving `!` only with a comment saying why it is safe. [CI]

3.2 **Warnings are errors** in every project; .NET analyzers at `latest-recommended`; any suppression is
listed with a reason in one place (`.editorconfig` or `GlobalSuppressions.cs`). *(to enforce: INF-19)*

3.3 **Formatting** per `.editorconfig` (UTF-8, final newline, 4-space indent, naming rules);
`dotnet format --verify-no-changes` runs in CI. *(to enforce: INF-21)*

3.4 **Errors**: user-input problems are returned as `ValidationResult`/warnings, not thrown; exceptions mean
programmer errors; never swallow an exception (a `catch` reports or rethrows); the UI keeps the user's state
after an error and shows what went wrong. [Review]

3.5 **Named constants**: every engineering number is a named constant with its source comment (0, 1, 2 in
plain arithmetic excepted). [Review]

3.6 **Comments explain why** and cite sources for formulas; no commented-out code; no TODO without a
backlog ID. [Review]

3.7 **Naming**: PascalCase types and members, camelCase locals, unit suffixes (1.7), domain abbreviations
only from the glossary (SC, PPV, NTNU, DoED, SPR, RMR, Q, kbl). [Review]

---

## 4. Testing

4.1 **Layers**: unit invariants -> stage golden tests -> published worked examples end to end -> field cases
(`site_record`/`design_document` only) -> verification matrix -> UI smokes and screenshots. Engine changes
need the first five; UI changes need the last. [CI]

4.2 **Every bug fix adds a test that fails without the fix** - prove it once by reverting the fix locally
(the practice behind DEF-4 and DEF-8). [Review]

4.3 **Every new engineering value** has a test asserting the value and its trace entry. [Test]

4.4 **Baselines** (G1 drift, approved patterns) are re-approved only by the owner, against a written delta
summary. Agents never run `--approve-baseline`. [Review]

4.5 **Platform-independent tests**: no CRLF, culture or path-separator assumptions; the engine suite runs
on Linux in CI. *(to enforce: INF-14/INF-15)*

4.6 **Known-failing tests** carry a ticket ID, are reported as XFAIL, and the flag is removed when they
pass (XPASS). Never delete a failing test to get green. [Test]

---

## 5. Change control and process

5.1 One backlog item per branch (`item/<ID>-<slug>`); small PRs (aim < 400 changed lines excluding
generated files and docs); rebase before PR; the owner merges. Start every session with `git status`,
`git branch -vv`, `git log --oneline -5` - the SSD is shared between PCs and agents.

5.2 **Definition of Done** (extends `DEVELOPMENT_LIFECYCLE.md` sec. 6): build with 0 warnings; Engine.Tests
pass; matrix has no new FAIL family; required smokes and screenshots green (Windows CI) for UI changes; new
values traced; `PRODUCT_BACKLOG.md`, `DEFECT_LEDGER.md` and a `SESSION_HANDOFF.md` entry updated; an ADR for
any owner decision.

5.3 **Architecture/engineering decisions are ADRs**: `docs/adr/NNNN-<slug>.md` (context, options, decision,
consequences, date, who decided). Owner decisions OD-1..OD-8 become ADRs when answered; earlier owner
decisions get back-filled as ADRs when touched. *(to enforce: INF-20)*

5.4 **Review tiers**: Opus reviews every diff under `src/NepalBlastDesigner.Engine/**`, any Core
`*Catalog*.cs`, the oracle and golden-case expectations, and UI architecture; Sonnet implements specified
tickets; Haiku does mechanical sweeps. Non-Opus sessions follow the stop-and-ask rule in `AGENTS.md`.

5.5 **Releases**: semantic versioning from v1.0 (MAJOR.MINOR.PATCH); a `CHANGELOG.md` entry per release that
lists every engineering-value change separately; tag every release; never overwrite a `dist` folder;
release only through `scripts/release.ps1` (never `-SkipTests`).

5.6 **Defects**: each gets a root cause in `DEFECT_LEDGER.md` and a test or matrix check that would have
caught it.

---

## 6. Data and documentation

6.1 **Client data**: shipped code, traces and exports use neutral field-reference IDs; the ID-to-project
mapping and permission status stay private (INF-18, owner's paper rule 2).

6.2 **Citations** are checked (title, authors, year, DOI) before they enter code or a paper (DOC-5 lesson).

6.3 **One source of truth per topic**, listed in `REQUIREMENTS_INDEX.md`; superseded documents carry a
banner pointing to their replacement; `SESSION_HANDOFF.md` stays newest-first and small (INF-16).

6.4 **Owner statements** are recorded with date and context and labelled as owner judgement - never
presented as field data.

---

## 7. Repository hygiene

`.gitattributes` normalises line endings (`* text=auto`); `.gitignore` excludes build output, `dist/`,
`ErrorReports/`, `._*`, `.DS_Store`; never commit secrets, client documents or large binaries; delete macOS
`._*` files from the SSD after working on a Mac (`find . -name '._*' -delete`, including inside `.git`).

---

## 8. Enforcement map

| Rule | Enforced by | Ticket |
|---|---|---|
| 1.3, 1.4 golden cases, independent oracle | Engine.Tests + matrix | VAL-1..4 |
| 1.5 no silent substitutions | Engine.Tests | ENG-20 |
| 1.8 determinism across OS | Linux + Windows CI jobs | INF-14, INF-15 |
| 1.10 warning registry, one test per code | Engine.Tests | INF-22 |
| 3.1-3.3 nullable, warnings as errors, analyzers, formatting | build + `dotnet format` in CI | INF-19, INF-21 |
| 4.5 platform-independent tests | Linux CI job | INF-15 |
| 5.3 ADRs | review | INF-20 |
| 5.5 releases | `scripts/release.ps1` | REL-1 |
| 6.1 client data | grep check in CI | INF-18 |
