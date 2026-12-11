#if SMOKES
using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>UI-58: screens the other screenshot switches miss - start page, About, approval, recovery, getting started,
/// CSV preview, the main window before anything is designed, and every bottom table tab. Run it twice, once with
/// ROUNDCAD_DPI_UNAWARE=1 (100 % layout) and once without (the monitor's own scale), and compare.</summary>
internal static class PolishAuditCaptures
{
    internal const string Switch = "--screenshot-polish-audit";

    public static bool TryRun(string[] args)
    {
        if (args.Length == 0 || !args[0].Equals(Switch, StringComparison.OrdinalIgnoreCase)) return false;
        ApplicationConfiguration.Initialize();
        string dir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "PolishAudit");
        Directory.CreateDirectory(dir);

        DesignInput input = MainForm.CreateDemoReadyInput();
        BlastDesign design = DesignEngine.Calculate(input);
        string[] recent =
        [
            @"C:\Projects\Upper Modi\Headrace tunnel\Adit 2 - round 14 at CH 1+245 (class IV, wet).nbdproj",
            @"D:\RoundCAD\HRT inlet portal round 3.nbdproj",
            @"C:\Users\engineer\Documents\Demo.nbdproj"
        ];
        (string Name, Func<Form> Make)[] dialogs =
        [
            ("start_page", () => new StartPageDialog(recent)),
            ("start_page_no_recent", () => new StartPageDialog([])),
            ("about", () => new AboutDialog(false)),
            ("about_first_run", () => new AboutDialog(true)),
            ("approval", () => new ApprovalDialog(design)),
            ("recovery", () => new RecoveryDialog(
            [
                new RecoverableRound(@"C:\tmp\a.nbdproj", "Headrace Tunnel Adit - round 14", @"C:\Projects\HRT\round14.nbdproj", new DateTime(2026, 12, 9, 17, 42, 0), null),
                new RecoverableRound(@"C:\tmp\b.nbdproj", "Untitled", null, new DateTime(2026, 12, 10, 9, 5, 0), null)
            ])),
            ("getting_started", () => new GettingStartedDialog()),
            ("csv_preview", () => new CsvImportPreviewDialog("Import explosives",
                ["Row 2: Emulsion 32 mm cartridge, 1.15 g/cc", "Row 3: ANFO bulk, 0.85 g/cc"],
                ["Row 4: density 'abc' is not a number"],
                "2 rows read cleanly, 1 error. Nothing is imported until every row reads cleanly."))
        ];
        foreach ((string name, Func<Form> make) in dialogs)
        {
            using Form dialog = make();
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(20, 20);
            Capture(dialog, Path.Combine(dir, $"dialog_{name}.png"));
        }

        foreach (Size viewport in new[] { new Size(1366, 768), new Size(1920, 1080) })
        {
            // The main window before anything is designed (empty state).
            using (MainForm empty = OpenMain(viewport))
            {
                Capture(empty, Path.Combine(dir, $"main_{viewport.Width}x{viewport.Height}_empty.png"));
                Close(empty);
            }

            using MainForm form = OpenMain(viewport, demo: true);
            TabControl bottom = (TabControl)Field(form, "_bottomTabs");
            foreach (TabPage page in bottom.TabPages)
            {
                bottom.SelectedTab = page;
                Pump(10);
                string safe = new string(page.Text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                Capture(form, Path.Combine(dir, $"main_{viewport.Width}x{viewport.Height}_table_{safe}.png"));
            }
            Close(form);
        }
        Console.WriteLine($"{Switch} wrote {Directory.GetFiles(dir, "*.png").Length} images to {dir}");
        return true;
    }

    private static MainForm OpenMain(Size viewport, bool demo = false)
    {
        MainForm form = new()
        {
            WindowState = FormWindowState.Normal,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = viewport
        };
        if (demo) form.Shown += (_, _) => form.LoadDemoDefaultsAndCompute();
        form.Show();
        Pump(20);
        return form;
    }

    private static void Close(MainForm form)
    {
        FieldInfo? dirty = typeof(MainForm).GetField("_isDirty", BindingFlags.Instance | BindingFlags.NonPublic);
        dirty?.SetValue(form, false);
        form.Close();
    }

    private static object Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(instance)
        ?? throw new MissingMemberException(instance.GetType().Name, name);

    private static void Pump(int times)
    {
        for (int i = 0; i < times; i++)
        {
            Application.DoEvents();
            Thread.Sleep(30);
        }
    }

    private static void Capture(Form form, string path)
    {
        form.ShowInTaskbar = false;
        if (!form.Visible) form.Show();
        form.PerformLayout();
        Pump(5);
        using Bitmap bitmap = new(form.Width, form.Height);
        bool rendered;
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            IntPtr hdc = graphics.GetHdc();
            try { rendered = PrintWindow(form.Handle, hdc, 2 /* PW_RENDERFULLCONTENT */); }
            finally { graphics.ReleaseHdc(hdc); }
        }
        if (!rendered) form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
#endif
