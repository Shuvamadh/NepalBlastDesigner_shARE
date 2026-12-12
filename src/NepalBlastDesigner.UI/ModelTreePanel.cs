using System.Drawing;
using System.Windows.Forms;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>UI-60: shared chrome colours of the technical main window (mockup Main.dc.html).</summary>
internal static class TechnicalChrome
{
    /// <summary>Small grey caps bar above a docked panel.</summary>
    public static readonly Color PanelHeaderBar = UiPalette.SectionHeader;
    public static readonly Color StatusBar = UiPalette.Accent;

    public static Label CapsHeader(string caps, string detail = "")
    {
        Font bold = new("Segoe UI", 8.25f, FontStyle.Bold);
        return new Label
        {
            Dock = DockStyle.Top,
            Height = bold.Height + 10,
            Text = detail.Length == 0 ? caps : $"{caps}   {detail}",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 4, 0),
            Font = bold,
            ForeColor = UiPalette.MutedText,
            BackColor = PanelHeaderBar,
            AutoEllipsis = true,
            UseMnemonic = false
        };
    }
}

/// <summary>
/// UI-60: left-dock model tree of the current round: design inputs (double-click opens the matching dialog),
/// the hole zones that exist in the computed design (colour swatch, name, count) and the delay/sheet nodes.
/// Everything is read from DesignInput and BlastDesign; nothing is stored here.
/// </summary>
internal sealed class ModelTreePanel : UserControl
{
    private readonly Label _header = TechnicalChrome.CapsHeader("MODEL TREE");
    /// <summary>TreeView without the horizontal scrollbar: DrawNode already ends long values in an ellipsis.</summary>
    private sealed class NoHScrollTreeView : TreeView
    {
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.Style |= 0x8000; return cp; } // TVS_NOHSCROLL
        }
    }

    private readonly TreeView _tree = new NoHScrollTreeView
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        ShowLines = false,
        ShowRootLines = false,
        FullRowSelect = true,
        HideSelection = false,
        DrawMode = TreeViewDrawMode.OwnerDrawText,
        Font = new Font("Segoe UI", 9f),
        BackColor = Color.White
    };
    private bool _loading;

    private sealed record NodeInfo(string Key, string Label, string Value, HoleGroupType? Zone = null);

    public ModelTreePanel()
    {
        Dock = DockStyle.Fill;
        MinimumSize = new Size(150, 0);
        BackColor = Color.White;
        _tree.ItemHeight = _tree.Font.Height + 8; // font-derived, so it follows DPI
        _tree.DrawNode += DrawNode;
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is NodeInfo { Zone: null } info) NodeActivated?.Invoke(this, info.Key);
        };
        _tree.AfterSelect += (_, e) =>
        {
            if (_loading) return;
            ZoneSelected?.Invoke(this, e.Node?.Tag is NodeInfo { Zone: { } zone } ? zone : null);
        };
        _tree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _tree.SelectedNode?.Tag is NodeInfo { Zone: null } info)
            {
                NodeActivated?.Invoke(this, info.Key);
                e.Handled = true;
            }
        };
        Controls.Add(_tree);
        Controls.Add(_header);
        _layers.Controls.Add(_layerGrid);
        _layers.Controls.Add(TechnicalChrome.CapsHeader("LAYERS"));
        Controls.Add(_layers);
        _layers.Visible = false;
    }

    private readonly Panel _layers = new() { Dock = DockStyle.Bottom, BackColor = Color.White };
    private readonly TableLayoutPanel _layerGrid = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(6, 2, 4, 4), BackColor = Color.White };

    /// <summary>Mockup: drawing layer switches under the tree. The caller binds each box to the canvas.</summary>
    public void SetLayerControls(IReadOnlyList<CheckBox> boxes)
    {
        _layerGrid.Controls.Clear();
        _layerGrid.ColumnStyles.Clear();
        _layerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _layerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        int rows = (boxes.Count + 1) / 2;
        _layerGrid.RowCount = rows;
        for (int i = 0; i < boxes.Count; i++)
        {
            boxes[i].AutoSize = true;
            boxes[i].Margin = new Padding(2, 2, 2, 2);
            _layerGrid.Controls.Add(boxes[i], i % 2, i / 2);
        }
        int rowHeight = (boxes.Count > 0 ? boxes[0].PreferredSize.Height : Font.Height) + 4;
        _layers.Height = rows * rowHeight + _layerGrid.Padding.Vertical + Font.Height + 14;
        _layers.Visible = boxes.Count > 0;
    }

    /// <summary>Key of the design-input node that was double-clicked: round, section, rock, drilling, explosive, timing, sheets.</summary>
    public event EventHandler<string>? NodeActivated;

    /// <summary>The selected zone node, or null when another node (or nothing) is selected.</summary>
    public event EventHandler<HoleGroupType?>? ZoneSelected;

    public static string ZoneName(HoleGroupType group) => group switch
    {
        HoleGroupType.Empty => "Relief (empty)",
        _ => group.ToString()
    };

    public void LoadModel(DesignInput input, BlastDesign? design)
    {
        string? selectedKey = (_tree.SelectedNode?.Tag as NodeInfo)?.Key;
        _loading = true;
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        int objects = 0;

        string drawing = string.IsNullOrWhiteSpace(input.DrawingNo) ? "" : $" {input.DrawingNo}";
        string chainage = string.IsNullOrWhiteSpace(input.Chainage) ? ""
            : input.Chainage.TrimStart().StartsWith("CH", StringComparison.OrdinalIgnoreCase) ? input.Chainage.Trim() : $"CH {input.Chainage.Trim()}";
        TreeNode round = Add(null, new NodeInfo("round", $"Round{drawing}", chainage), ref objects);

        Add(round, new NodeInfo("section", "Section", $"{input.Width:0.###} × {input.Height:0.###} m"), ref objects);

        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        string rockClassText = rockClass > 0 ? $"Class {Roman(rockClass)}" : "class pending";
        string q = input.QValue > 0 ? $" · Q {input.QValue:0.###}" : "";
        Add(round, new NodeInfo("rock", "Rock mass", $"{Words(input.RockType.ToString())} · {rockClassText}{q}"), ref objects);

        string drilled = "";
        if (design is not null)
        {
            double max = design.Pattern.Holes.Where(h => !h.IsEmpty).Select(h => h.Length).DefaultIfEmpty(0).Max();
            if (max > 0) drilled = $" · {max:0.##} m";
        }
        Add(round, new NodeInfo("drilling", "Drilling", $"{Words(input.DrillingEquipment.ToString())} · Ø {input.HoleDiameter:0.#} mm{drilled}"), ref objects);

        string product = string.IsNullOrWhiteSpace(input.ExplosiveSnapshot.ProductName) ? "not set" : input.ExplosiveSnapshot.ProductName;
        Add(round, new NodeInfo("explosive", "Explosive", product), ref objects);

        TreeNode holes = Add(round, new NodeInfo("holes", "Holes", design is null ? "not computed" : design.Pattern.Holes.Count.ToString()), ref objects);
        if (design is not null)
        {
            HoleGroupType[] order = [HoleGroupType.Cut, HoleGroupType.Empty, HoleGroupType.Stoping, HoleGroupType.Contour, HoleGroupType.Lifter, HoleGroupType.Auxiliary];
            foreach (HoleGroupType zone in order)
            {
                int count = design.Pattern.Holes.Count(h => h.Group == zone);
                if (count > 0) Add(holes, new NodeInfo("zone:" + zone, ZoneName(zone), count.ToString(), zone), ref objects);
            }
        }

        string delays = "not set";
        if (design is not null)
        {
            int steps = design.Pattern.Holes.Where(h => !h.IsEmpty).Select(h => h.DelayNumber).Distinct().Count();
            delays = $"{Words(input.DetonatorSystem.ToString())} · {steps} delays";
        }
        else delays = Words(input.DetonatorSystem.ToString());
        Add(round, new NodeInfo("timing", "Delays", delays), ref objects);
        Add(round, new NodeInfo("sheets", "Sheets", design is null ? "none" : "Round sheet"), ref objects);

        _tree.ExpandAll();
        TreeNode? restore = selectedKey is null ? null : Find(_tree.Nodes, selectedKey);
        if (restore is not null) _tree.SelectedNode = restore;
        _tree.Nodes[0].EnsureVisible();
        _tree.EndUpdate();
        _loading = false;
        _header.Text = $"MODEL TREE   {objects} objects";
        _tree.Invalidate();
    }

    /// <summary>"NonElectric" -> "Non electric", "BoomJumbo" -> "Boom jumbo".</summary>
    internal static string Words(string name)
    {
        string spaced = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
        return spaced.Length > 1 ? spaced[0] + spaced[1..].ToLowerInvariant() : spaced;
    }

    internal static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => n.ToString() };

    private TreeNode Add(TreeNode? parent, NodeInfo info, ref int count)
    {
        TreeNode node = new(info.Label + "  " + info.Value) { Tag = info };
        (parent?.Nodes ?? _tree.Nodes).Add(node);
        count++;
        return node;
    }

    private static TreeNode? Find(TreeNodeCollection nodes, string key)
    {
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is NodeInfo info && info.Key == key) return node;
            if (Find(node.Nodes, key) is { } found) return found;
        }
        return null;
    }

    private void DrawNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node?.Tag is not NodeInfo info || e.Bounds.Width <= 0) return;
        Graphics g = e.Graphics;
        int swatch = info.Zone is null ? 0 : LogicalToDeviceUnits(10) + LogicalToDeviceUnits(5);
        Rectangle row = new(e.Bounds.Left - LogicalToDeviceUnits(2), e.Bounds.Top, _tree.ClientSize.Width - e.Bounds.Left, e.Bounds.Height);
        bool selected = (e.State & TreeNodeStates.Selected) != 0;
        using (Brush back = new SolidBrush(selected ? UiPalette.GridSelection : _tree.BackColor)) g.FillRectangle(back, row);

        if (info.Zone is { } zone)
        {
            int size = LogicalToDeviceUnits(10);
            Rectangle box = new(e.Bounds.Left, e.Bounds.Top + (e.Bounds.Height - size) / 2, size, size);
            using Brush fill = new SolidBrush(zone == HoleGroupType.Empty ? Color.White : BlastCanvasControl.GroupColor(zone));
            using Pen edge = new(zone == HoleGroupType.Empty ? UiPalette.Text : BlastCanvasControl.GroupColor(zone), 1.4f);
            g.FillRectangle(fill, box);
            g.DrawRectangle(edge, box);
        }

        bool top = e.Node.Level == 0;
        Font labelFont = top ? new Font(_tree.Font, FontStyle.Bold) : _tree.Font;
        Rectangle area = new(e.Bounds.Left + swatch, e.Bounds.Top, Math.Max(10, row.Right - e.Bounds.Left - swatch - 2), e.Bounds.Height);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.Left;
        Size labelSize = TextRenderer.MeasureText(g, info.Label, labelFont, new Size(int.MaxValue, area.Height), flags);
        TextRenderer.DrawText(g, info.Label, labelFont, area, UiPalette.Text, flags);
        if (info.Value.Length > 0 && labelSize.Width + 8 < area.Width)
        {
            // Zone counts are right-aligned like the mockup; input summaries follow the label in muted grey.
            Rectangle valueArea = new(area.Left + labelSize.Width + LogicalToDeviceUnits(8), area.Top, area.Width - labelSize.Width - LogicalToDeviceUnits(8), area.Height);
            TextFormatFlags valueFlags = flags | (info.Zone is null ? TextFormatFlags.Left : TextFormatFlags.Right);
            TextRenderer.DrawText(g, info.Value, _tree.Font, valueArea, UiPalette.MutedText, valueFlags);
        }
        if (top) labelFont.Dispose();
    }
}
