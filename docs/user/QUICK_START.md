# RoundCAD quick start

This guide takes you through one complete round, from an empty project to an approved set of drawings.
It needs about 30 minutes the first time. You need no other document.

RoundCAD works offline. It never sends anything over a network.
It supports your judgment. It does not replace it. A qualified blasting engineer must check every result before it is used on site.

## 1. Before you start

- Have these facts ready: tunnel shape and size, planned advance per round (metres), rock type and rock quality (Q or RMR), drill rig, hole diameter, the explosive you will load, and the detonator series in your magazine.
- Start the program. The first time, you read the disclaimer and licence and tick the box. Click **Start**.
- To see how a finished round looks first, open the **File** menu and choose **Demo round**. It fills every input with demo values. Press **F5** to calculate. Then choose **File > New** to start your own.
- Save early. Use **File > Save as...** and choose a folder you can find again. RoundCAD saves two files together (a project file and a database file). Keep them together.

## 2. The screen

- The **ribbon** along the top has one tab for each design step, in working order: **Section**, **Rock**, **Pattern**, **Charging**, **Timing**, **Output**.
- The **drawing** (the face with its holes) is in the middle.
- Tables are below the drawing. The tabs there include **Blast Parameters**, **Charging**, **Delays**, **Warnings** and **Method Trace**.
- The **File** menu holds New, Open, Save, Recent, Recover work, Import, Export, Project settings, Options and About.

Work from the left tab to the right tab. You may go back at any time and change an input.

## 3. Step 1: Section tab - define the tunnel

1. Click **Define section**. The **Define Tunnel Section** dialog opens.
2. Pick the **Tunnel Shape** (for example horseshoe).
3. Enter the dimensions in the table. Enter the **planned round advance** here too.
4. Look at the **Validation** box. It must say **OK**. If it says "Invalid Parameter Combination", change the dimensions until it says OK.
5. Click **OK**. The profile appears in the drawing.

If the tunnel slopes, click **Inclination** and enter the slope. If you excavate in heading and bench, click **Heading and bench**.

## 4. Step 2: Rock tab - describe the rock

1. Click **Rock properties**. In the **Rock properties** dialog choose the **Rock type**, **Weathering grade** and **Groundwater**. You may pick a rock from the catalogue to fill the values. Tick **Foliated** or **Squeezing tendency** if they apply.
2. Check the strength values (UCS and others). Change them if you have test results.
3. Click **Rock mass quality**. Enter Q or RMR (or the Q-system inputs). If you log the face, **Q logging** helps you work out Q.

The rock class you enter here drives hole spacing and charge. A wrong rock class gives a wrong round. Check it twice.

## 5. Step 3: Pattern tab - drilling and cut

1. Click **Drilling and cut**. The **Drilling and cut details** dialog opens.
2. Choose the **Drill rig** from the catalogue, or choose the **Drilling equipment** type.
3. Enter the **Blast hole diameter** and the **Empty / relief hole diameter** in mm.
4. Choose the **Cut method**: parallel (burn) cut, or a wedge (V) cut.
5. Set the drilling accuracy and crew skill. Wrong values here change the contour holes.
6. Click **OK**.

You can change the pattern by hand later: **Add hole**, **Holes on line**, **Edit hole** and **Delete hole**. A hand edit puts the design back to Draft.

## 6. Step 4: Charging tab - explosive

1. Click **Explosive**. The **Round explosive** dialog opens.
2. Pick the **Library product**. Click the load button to fill the values.
3. Look at the product status. A product marked as a template, retired or unverified blocks approval. Check the values against your datasheet. If your product is not in the list, enter it. It is saved in your own library and appears in every project.
4. Click **Charging adjustments** if you want a different explosive or charge for a zone (cut, stoping, contour, lifters).

To add many explosives at once, use **File > Import > Explosive library CSV...**. You see a preview first. If any row has an error, nothing is imported. Fix the file and try again.

## 7. Step 5: Timing tab - detonators

1. Click **Delays and vibration**. The **Initiation and vibration** dialog opens.
2. Choose the short-delay (MS) series for the cut and the long-period (LP) series for the rest.
3. If your series is not in the list, add it with **File > Import > Detonator series CSV...** (see section 11). Or enter the numbers as a custom series.
4. If your magazine has only some numbers, enter them as site stock. RoundCAD then uses only those numbers and warns if it runs short.
5. Enter the vibration limit data if the dialog asks for it.
6. Click **OK**. Open **Delay table** to see the firing order.

## 8. Step 6: Calculate

1. Press **F5**, or go to the **Output** tab and click **Compute**.
2. Look at the drawing. Holes, charges and delays appear.
3. Open the **Warnings** tab. Read every warning. Each has a code such as W106. The list of all codes and what to do about them is in `WARNING_CODES.md` (in the program folder, and in the docs folder of the source).
4. An **Error** warning blocks approval. Fix its cause (the **Warnings** tab says where) and press **F5** again.
5. Open the **Method Trace** tab to see where every number comes from. Each value names its published source or says it is an engineering approximation.

Read the **Known issues** list (`KNOWN_ISSUES.md`) before you trust a result. Click **Known issues** in **About**.

## 9. Step 7: Drawing sheet and export

1. In the **Output** tab click **Round sheet** to see the drawing sheet. **Model view** goes back to the working drawing.
2. Under **Export** choose:
   - **PDF** - the printable round sheet.
   - **DXF** - the drawing for CAD.
   - **CSV set** - the hole, charge and delay schedules.
   - **Report set** - the full report.
3. Choose a folder and a name. The files are written there.

Every file carries a stamp: status, build, library version and the disclaimer. An unapproved round is stamped **DRAFT**. A round with errors is stamped **NOT READY**.

## 10. Step 8: Approval

1. In the **Output** tab, under **Review**, click **Approval**. The **Approval of This Round** dialog opens.
2. Read the status. It is **Draft**, **Pending review** or **Approved**.
3. Enter your name and a note. Tick the box that says you are a qualified blasting engineer and have checked the round. Click **Set status**.
4. RoundCAD refuses approval while the round has Error warnings or uses an unverified or retired product.
5. If you recalculate or edit a hole, the status goes back to **Draft**. Export again after you approve.

## 11. Adding a detonator series by CSV

Use this when your supplier series is not in the list. No program change is needed.

1. Make a CSV file with these columns, one row per delay number: `SeriesId,Kind,DisplayName,Number,NominalMs,Source`.
   - `SeriesId`: a short unique id, for example `acme-ms30`. It must not be an id the program already uses (such as `generic-ms25` or `nonel-ms25`).
   - `Kind`: `ShortDelay` or `LongPeriod`.
   - `DisplayName`: the name you will see in the list. It is the same on every row of one series.
   - `Number` and `NominalMs`: the delay number and its nominal time in ms.
   - `Source`: where the times come from, for example the datasheet name. It is the same on every row of one series, and it may not be empty.
2. Choose **File > Import > Detonator series CSV...** and pick the file.
3. Check the preview. If any row has an error, the **Import** button stays grey and nothing is imported.
4. Click **Import**. The series now appears in the MS or LP list in **Delays and vibration**. It is kept in your user library. Each project keeps its own copy of the series it uses.

Copy the times from the box label or datasheet. You are responsible for them.

## 12. If something goes wrong: Report a problem

1. In the **Output** tab, under **Support**, click **Report a problem**.
2. Choose a folder. RoundCAD writes one zip file with your project, the logs, the version and a screenshot.
3. Nothing is sent. Send the zip to the developer yourself.

If the program ends before you save, start it again. A **Recover** dialog offers your last autosave. You can also choose **File > Recover work...**.

## 13. Keys you will use

| Key | What it does |
|---|---|
| F5 | Calculate |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save as |
| Ctrl+O | Open |
| Ctrl+E | Export the round sheet PDF |
| Ctrl+Z, Ctrl+Y | Undo and redo a hole edit |
| Ctrl+0 | Fit the drawing to the window |

## 14. A checklist for one round

- [ ] Section is valid, advance entered.
- [ ] Rock type and rock quality entered and checked.
- [ ] Rig, hole diameter, relief holes and cut method chosen.
- [ ] Explosive chosen and checked against the datasheet.
- [ ] Detonator series and site stock chosen.
- [ ] F5 pressed. Every warning read. No Error left.
- [ ] Known issues read.
- [ ] Round sheet checked by a person, hole by hole.
- [ ] Approval set by the engineer.
- [ ] PDF, DXF, CSV and report exported after approval.
