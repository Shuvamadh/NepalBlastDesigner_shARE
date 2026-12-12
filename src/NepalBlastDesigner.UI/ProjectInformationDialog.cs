using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class ProjectInformationDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox _methodInfo = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, Height = 72, BackColor = Color.FromArgb(248, 248, 248) };
    public DesignInput Result { get; private set; }

    public ProjectInformationDialog(DesignInput input)
    {
        Result = Copy(input);
        Text = "Project and Round Information";
        Width = 800;
        Height = 720;
        MinimumSize = new Size(720, 640);
        StartPosition = FormStartPosition.CenterParent;
        Build();
    }

    private void Build()
    {
        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(8)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // The 17-row table plus header banner can exceed the fixed dialog height at higher
        // DPI/text scaling (e.g. 125%), silently clipping the last rows with no scrollbar -
        // found via --screenshot-ui-audit. Host it in an AutoScroll panel so it scrolls
        // instead, matching the pattern EngineeringDialogStyle.CreateInputPage already uses
        // for tabbed dialogs.
        Panel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(table);
        root.Controls.Add(scroller, 0, 0);

        Add(table, "Project name", Box("ProjectName", Result.ProjectName));
        Add(table, "Tunnel / shaft", Box("TunnelName", Result.TunnelName));
        Add(table, "Chainage label", Box("Chainage", Result.Chainage));
        Add(table, "Chainage, m", Box("ChainageMeters", Result.ChainageMeters));
        Add(table, "Drawing number", Box("DrawingNo", Result.DrawingNo));
        Add(table, "Revision", Box("Revision", Result.Revision));
        Add(table, "Prepared by", Box("PreparedBy", Result.PreparedBy));
        Add(table, "Checked by", Box("CheckedBy", Result.CheckedBy));
        Add(table, "Approved by", Box("ApprovedBy", Result.ApprovedBy));
        Add(table, "0 chainage X", Box("OriginX", Result.OriginX));
        Add(table, "0 chainage Y", Box("OriginY", Result.OriginY));
        Add(table, "0 chainage Z", Box("OriginZ", Result.OriginZ));
        Add(table, "Azimuth deg", Box("AzimuthDegrees", Result.AzimuthDegrees));
        Add(table, "Gradient %", Box("GradientPercent", Result.GradientPercent));
        ComboBox method = EnumBox("BlastDesignMethod", Result.BlastDesignMethod);
        ComboBox cut = EnumBox("CutMethod", Result.CutMethod);
        method.SelectedIndexChanged += (_, _) => RefreshMethodInfo();
        cut.SelectedIndexChanged += (_, _) => RefreshMethodInfo();
        Add(table, "Blast design method", method);
        Add(table, "Cut method option", cut);
        Add(table, "Cut compatibility", _methodInfo);
        RefreshMethodInfo();

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        Button ok = new() { Text = "Apply", Width = 96 };
        Button cancel = new() { Text = "Cancel", Width = 82, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => AcceptInput();
        buttons.Controls.Add(ok);   // primary button on the right, as in every dialog
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons, 0, 1);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Project and round information",
            "Enter the drawing identity, chainage and project-coordinate reference. Method and cut selections are checked for compatibility before they are applied.", ok);
    }

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        // UI-33: caption, unit and tooltip from the input guide where the field has an entry.
        string? key = _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;
        InputGuideEntry? guide = DesignInputGuide.Find(key);
        Label caption = new() { Text = guide?.Caption ?? label, AutoSize = true, Anchor = AnchorStyles.Left };
        table.Controls.Add(caption, 0, row);
        table.Controls.Add(control, 1, row);
        if (guide is not null) EngineeringDialogStyle.AttachGuide(caption, control, guide);
    }

    private TextBox Box(string key, object value)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" };
        _fields[key] = box;
        return box;
    }

    private ComboBox EnumBox<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        if (typeof(T) == typeof(CutMethod))
        {
            combo.Items.AddRange(BlastDesignMethodCatalog.ProductionCutMethods.Cast<object>().ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is CutMethod cut)
                {
                    e.Value = BlastDesignMethodCatalog.DisplayCut(cut);
                }
            };
            value = (T)(object)BlastDesignMethodCatalog.NormalizeProductionCut((CutMethod)(object)value);
            combo.SelectedItem = value;
        }
        else if (typeof(T) == typeof(BlastDesignMethod))
        {
            combo.Items.AddRange(BlastDesignMethodCatalog.All.Select(i => (object)i.Method).ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is BlastDesignMethod method) e.Value = BlastDesignMethodCatalog.Get(method).DisplayName;
            };
            value = (T)(object)BlastDesignMethodCatalog.Get((BlastDesignMethod)(object)value).Method;
            combo.SelectedItem = value;
        }
        else
        {
            combo.Items.AddRange(Enum.GetNames<T>());
            combo.SelectedItem = value.ToString();
        }
        _fields[key] = combo;
        return combo;
    }

    private void RefreshMethodInfo()
    {
        BlastDesignMethod method = EnumValue("BlastDesignMethod", Result.BlastDesignMethod);
        CutMethod cut = EnumValue("CutMethod", Result.CutMethod);
        BlastDesignMethodInfo info = BlastDesignMethodCatalog.Get(method);
        bool supported = BlastDesignMethodCatalog.SupportsCut(method, cut);
        _methodInfo.Text = $"{info.DisplayName}\r\nSelected cut: {BlastDesignMethodCatalog.DisplayCut(cut)} ({(supported ? "supported" : "not supported")})\r\nSupported cuts: {info.SupportedCutsText}";
        _methodInfo.BackColor = supported ? Color.FromArgb(232, 245, 233) : Color.FromArgb(255, 243, 224);
    }

    private DesignInput Read()
    {
        DesignInput input = Copy(Result);
        input.ProjectName = Str("ProjectName", input.ProjectName);
        input.TunnelName = Str("TunnelName", input.TunnelName);
        input.Chainage = Str("Chainage", input.Chainage);
        input.ChainageMeters = Num("ChainageMeters", input.ChainageMeters);
        input.DrawingNo = Str("DrawingNo", input.DrawingNo);
        input.Revision = Str("Revision", input.Revision);
        input.PreparedBy = Str("PreparedBy", input.PreparedBy);
        input.CheckedBy = Str("CheckedBy", input.CheckedBy);
        input.ApprovedBy = Str("ApprovedBy", input.ApprovedBy);
        input.OriginX = Num("OriginX", input.OriginX);
        input.OriginY = Num("OriginY", input.OriginY);
        input.OriginZ = Num("OriginZ", input.OriginZ);
        input.AzimuthDegrees = Num("AzimuthDegrees", input.AzimuthDegrees);
        input.GradientPercent = Num("GradientPercent", input.GradientPercent);
        input.BlastDesignMethod = EnumValue("BlastDesignMethod", input.BlastDesignMethod);
        input.CutMethod = EnumValue("CutMethod", input.CutMethod);
        return input;
    }

    private void AcceptInput()
    {
        DesignInput candidate = Read();
        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(candidate.ProjectName)) errors.Add("Project name is required.");
        if (string.IsNullOrWhiteSpace(candidate.TunnelName)) errors.Add("Tunnel or shaft name is required.");
        if (string.IsNullOrWhiteSpace(candidate.Chainage)) errors.Add("Chainage label is required.");
        if (candidate.AzimuthDegrees is < 0 or >= 360) errors.Add("Azimuth must be at least 0 and less than 360 degrees.");
        if (!BlastDesignMethodCatalog.SupportsCut(candidate.BlastDesignMethod, candidate.CutMethod))
            errors.Add("The selected design method does not support the selected cut method.");
        if (!EngineeringDialogStyle.ShowValidation(this, "Project and Round Information", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private string Str(string key, string fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is TextBox box ? box.Text.Trim() : fallback;

    private double Num(string key, double fallback)
    {
        if (!_fields.TryGetValue(key, out Control? control) || control is not TextBox box) return fallback;
        string text = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariant)) return invariant;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double local)) return local;
        return fallback;
    }

    private T EnumValue<T>(string key, T fallback) where T : struct, Enum
    {
        if (!_fields.TryGetValue(key, out Control? control) || control is not ComboBox combo) return fallback;
        if (combo.SelectedItem is T typed) return typed;
        return combo.SelectedItem is string text && Enum.TryParse(text, out T value) ? value : fallback;
    }

    private static DesignInput Copy(DesignInput source)
    {
        DesignInput copy = new()
        {
            ProjectName = source.ProjectName,
            TunnelName = source.TunnelName,
            Chainage = source.Chainage,
            ChainageMeters = source.ChainageMeters,
            DrawingNo = source.DrawingNo,
            Revision = source.Revision,
            PreparedBy = source.PreparedBy,
            CheckedBy = source.CheckedBy,
            ApprovedBy = source.ApprovedBy,
            OriginX = source.OriginX,
            OriginY = source.OriginY,
            OriginZ = source.OriginZ,
            AzimuthDegrees = source.AzimuthDegrees,
            GradientPercent = source.GradientPercent
        };
        copy.GeometryType = source.GeometryType;
        copy.Width = source.Width;
        copy.Height = source.Height;
        copy.ArchRadius = source.ArchRadius;
        copy.SidewallHeight = source.SidewallHeight;
        copy.InvertDish = source.InvertDish;
        copy.SidewallRadius = source.SidewallRadius;
        copy.FlatInvert = source.FlatInvert;
        copy.Advance = source.Advance;
        copy.RockType = source.RockType;
        copy.UCS = source.UCS;
        copy.RMR = source.RMR;
        copy.QValue = source.QValue;
        copy.HoleDiameter = source.HoleDiameter;
        copy.EmptyHoleDiameter = source.EmptyHoleDiameter;
        copy.ExplosiveSnapshot = source.ExplosiveSnapshot;
        copy.StemLength = source.StemLength;
        copy.DelayInterval = source.DelayInterval;
        copy.DetonatorSystem = source.DetonatorSystem;
        copy.BlastDesignMethod = source.BlastDesignMethod;
        copy.CutMethod = source.CutMethod;
        return copy;
    }
}
