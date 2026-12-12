# TUNDRA known issues

This is the list of problems the developers know about in this beta. Read it before you rely on a result.
Nothing here is hidden by the program. Where the program checks it, a warning appears in the **Warnings** tab.

If you find a problem that is not listed, use **Report a problem** (Output tab, Support group) and send the zip file to the developer.

## Charge and hole count

1. **The specific charge can be below the NTNU band on some faces (warning W106).**
   After the NTNU cut and the floor-band rows were changed, a parallel-cut round now drills fewer holes, as the NTNU method does.
   The charge per hole is then lower than the NTNU worked examples. On some faces the specific charge (kg per m3) lands 6 to 20 percent under the lower edge of the NTNU band.
   TUNDRA shows warning **W106**. Do not tune the round to hide it. Check the charge hole by hole, and decide with your own experience.
   Detail: `docs/verification/BASELINE_REAPPROVAL_2026-12-09.md`. The fix is planned (charge per hole against NTNU 2A-05 Table 6.1 and Zare and Bruland).

2. **Hand-checked golden cases do not match the books in every number.**
   The three published example rounds are kept as tests (VAL-1, VAL-2, VAL-3). Results of the last run:
   - **VAL-1** (NTNU 2A-05 section 6.1): the cut has 9 holes, as the book. Total 64 holes against 62, and 214 kg against 206 kg. The number of lifters is 10 against 8.
   - **VAL-2** (NTNU 2A-05 section 6.2, ANFO): the cut has 8 holes and the total hole count passes. The total charge is 439 kg against 530 kg, and the specific charge is 1.56 against 1.87 kg/m3. The book's zone areas add up to more than the face, so its counts are denser than the method alone gives.
   - **VAL-3a** (Zare and Bruland): the hole count and the drilling length pass. The specific charge is 1.34 against 1.7 kg/m3.
   These four expected-failure tests are on purpose. They are residuals that are reported honestly. They are not hidden by changed constants.

3. **Floor band rows are an engineering approximation.**
   TUNDRA adds easer rows above the lifters to fill the floor band, on the NTNU path only. The Method Trace labels this as an approximation. Check the floor area on your drawing.

## Library and detonators

4. **A detonator series you import is only as good as your file.** TUNDRA checks the shape of the file, not the times. Copy them from the box label or datasheet.
5. **The generic MS and LP series match no supplier.** Use them for a first look only.
6. **A saved project keeps its own copy of the explosive and detonator series it uses.** If the library changes later, the project opens with the old values and shows a note in the status bar. Nothing is changed unless you change it.
7. **Library explosives marked as template or unverified** cannot be approved. Check the datasheet, or enter your own product.

## Program and files

8. **Windows only.** The program targets Windows 10 and 11 on a 64-bit PC. The install test on a clean PC at 100, 125 and 150 percent scaling is not finished yet. If text is clipped or a button is hidden, report it.
9. **Quick start and known issues open in your default program for `.md` files.** If Windows has none, they open in Notepad. They are plain text.
10. **Project files are saved as a pair** (`.nbdproj` and `.nbddb`). Copy both when you move a project.
11. **One window per project.** A lock file stops a second window from opening the same project.
12. **Not every real round has been checked by a person yet.** One real round, checked hole by hole, is still to be done before the beta ends.

## Not in this beta

- Only two blast design methods are in use: the NTNU parallel cut, and the Swedish (Holmberg, Olofsson, Langefors) wedge or V-cut.
- The program is English only and metric only.
- It does not send reports or data anywhere. A problem report is a zip file that you send yourself. The only download is the one you start with Install OpenCourant (Blast simulation > Details > Tools).
