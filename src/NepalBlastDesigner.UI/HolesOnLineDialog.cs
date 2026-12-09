using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

public sealed class HolesOnLineDialog : Form
{
    private readonly NumericUpDown _count = new() { Minimum = 2, Maximum = 50, Value = 5, DecimalPlaces = 0 };
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _length = new();
    private readonly TextBox _diameter = new();
    private readonly TextBox _delayNumber = new();

    public int HoleCount { get; private set; }
    public HoleGroupType Group { get; private set; }
    public double LengthM { get; private set; }
    public double DiameterMm { get; private set; }
    public int DelayNumber { get; private set; }

    public HolesOnLineDialog(BlastHole? template)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Holes on Line";
        Width = 460;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Build(template);
    }

    private void Build(BlastHole? t)
    {
        TableLayoutPanel table = EngineeringDialogStyle.CreateInputTable();
        Controls.Add(table);

        // Group types valid for manual line holes
        _group.DataSource = new[] { HoleGroupType.Stoping, HoleGroupType.Contour, HoleGroupType.Auxiliary, HoleGroupType.Lifter };
        _group.SelectedItem = t?.Group is HoleGroupType.Stoping or HoleGroupType.Contour or HoleGroupType.Auxiliary or HoleGroupType.Lifter
            ? t.Group : HoleGroupType.Stoping;

        _length.Text = F(t?.Length > 0 ? t.Length : 3.5);
        _diameter.Text = F(t?.Diameter > 0 ? t.Diameter : 45);
        _delayNumber.Text = (t?.DelayNumber ?? 5).ToString(CultureInfo.InvariantCulture);

        // This dialog is a compact ~460px popup, much narrower than the ~760px dialogs
        // AddInputRow's default 250px label-column assumption is calibrated for - pass a
        // narrower estimate matching this dialog's actual label column so short captions like
        // "Diameter (mm)" aren't wrapped/clipped unnecessarily (--screenshot-input-dialogs,
        // 15_holes_on_line, 2026-09-23).
        const int labelColumnWidth = 142;
        EngineeringDialogStyle.AddInputRow(table, "Number of holes", _count, assumedLabelColumnWidth: labelColumnWidth);
        EngineeringDialogStyle.AddInputRow(table, "Group", _group, assumedLabelColumnWidth: labelColumnWidth);
        EngineeringDialogStyle.AddInputRow(table, "Length (m)", _length, assumedLabelColumnWidth: labelColumnWidth);
        EngineeringDialogStyle.AddInputRow(table, "Diameter (mm)", _diameter, assumedLabelColumnWidth: labelColumnWidth);
        EngineeringDialogStyle.AddInputRow(table, "Delay number", _delayNumber, assumedLabelColumnWidth: labelColumnWidth);

        Label hint = new()
        {
            // Fixed Height=36 clipped this at the dialog's 360px width (found via
            // --screenshot-ui-audit: "...end point on the" cut off mid-sentence with no
            // ellipsis). Taller than a single 8pt line so the label's default wrapping has
            // room for the second line instead of clipping it.
            Text = "After OK: click start point then end point on the drawing canvas.",
            Dock = DockStyle.Bottom,
            Height = 50,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 8, 0),
            ForeColor = SystemColors.GrayText,
            Font = new Font("Segoe UI", 8)
        };
        Controls.Add(hint);

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        Button ok = new() { Text = "OK, Pick Points", Width = 110, DialogResult = DialogResult.OK };
        Button cancel = new() { Text = "Cancel", Width = 80, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            if (!Validate()) return;
            DialogResult = DialogResult.OK;
            Close();
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        buttons.Controls.AddRange([cancel, ok]);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;

        EngineeringDialogStyle.Apply(this, "Holes on line",
            "Add several evenly spaced holes along a line you pick on the drawing canvas.", ok);

        // The dialog previously used a fixed Height=300, which clipped the fifth row (Diameter)
        // and the hint below it once the header banner and styled row heights were added -
        // found via --screenshot-input-dialogs (15_holes_on_line, 2026-09-23). Derive the
        // window height from the actual content instead: table row heights + hint + button
        // row + the header/body chrome EngineeringDialogStyle just built. ClientSize (not
        // Height) is used so the title bar/border chrome is added by Windows, not double-counted.
        int headerHeight = Controls.OfType<Panel>().First(p => p.Dock == DockStyle.Top).Height;
        int bodyVerticalPadding = 10 + 12;
        ClientSize = new Size(ClientSize.Width, headerHeight + bodyVerticalPadding + table.PreferredSize.Height + hint.Height + buttons.Height);
    }

    private new bool Validate()
    {
        if (!double.TryParse(_length.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double len) || len <= 0)
        {
            MessageBox.Show(this, "Enter a positive hole length (metres).", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (!double.TryParse(_diameter.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double dia) || dia <= 0)
        {
            MessageBox.Show(this, "Enter a positive hole diameter (mm).", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (!int.TryParse(_delayNumber.Text, out int delay) || delay < 0)
        {
            MessageBox.Show(this, "Enter a non-negative delay number.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        HoleCount = (int)_count.Value;
        Group = (HoleGroupType)(_group.SelectedItem ?? HoleGroupType.Stoping);
        LengthM = len;
        DiameterMm = dia;
        DelayNumber = delay;
        return true;
    }

    private static string F(double v) => v.ToString("F1", CultureInfo.InvariantCulture);
}
