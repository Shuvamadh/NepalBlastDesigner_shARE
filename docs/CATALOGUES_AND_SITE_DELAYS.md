# Catalogues and site delay stock (ENG-21 + catalogues, 2026-12-07)

Owner ask (2026-12-07): a database of rocks, drilling rigs and blasting materials, and the option to
design a blast with the delay numbers already on site, next to the program's own best-delay design.

## What a user sees

| Dialog | New input | Effect |
|---|---|---|
| Rock properties > Rock and Water | Rock from catalogue | Fills rock type, description, density, UCS, tensile strength, E, Poisson's ratio and mi where the source publishes them. Predictions and documentation only; pattern density still follows the rock mass class. |
| Drilling and cut details > Equipment | Drill rig (catalogue) | Fills equipment type, a hole diameter inside the rig's range and the published hole depth. W123 if the face, holes or round do not suit the rig. |
| Explosive library | Solar Superpower 80 (25, 32, 40 mm) | Datasheet values (EX-1866 Rev. 01). Specific energy and gas volume are not published on the sheet and stay 0. |
| Initiation and vibration > Delay Series / Site Stock | MS series, LP series, custom series, "Design with the delay numbers I have on site", MS/LP numbers on site | See below. |

## Firing plan

1. `DetonatorPlanEngine` builds the optimal firing order and groups exactly as before.
2. With the generic MS25/LP250 series and no site stock (the default) nothing else happens: designs,
   the G1 baseline and the matrix are unchanged (verified: 3252 PASS / 458 WARN / 26 FAIL / 499 N/A).
3. Otherwise `SiteDelayRetimer` gives each firing group the earliest number of the chosen series (or of
   the site stock) that keeps the DoED gaps: cut 75 ms aim / 60 ms minimum, 100 ms after the cut,
   never inside the 8 ms window. Order and groups do not change.
4. If the stock is too short, neighbouring groups of the same zone are combined first, lightest pair
   first (W126). If that is still not enough, a group shares the previous number (W124, error).
   Gaps below the guidance raise W125. Every step is in `MethodTrace`.

## Sources

- Delay series: generic MS25/LP250 (`DetonatorCatalog`, matches no supplier); Nonel/Exel MS 25 ms
  steps Nos. 1-20 and Nonel LP (LP0 = 25 ms, No. n = n x 100 ms to No. 12; NTNU 2A-05 sec. 5.11),
  both as recorded in `docs/SESSION_LEARNINGS_2026-10-31.md`. Orica Exel LP and Dyno Nobel NA LP are
  NOT listed: the recorded step lists do not add up, and the rule is never to invent a series. Any
  supplier series can be typed as a custom series from the box label or datasheet.
- Rigs: Epiroc technical specifications 9869 0030 01a (Boomer 282), 9869 0090 01c (Boomer S2),
  9869 0093 01 (Boomer M1 L), 9869 0082 01e (Boomer L2), 9869 0223 01b (Boomer L2 D), 9869 0063 01g
  (Boomer E1/E2 C), 9869 0034 01a (Boomer XL3 D), Epiroc product page (Boomer S1), Sandvik
  TS2-034:23ENG (DD311), Atlas Copco product page (BBC 16 W). Values were read from the PDF pages
  (the pdftotext copies shift table rows). Epiroc sheets give minimum hole diameters only, so no
  Epiroc maximum is recorded. A value the document does not state is left empty, not estimated.
- Dyno Nobel NONEL MS 1.1B (ms11b) lists 27 nominal times (0-500 ms in 25 ms steps, then 600-1000 ms)
  but no delay numbers or scatter, so it is not a numbered series here; type it as a custom series.
- Datasheet library: `reference_library/datasheets/` (sources list + `scripts/fetch_datasheets.py`,
  agent `.claude/agents/datasheet-librarian.md`). PDFs live in the owner's reference folder only.
- Rocks: Panthee, Khanal & Singh (2016) J. Nepal Geol. Soc. 50:39-50 Table 2 (Kulekhani III);
  Shrestha et al. (2025) J. Nepal Hydrogeol. Assoc. 2(1):45-65 Table 2; mi from Marinos & Hoek (2000).
- Explosives: Solar Industries TDS Superpower 80, EX-1866 Rev. 01 (06.06.2018).

## Warning codes added

W123 rig mismatch, W124 site delay stock short (error), W125 delay gap below DoED guidance,
W126 same-zone groups combined to fit the stock. All raised by `WarningsEngine.Analyse`, so
Recalculate re-raises them.

## Open

- Indian supplier series (Solar, IDL) need the owner's datasheets before they can be listed (OD-2).
- The Timing-phase firing table and charge per 8 ms window (rest of UI-19) are not part of this change.
- UI changes were compile-checked on Linux only; the Windows UI smokes still need a run.
