# Owner beta checklists: RoundCAD 0.9.0-beta.1

Status as of 2026-12-09. One checklist per owner item. Tick each step, then write the record where it says.

Where the definitions come from:
- VAL-1, VAL-2, VAL-3: `PRODUCT_BACKLOG.md` rows 103 to 105, and `docs/TICKETS_2026-11.md`.
- UI-30, VAL-10, VAL-11, REL-2, OD-20: no row in `PRODUCT_BACKLOG.md` or `TICKETS_2026-11.md`. Their definitions are in `docs/BETA_PLAN_2026-12-04.md` (sections 3, 4, 6, 8 and the exit criteria table).
- The beta zip comes from `scripts/publish_beta.ps1`: self-contained, one folder, no .pdb, no smoke switch, zipped as `dist\RoundCAD-v<N>-win-x64.zip`. There is no `dist` folder in the repo now (confirm which build to test).

---

## 1. VAL-11: clean-PC install of the beta zip

Definition: install test on a clean PC or VM at 100, 125 and 150 percent scaling. Record: a filled checklist in `verification/` (file name: confirm).

1. Use a clean Windows 10 or 11 PC or VM with no .NET installed. Write down the OS build and the scaling setting.
2. Copy the beta zip to it. Unzip it into a new empty folder. Do not run the program from inside the zip.
3. Run `RoundCAD-v<N>-win-x64\NepalBlastDesigner.UI.exe`. If SmartScreen appears, write down its exact text and what you clicked. The exe is not code-signed (VAL-11 partial run, 2026-12-10), so expect SmartScreen: click More info, then Run anyway.
4. On first start, tick the disclaimer and licence box, then click Start. Note whether the licence text shows.
5. Open **File > Demo round**, press F5, and check that the drawing, Warnings and Method Trace tabs fill in.
6. In **Output > Export**, write a PDF, a DXF and a CSV set. Open each file and note any clipped text.
7. In **Output > Support**, click **Quick start** and check it opens (it opens in Notepad if no .md program is set).
8. Click **Report a problem**, choose a folder, and check one zip is written. A crash log, if any, is `RoundCAD.crash.log` beside the exe or in `%LOCALAPPDATA%\RoundCAD`; that folder only appears after a crash. Nothing is sent over a network.
9. Repeat steps 2 to 8 at 125 and 150 percent scaling. Look for clipped text or a hidden button (KNOWN_ISSUES item 8).
10. Record: PC or VM, OS, scaling, pass or fail for each step, and the exact text of any problem. Save the checklist in `verification/`.

## 2. VAL-10: one real round, checked hole by hole

Definition: one real round designed on the candidate build and checked by a person, hole by hole. Record: a signed note in `verification/`. The tolerance is not set in the repo (confirm with the owner before you start).

1. Pick one real round. Write its inputs down before you open the program: section, rock class, rig, hole diameter, explosive, detonator series, planned advance.
2. Enter the inputs in RoundCAD using QUICK_START sections 3 to 7. Do not copy values from another project.
3. Press F5. Read every warning. No Error may remain (QUICK_START section 8).
4. Open **Method Trace**. Note any line labelled as an engineering approximation, such as the floor band rows (KNOWN_ISSUES item 3).
5. Compare with your own hand design: hole count per zone (cut, invert, contour, row nearest, easers, lifters), drilled length, charge per hole, total kg, specific charge and firing order.
6. Go hole by hole through the Delay table and the Charging table. Tick each hole on a printed copy.
7. Set the tolerance before you compare. Example: hole count exact, charge per hole within your site limit. Write it in the note.
8. Do not change the program to match the round. Record each difference instead. Engineering values are not tuned to a target (CLAUDE.md, core rules).
9. Write the signed note: round ID, date, inputs, each difference with its hole number, the engineer's name, the decision (accept, change or reject) and the signature. Save it in `verification/`.

## 3. REL-2 and OD-20: testers and licence (decision points)

Sources: OD-20 (BETA_PLAN section 8): three to five named engineers, a short evaluation licence, no redistribution. REL-2 (BETA_PLAN section 6): testers named, licence text, how feedback comes back, how often a beta is cut, in a one-page note the owner approves.

1. **Number of testers.** Options: 3, 4 or 5 named engineers (OD-20 range). Decide and list the names.
2. **Licence text.** The draft is `src\NepalBlastDesigner.UI\BetaLicence.txt`, marked as a draft in SESSION_HANDOFF. Options: (a) approve the draft as it is, (b) edit it first. Who approves the wording: confirm.
3. **Redistribution.** OD-20 says no redistribution. Confirm the testers may not pass the zip on to anyone else.
4. **Feedback route.** The program sends nothing (QUICK_START section 12). Options: (a) the tester sends the Report a problem zip by hand to a named person, (b) a shared folder (confirm). Pick one and name the person.
5. **How often a new beta is cut.** The repo sets no rule (confirm). Options: a fixed date, or after each batch of fixes.
6. **The one-page note.** Write it with the four answers above, the tester names and the licence version. The owner approves it and records the date (confirm where the approved note is kept).
7. Check that the licence text shown on first start is the approved text (`BetaLicence.txt` is the file in the UI project).

## 4. Golden-case sign-off: VAL-1, VAL-2, VAL-3

Definition: three hand-checked published rounds kept as tests. The owner signs each hand check (BETA_PLAN section 6, VAL-1/2/3; exit criterion B7). Residuals are listed in KNOWN_ISSUES item 2. The tests are known-failing on purpose. Do not tune a constant to pass them.

Steps for each case:
1. Run the case (test harness; the cases are listed in `verification/ENGINE_GOLDEN_CASES.md`). Print or copy its measured output (how: confirm).
2. Compare each row with the book page named in the case. Check it by hand, not by the test alone.
3. Write the sign-off line: case, date, your name, the residual you accept, and yes or no.

**VAL-1** (NTNU 2A-05 sec. 6.1; 30 m2, Poor, 48 mm, 4.3 m, cartridged)
- Residual: lifters 10 against 8 (the one row out of tolerance, per PRODUCT_BACKLOG). Total 64 holes against 62. Charge about 214 kg against 206 kg (KNOWN_ISSUES; BASELINE_REAPPROVAL_2026-12-09 says 213.7 against 205.7, confirm the current figure).
- Question: Do you accept lifters 10 against 8, and the charge residual, as a known difference for beta.1? Yes or no.

**VAL-2** (NTNU 2A-05 sec. 6.2; 59 m2, 64 mm, 5.0 m, ANFO)
- Residual: total charge 439 kg against 530 kg. Specific charge 1.64 against 1.87 kg/m3 (KNOWN_ISSUES). BASELINE_REAPPROVAL_2026-12-09 gives 1.56, so confirm which figure is current. Closure check fails.
- Question: Do you accept the charge residual as a known difference, with warning W106 shown to users? Yes or no.

**VAL-3** (Zare and Bruland 2006 sec. 4.6, VAL-3a; 19.5 m2, Medium, 45 mm, 3.2 m)
- Residual: specific charge 1.34 against 1.7 kg/m3 (fails). Hole count and drilling length pass (BASELINE_REAPPROVAL_2026-12-09). VAL-3b (Holmberg four-section cut, 6 of 9 rows out) is a separate case in PRODUCT_BACKLOG row 105; confirm its current state.
- Question: Do you accept VAL-3a specific charge 1.34 against 1.7 as a known difference, and VAL-3b as an open residual? Yes or no.

## 5. UI-30 session A: owner usability hour

Definition (BETA_PLAN section 3, A): the owner uses the preview build for one hour and names each problem. The agent only records. Output: a numbered list UI-30.1, UI-30.2 and so on, each with steps to repeat and a priority. Size: 1 hour of owner time. Fixes follow later as UI-30.x, most severe first.

The preview is named `NepalBlastDesigner_PREVIEW_2026-12-04e`, one folder above the repo (SESSION_HANDOFF). Confirm it still exists, or use a newer build.

1. Set aside one uninterrupted hour. Open the preview build.
2. Design one round from start to finish: section, rock, pattern, charging, timing, output (QUICK_START sections 3 to 9).
3. Each time something is wrong or unclear, write one line: what you did, what you saw, what you expected.
4. For each line, add numbered steps to repeat it, short enough that someone else can follow them.
5. Give each item a priority. The repo sets no scale (confirm). Suggested: 1 = wrong number or lost work, 2 = blocks a step, 3 = cosmetic.
6. Note any visible control that does nothing, or any screen that is only a stub (exit criterion B2).
7. Check text and buttons at 150 percent scaling (B2).
8. Number the items UI-30.1, UI-30.2 and so on, most severe first. Save the list where the team keeps notes (confirm place) and pass it to the agent.
9. Tick off: one hour used, every item numbered, every item has steps and a priority.
