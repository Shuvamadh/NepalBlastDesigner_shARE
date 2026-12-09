using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class HoleEditorForm : Form
{
    private readonly BlastHole _hole;
    private readonly DesignInput? _input;
    private HoleEditValues? _parsed;
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    /// <param name="input">Design input used to check that the collar stays inside the section; null skips that check.</param>
    public HoleEditorForm(BlastHole hole, DesignInput? input = null)
    {
        _hole = hole;
        _input = input;
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"Edit Hole - {hole.HoleId}";
        Width = 430;
        Height = 500;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Build();
    }

    private void Build()
    {
        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(12),
            AutoScroll = true
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(table);

        Add(table, "Hole ID", Box("HoleId", _hole.HoleId, readOnly: true));
        // UI-24: plain Items, not DataSource. A bound combo reset itself to the first group (Cut) when its handle was
        // created, so the editor showed the wrong group and Apply silently regrouped the hole.
        foreach (HoleGroupType g in Enum.GetValues<HoleGroupType>()) _group.Items.Add(g);
        Add(table, "Group", _group);
        Add(table, "X m", Box("X", _hole.X));
        Add(table, "Y m", Box("Y", _hole.Y));
        Add(table, "Length m", Box("Length", _hole.Length));
        Add(table, "Diameter mm", Box("Diameter", _hole.Diameter));
        Add(table, "Angle deg", Box("Angle", _hole.Angle));
        Add(table, "Charge kg", Box("ChargeKg", _hole.ChargeKg));
        Add(table, "Delay", Box("DelayNumber", _hole.DelayNumber));
        Add(table, "Delay time ms", Box("DelayTimeMs", _hole.DelayTimeMs, readOnly: true));
        Add(table, "Stem length m", Box("StemLength", _hole.StemLength));
        Add(table, "Remarks", Box("Remarks", _hole.Remarks, multiline: true));
        _group.SelectedItem = _hole.Group;
        _group.SelectedIndexChanged += (_, _) =>
        {
            // An Empty hole carries no charge.
            if (_group.SelectedItem is HoleGroupType.Empty && _boxes.TryGetValue("ChargeKg", out TextBox? chargeBox)) chargeBox.Text = "0";
        };

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button ok = new() { Text = "Apply", Width = 90 };
        Button cancel = new() { Text = "Cancel", Width = 90, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            List<string> errors = [];
            // UI-24: strict parse. An unparseable or non-finite entry blocks Apply instead of keeping the old value.
            double Parse(string key, string label)
            {
                if (HoleEditing.TryParseNumber(Str(key), out double value)) return value;
                errors.Add($"{label} is not a valid finite number.");
                return double.NaN;
            }
            HoleEditValues values = new(
                _group.SelectedItem is HoleGroupType g ? g : _hole.Group,
                Parse("X", "X"), Parse("Y", "Y"), Parse("Length", "Length"), Parse("Diameter", "Diameter"),
                Parse("Angle", "Angle"), Parse("ChargeKg", "Charge"), Parse("StemLength", "Stem length"), Parse("DelayNumber", "Delay"));
            if (errors.Count == 0)
            {
                bool moved = Math.Abs(values.X - _hole.X) > 1e-9 || Math.Abs(values.Y - _hole.Y) > 1e-9;
                errors.AddRange(HoleEditing.Validate(_input, values, moved));
            }
            if (!EngineeringDialogStyle.ShowValidation(this, "Hole Details", errors)) return;

            _parsed = values;
            ApplyChanges();
            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Hole details",
            $"Edit hole {_hole.HoleId}'s geometry, charge and delay. Applies to this hole only.", ok);
    }

    private TextBox Box(string key, object value, bool multiline = false, bool readOnly = false)
    {
        TextBox box = new()
        {
            Dock = DockStyle.Top,
            Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
            Multiline = multiline,
            Height = multiline ? 56 : 23,
            ReadOnly = readOnly
        };
        _boxes[key] = box;
        return box;
    }

    private static void Add(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        table.Controls.Add(control, 1, row);
    }

    private void ApplyChanges()
    {
        HoleEditValues v = _parsed ?? throw new InvalidOperationException("Hole values were not validated.");
        _hole.Group = v.Group;
        _hole.X = v.X;
        _hole.Y = v.Y;
        _hole.Length = v.Length;
        _hole.Diameter = v.Diameter;
        _hole.Angle = v.Angle;
        _hole.ChargeKg = v.Group == HoleGroupType.Empty ? 0 : v.ChargeKg;
        _hole.DelayNumber = (int)Math.Round(v.DelayNumber);
        _hole.StemLength = v.StemLength;
        _hole.Remarks = Str("Remarks");
    }

    private string Str(string key) => _boxes.TryGetValue(key, out TextBox? box) ? box.Text.Trim() : "";
}
