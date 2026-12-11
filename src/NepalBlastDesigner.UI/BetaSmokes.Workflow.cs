using System.Drawing.Printing;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal static partial class BetaSmokes
{
    // ---- UI-37, UI-38 ------------------------------------------------------------------------------------------

    private static readonly Regex StubWords = new("coming soon|planned|later slice|not implemented|to be added", RegexOptions.IgnoreCase);

    private static void WorkflowButtons()
    {
        Require(typeof(MainForm).GetMethod("FeatureNotice", Private) is null, "the 'planned feature' notice still exists.");
        Require(typeof(MainForm).GetMethod("ExportBackupCopyAsync", Private) is null, "Save As still has a second meaning (backup copy).");

        string dir = TempDir("workflow");
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        RibbonShellControl ribbon = (RibbonShellControl)Get(form, "_ribbon")!;

        // No caption or tool tip promises a feature, and every hidden feature has its button.
        Dictionary<string, string[]> expected = new()
        {
            ["Output"] = [RibbonCommands.ExportPdf, RibbonCommands.ExportDxf, RibbonCommands.CsvSet, RibbonCommands.FieldResults, RibbonCommands.Approval],
        };
        HashSet<string> known = [.. typeof(RibbonCommands).GetFields().Select(f => (string)f.GetRawConstantValue()!)];
        foreach (string tab in ribbon.TabNames)
        {
            ribbon.SelectedTab = tab;
            Application.DoEvents();
            string? stub = AllText(form).FirstOrDefault(t => StubWords.IsMatch(t));
            Require(stub is null, $"tab {tab} shows a stub text: '{stub}'.");
            string[] commands = [.. ribbon.VisibleCommandButtons.Select(b => (string)b.Tag!)];
            string? unknown = commands.FirstOrDefault(c => !known.Contains(c));
            Require(unknown is null, $"tab {tab} has a button for the removed command '{unknown}'.");
            if (expected.TryGetValue(tab, out string[]? wanted))
                Require(wanted.All(commands.Contains), $"tab {tab} lacks {string.Join(", ", wanted.Except(commands))}.");
        }

        // UI-43: the hidden features that had ribbon buttons are in the File menu; the Home tab is gone.
        Require(!ribbon.TabNames.Contains("Home"), "the Home tab is still there.");
        using (ContextMenuStrip file = form.BuildFileMenu())
        {
            string[] captions = [.. file.Items.OfType<ToolStripMenuItem>().SelectMany(Flatten).Select(i => i.Text ?? "")];
            string[] wanted = ["New from template...", "Recent", "Save as template...", "Recover work...", "Demo round", "Import", "Export",
                "Explosive library CSV...", "Rock database CSV...", "About...", "Project settings...", "Options..."];
            Require(wanted.All(captions.Contains), $"the File menu lacks {string.Join(", ", wanted.Except(captions))}.");
        }

        // Shortcuts: one per command, Save As is Save As.
        Keys[] shortcuts = [.. form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(m => m.DropDownItems.Cast<ToolStripMenuItem>()).Select(i => i.ShortcutKeys)];
        Keys[] needed = [Keys.Control | Keys.S, Keys.Control | Keys.Shift | Keys.S, Keys.Control | Keys.P, Keys.Control | Keys.E, Keys.F5];
        Require(needed.All(shortcuts.Contains) && shortcuts.Distinct().Count() == shortcuts.Length, "a shortcut is missing or used twice.");

        // Zoom: Ctrl+plus, Ctrl+minus and Ctrl+0, as the tool tip of Fit says.
        BlastCanvasControl canvas = (BlastCanvasControl)Get(form, "_canvas")!;
        canvas.ZoomToFit();
        float fit = canvas.ViewScale;
        Require((bool)Call(form, "ZoomByKey", Keys.Oemplus)! && canvas.ViewScale > fit, "Ctrl+plus did not zoom in.");
        float zoomedIn = canvas.ViewScale;
        Require((bool)Call(form, "ZoomByKey", Keys.OemMinus)! && canvas.ViewScale < zoomedIn, "Ctrl+minus did not zoom out.");
        Call(form, "ZoomByKey", Keys.Oemplus);
        Require((bool)Call(form, "ZoomByKey", Keys.D0)! && Math.Abs(canvas.ViewScale - fit) < 0.01f, "Ctrl+0 did not fit the drawing.");
        Require(!(bool)Call(form, "ZoomByKey", Keys.D7)!, "an unrelated key was taken as a zoom key.");

        // Recent: newest first, the open project is not offered, a file that is gone is left out.
        string first = Path.Combine(dir, "first.nbdproj");
        string second = Path.Combine(dir, "second.nbdproj");
        Pump(form, "SaveToAsync", first);
        Pump(form, "SaveToAsync", second);
        Require(UserPreferences.RecentProjects.SequenceEqual([second, first]), $"recent list: {string.Join(", ", UserPreferences.RecentProjects)}.");
        using (ContextMenuStrip menu = form.BuildRecentMenu())
        {
            Require(menu.Items.Count == 2 && !menu.Items[0].Enabled && menu.Items[1].Enabled && menu.Items[1].Text == "first.nbdproj", "the Recent menu does not list the two projects.");
        }
        Pump(form, "OpenRecentAsync", first);
        Require((string?)Get(form, "_projectPath") == first && UserPreferences.RecentProjects[0] == first, "a recent project did not open.");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(second);
        Require(UserPreferences.RecentProjects.SequenceEqual([first]), "a deleted project is still offered as recent.");

        // A dirty round is asked about before a recent project replaces it.
        Set(form, "_isDirty", true);
        form.PromptLog.Clear();
        form.PromptAnswer = _ => DialogResult.Cancel;
        Pump(form, "OpenRecentAsync", first);
        Require(form.PromptLog.SequenceEqual(["unsaved-changes"]), "Recent did not ask about unsaved changes.");

        CloseForm(form);
        Cleanup(dir);
    }

    private static IEnumerable<ToolStripMenuItem> Flatten(ToolStripMenuItem item) =>
        new[] { item }.Concat(item.DropDownItems.OfType<ToolStripMenuItem>().SelectMany(Flatten));

    // ---- UI-39 -------------------------------------------------------------------------------------------------

    private static void FieldResults()
    {
        string dir = TempDir("fieldresults");
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        TabControl tabs = (TabControl)Get(form, "_bottomTabs")!;
        ListBox list = (ListBox)Get(form, "_fieldResultList")!;
        List<FieldResult> results = (List<FieldResult>)Get(form, "_fieldResults")!;
        Button edit = (Button)Get(form, "_editFieldResultButton")!;
        Button delete = (Button)Get(form, "_deleteFieldResultButton")!;

        Require(tabs.TabPages.Cast<TabPage>().Any(p => p.Text == MainForm.FieldResultsTabName), "there is no Field Results tab.");
        Call(form, "OnRibbonCommand", null, RibbonCommands.FieldResults);
        Application.DoEvents();
        Require(tabs.SelectedTab?.Text == MainForm.FieldResultsTabName && list.Visible, "the ribbon button does not show the field results.");
        Require(!edit.Enabled && !delete.Enabled, "Edit and Delete are offered without a record.");

        // Add.
        Set(form, "_isDirty", false);
        form.AddFieldResultRecord(new FieldResult { Chainage = "0+100", PlannedAdvance = 3.0, ActualAdvance = 2.7, PullEfficiency = 0.9, VerifiedBy = "Smoke" });
        Require(results.Count == 1 && results[0].FieldResultId > 0 && results[0].BlastRoundId > 0, "the record was not added with ids.");
        Require(list.Items.Count == 1 && list.Items[0]!.ToString()!.Contains("0+100") && list.Items[0]!.ToString()!.Contains("2.70"), "the list does not show the added record.");
        Require((bool)Get(form, "_isDirty")!, "an added field result is an unsaved change.");

        // Edit.
        list.SelectedIndex = 0;
        Require(edit.Enabled && delete.Enabled, "Edit and Delete are not offered for the selected record.");
        FieldResult original = results[0];
        form.ReplaceFieldResult(original, new FieldResult { FieldResultId = original.FieldResultId, Chainage = "0+100", PlannedAdvance = 3.0, ActualAdvance = 2.4, PullEfficiency = 0.8, VerifiedBy = "Smoke" });
        Require(results.Count == 1 && results[0].ActualAdvance == 2.4 && results[0].BlastRoundId == original.BlastRoundId, "the edit was not stored, or lost its round id.");
        Require(list.Items[0]!.ToString()!.Contains("2.40"), "the list does not show the edited record.");

        // It is part of the project file.
        string path = Path.Combine(dir, "field.nbdproj");
        Pump(form, "SaveToAsync", path);
        Pump(form, "LoadProjectFileAsync", path);
        Require(results.Count == 1 && list.Items.Count == 1 && list.Items[0]!.ToString()!.Contains("2.40"), "the field result did not survive save and open.");

        // Delete asks first.
        list.SelectedIndex = 0;
        form.PromptLog.Clear();
        form.PromptAnswer = _ => DialogResult.No;
        Call(form, "DeleteSelectedFieldResult");
        Require(form.PromptLog.SequenceEqual(["delete-field-result"]) && results.Count == 1, "Delete did not ask, or deleted after No.");
        form.PromptAnswer = _ => DialogResult.Yes;
        Call(form, "DeleteSelectedFieldResult");
        Require(results.Count == 0 && list.Items[0]!.ToString() == "No field results yet." && !delete.Enabled, "the record was not deleted.");
        Require((bool)Get(form, "_isDirty")!, "a deleted field result is an unsaved change.");

        CloseForm(form);
        Cleanup(dir);
    }

    // ---- EXP-13 -------------------------------------------------------------------------------------------------

    private static void ExportButtons()
    {
        string dir = TempDir("exports");
        using MainForm form = Open();

        // Without a design nothing is written and the user is told.
        Call(form, "ExportDxf");
        Call(form, "ExportCsvSet");
        Call(form, "PrintRoundSheet");
        Require(Status(form).Contains("Compute a design first", StringComparison.Ordinal), "an export without a design did not say why.");

        form.LoadDemoDefaultsAndCompute();
        string dxfDir = Directory.CreateDirectory(Path.Combine(dir, "dxf")).FullName;
        form.ExportDxfTo(Path.Combine(dxfDir, "round.dxf"));
        Require(Directory.GetFiles(dxfDir).Select(Path.GetFileName).SequenceEqual(["round.dxf"]), "DXF wrote something other than one DXF file.");
        Require(File.ReadAllText(Path.Combine(dxfDir, "round.dxf")).Contains("EOF", StringComparison.Ordinal), "the DXF file is not complete.");

        string csvDir = Directory.CreateDirectory(Path.Combine(dir, "csv")).FullName;
        IReadOnlyList<string> csv = form.ExportCsvSetTo(Path.Combine(csvDir, "round.csv"));
        string[] written = Directory.GetFiles(csvDir);
        Require(written.Length == csv.Count && csv.Count >= 9 && written.All(f => f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)), $"CSV Set wrote {string.Join(", ", written.Select(Path.GetFileName))}.");
        Require(File.Exists(Path.Combine(csvDir, "round.csv")) && File.Exists(Path.Combine(csvDir, "round_delay_review.csv")), "CSV Set lacks the hole table or the delay review.");
        Require(File.ReadAllText(Path.Combine(csvDir, "round.csv")).Contains("\"# ", StringComparison.Ordinal), "a CSV of the set carries no stamp.");

        // Print: one page with the sheet on it. Needs any installed printer; nothing is sent to it.
        OutputPageControl output = (OutputPageControl)Get(form, "_outputPage")!;
        using (Bitmap sheet = output.RenderRoundSheet(new Size(1200, 849)))
            Require(sheet.Width == 1200 && HasInk(sheet), "the Round Sheet did not render for printing.");
        if (PrinterSettings.InstalledPrinters.Count > 0)
        {
            using PrintDocument document = form.BuildRoundSheetPrintDocument();
            PreviewPrintController preview = new();
            document.PrintController = preview;
            document.Print();
            PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
            Require(pages.Length == 1 && document.DefaultPageSettings.Landscape, "Print must give one landscape page.");
            using Bitmap page = new(pages[0].Image);
            Require(HasInk(page), "the printed page is empty.");
        }
        else
        {
            Console.WriteLine("No printer is installed: the print page was not exercised.");
        }

        CloseForm(form);
        Cleanup(dir);
    }

    /// <summary>True when the picture is not one flat colour (sampled on a grid).</summary>
    private static bool HasInk(Bitmap bitmap)
    {
        Color first = bitmap.GetPixel(0, 0);
        for (int y = 0; y < bitmap.Height; y += Math.Max(1, bitmap.Height / 120))
            for (int x = 0; x < bitmap.Width; x += Math.Max(1, bitmap.Width / 160))
                if (bitmap.GetPixel(x, y).ToArgb() != first.ToArgb()) return true;
        return false;
    }
}
