using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

namespace NepalBlastDesigner.UI;

internal static partial class BetaSmokes
{
    // ---- INF-26, UI-35, UI-36 ----------------------------------------------------------------------------------

    private static readonly Regex ForeignNames = new("NepalBlastDesigner|Nepal Blast Designer|Tunnplan|RS2|Phase2|Unwedge", RegexOptions.IgnoreCase);

    private static void Identity()
    {
        Require(Regex.IsMatch(BuildInfo.Version, @"^\d+\.\d+\.\d+(-beta\.\d+)?$"), $"unexpected version '{BuildInfo.Version}'.");
        Require(Regex.IsMatch(BuildInfo.Commit, "^[0-9a-f]{7}$"), $"the build does not know its commit ('{BuildInfo.Commit}').");
        Require(AboutDialog.VersionText.Contains(BuildInfo.Version) && AboutDialog.VersionText.Contains(BuildInfo.Commit), "About must show version and commit.");

        // First run: asked once per version, and a refusal is not remembered.
        int asked = 0;
        Require(!AboutDialog.EnsureAccepted(() => { asked++; return DialogResult.Cancel; }), "a refused licence must not start the program.");
        Require(AboutDialog.EnsureAccepted(() => { asked++; return DialogResult.OK; }) && AboutDialog.EnsureAccepted(() => { asked++; return DialogResult.Cancel; }) && asked == 2,
            "the licence must be asked until it is accepted, then not again.");
        UserPreferences.AcceptedLicenceVersion = "0.0.1";
        Require(!AboutDialog.EnsureAccepted(() => DialogResult.Cancel), "a new version must ask again.");
        using (AboutDialog first = new(mustAccept: true))
        {
            first.CreateControl();
            Require(AllText(first).Any(t => t.Contains(Branding.DisclaimerText) && t.Contains("EVALUATION LICENCE")), "the first-run page must show the disclaimer and the licence.");
        }

        string dir = TempDir("identity");
        using MainForm form = Open();
        Require(form.Text.StartsWith("Untitled", StringComparison.Ordinal) && form.Text.EndsWith($"{Branding.ProductName} {BuildInfo.Version}", StringComparison.Ordinal), $"title of a new round: '{form.Text}'.");
        form.LoadDemoDefaultsAndCompute();
        Require(form.Text.StartsWith('*'), $"unsaved changes must show in the title: '{form.Text}'.");
        Pump(form, "SaveToAsync", Path.Combine(dir, "headrace.nbdproj"));
        Require(form.Text.StartsWith("headrace", StringComparison.Ordinal), $"title after a save: '{form.Text}'.");

        // Every caption the user can reach from the main window, tab by tab.
        RibbonShellControl ribbon = (RibbonShellControl)Get(form, "_ribbon")!;
        List<string> texts = [form.Text];
        foreach (string tab in ribbon.TabNames)
        {
            ribbon.SelectedTab = tab;
            Application.DoEvents();
            texts.AddRange(AllText(form));
        }
        using (TunnelSectionWizardForm wizard = new((DesignInput)Get(form, "_input")!))
        {
            wizard.CreateControl();
            texts.AddRange(AllText(wizard));
        }
        string? foreign = texts.FirstOrDefault(t => ForeignNames.IsMatch(t));
        Require(foreign is null, $"visible text names another product or the old name: '{foreign}'.");

        string bad = Path.Combine(dir, "bad.nbdproj");
        File.WriteAllText(bad, "{}");
        Exception refusal = ExpectFailure(() => new LocalProjectStore().LoadProjectAsync(bad).GetAwaiter().GetResult(), "a file that is no project was opened.");
        Require(!ForeignNames.IsMatch(refusal.Message) && refusal.Message.Contains(Branding.ProductName), $"refusal text: '{refusal.Message}'.");
        CloseForm(form);
        Cleanup(dir);
    }

    private static IEnumerable<string> AllText(Control root)
    {
        if (root.Text.Length > 0) yield return root.Text;
        if (root is ComboBox combo) foreach (object item in combo.Items) yield return item.ToString() ?? "";
        if (root is ToolStrip strip) foreach (ToolStripItem item in strip.Items) yield return $"{item.Text} {item.ToolTipText}";
        foreach (Control child in root.Controls)
            foreach (string text in AllText(child)) yield return text;
    }

    // ---- EXP-5, EXP-6 ------------------------------------------------------------------------------------------

    private static void Approval(string[] args)
    {
        string dir = args.Length > 1 ? args[1] : TempDir("approval");
        Directory.CreateDirectory(dir);
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        BlastDesign design = (BlastDesign)Get(form, "_design")!;
        Require(DesignApproval.Stamp(design).Length > 0, "a new design must carry a stamp.");
        Picture(form, dir, "draft");

        // A template product cannot be approved, whatever the dialog or a caller tries.
        design.Input.ExplosiveSnapshot.VerificationStatus = VerificationStatus.TemplateUnverified;
        ExpectFailure(() => Call(form, "SetApproval", ApprovalStatus.Approved, "A. Engineer", "", DateTime.Today), "a template product was approved.");
        using (ApprovalDialog dialog = new(design))
        {
            dialog.CreateControl();
            ((ComboBox)Get(dialog, "_status")!).SelectedIndex = 2;
            ((TextBox)Get(dialog, "_by")!).Text = "A. Engineer";
            ((CheckBox)Get(dialog, "_confirm")!).Checked = true;
            Require(!((Button)Get(dialog, "_ok")!).Enabled && ((Label)Get(dialog, "_problem")!).Text.Contains("template"), "the dialog must refuse a template product and say why.");
        }

        design.Input.ExplosiveSnapshot.VerificationStatus = VerificationStatus.DatasheetVerified;
        design.Warnings.RemoveAll(w => w.Severity == WarningSeverity.Error);
        Call(form, "SetApproval", ApprovalStatus.Approved, "A. Engineer", "checked by hand", DateTime.Today);
        Require(DesignApproval.IsApproved(design) && DesignApproval.Stamp(design) == "", "the approval must hold.");
        Require((bool)Get(form, "_isDirty")!, "an approval is an unsaved change.");
        Picture(form, dir, "approved");

        string path = Path.Combine(dir, "approved.nbdproj");
        Pump(form, "SaveToAsync", path);
        Pump(form, "LoadProjectFileAsync", path);
        Require(DesignApproval.IsApproved((BlastDesign)Get(form, "_design")!), "the approval must survive save and open.");

        Call(form, "Compute");
        BlastDesign again = (BlastDesign)Get(form, "_design")!;
        Require(again.ApprovalStatus == ApprovalStatus.Draft && again.ApprovalBy == "", "a new computation must return to Draft.");

        again.Warnings.Add(new("W119", WarningSeverity.Error, "Smoke error.", "Fix it."));
        Call(form, "RefreshAfterStatusChange");
        Picture(form, dir, "not_ready");

        ProjectSettings settings = (ProjectSettings)Get(form, "_projectSettings")!;
        settings.RequireEngineerApprovalForExports = false;
        again.Warnings.RemoveAll(w => w.Severity == WarningSeverity.Error);
        Call(form, "ApplyApprovalRule");
        Require(DesignApproval.Stamp(again) == "", "the project setting must decide whether a draft is stamped.");

        Set(form, "_isDirty", false);
        CloseForm(form);
        if (args.Length <= 1) Cleanup(dir);
    }

    /// <summary>The Round Sheet, the drawing sheet and a copied drawing, for a look by eye.</summary>
    private static void Picture(MainForm form, string dir, string name)
    {
        BlastDesign design = (BlastDesign)Get(form, "_design")!;
        using OutputSheetControl sheet = new() { Size = new Size(1400, 990) };
        sheet.LoadDesign(design);
        using (Bitmap plain = sheet.RenderBitmap(new Size(2400, 1697))) plain.Save(Path.Combine(dir, $"round_sheet_{name}.png"));
        using (Bitmap drawing = DrawingSheetGdiRenderer.RenderBitmap(Export.DrawingSheetLayout.Build(design), 2400)) drawing.Save(Path.Combine(dir, $"drawing_sheet_{name}.png"));
        BlastCanvasControl canvas = (BlastCanvasControl)Get(form, "_canvas")!;
        using Bitmap raw = new(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(raw, new Rectangle(Point.Empty, raw.Size));
        using Bitmap stamped = OutputStampPainter.WithStamp(raw, design);
        stamped.Save(Path.Combine(dir, $"clipboard_{name}.png"));
    }
}
