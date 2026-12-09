using System.Drawing.Drawing2D;
using System.Numerics;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine.Drill3D;

namespace NepalBlastDesigner.UI;

public enum Drill3DColourMode { Group, Delay, Charge }

/// <summary>
/// UI-26: GDI+ wireframe view of the drillholes against the tunnel shell. Pure drawing: it shows the stored hole fields
/// through <see cref="Drill3DSceneBuilder"/> and never recomputes an engineering value.
/// Mouse: left-drag orbits, right- or middle-drag pans, wheel zooms to the cursor, double-click fits.
/// </summary>
public sealed class Drill3DViewControl : UserControl
{
    private static readonly Color Background = Color.FromArgb(22, 28, 36);
    private static readonly Color BackgroundFar = Color.FromArgb(34, 42, 54);
    private static readonly Color TextColour = Color.FromArgb(205, 214, 224);
    private static readonly Color ShellColour = Color.FromArgb(120, 142, 168);

    private readonly ViewSurface _surface;
    private readonly ComboBox _colourBy = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly CheckBox _previous = new() { Text = "Previous round", AutoSize = true, Checked = true };
    private readonly OrbitCamera _camera = new();
    private BlastDesign? _design;
    private Drill3DScene? _scene;
    private string _preset = "Iso";
    private bool _needsFit = true;
    private Drill3DColourMode _mode = Drill3DColourMode.Group;
    private Point _lastMouse;

    public Drill3DViewControl()
    {
        SuspendLayout();
        FlowLayoutPanel bar = new()
        {
            Dock = DockStyle.Top,
            Height = 34,
            Padding = new Padding(6, 4, 6, 2),
            BackColor = Color.FromArgb(236, 239, 243),
            WrapContents = false
        };
        foreach (string name in new[] { "Face", "Side", "Top", "Iso", "Fit" })
        {
            Button b = new() { Text = name, Width = 56, Height = 26, FlatStyle = FlatStyle.System, Margin = new Padding(0, 0, 4, 0), Name = "btn" + name };
            b.Click += (_, _) => { if (name == "Fit") FitView(); else SetPreset(name); };
            bar.Controls.Add(b);
        }
        Label l = new() { Text = "Colour by:", AutoSize = true, Margin = new Padding(12, 6, 4, 0) };
        bar.Controls.Add(l);
        _colourBy.Items.AddRange(["Group", "Delay", "Charge"]);
        _colourBy.SelectedIndex = 0;
        _colourBy.SelectedIndexChanged += (_, _) => { _mode = (Drill3DColourMode)_colourBy.SelectedIndex; _surface?.Invalidate(); };
        _colourBy.Margin = new Padding(0, 2, 0, 0);
        bar.Controls.Add(_colourBy);
        _previous.Margin = new Padding(14, 5, 0, 0);
        _previous.CheckedChanged += (_, _) => { RebuildScene(); _surface?.Invalidate(); };
        bar.Controls.Add(_previous);

        _surface = new ViewSurface(this) { Dock = DockStyle.Fill };
        Controls.Add(_surface);
        Controls.Add(bar);
        ResumeLayout();
    }

    public Drill3DColourMode ColourBy
    {
        get => _mode;
        set { _mode = value; _colourBy.SelectedIndex = (int)value; _surface.Invalidate(); }
    }

    public bool ShowPreviousRound
    {
        get => _previous.Checked;
        set => _previous.Checked = value;
    }

    public Drill3DScene? Scene => _scene;
    public OrbitCamera Camera => _camera;

    public void LoadDesign(BlastDesign design)
    {
        _design = design;
        RebuildScene();
        _needsFit = true;
        SetPreset(_preset);
    }

    public void SetPreset(string name)
    {
        _preset = name;
        _camera.SetPreset(name);
        _needsFit = true;
        FitView();
    }

    public void FitView()
    {
        if (_scene is null) return;
        Size s = _surface.ClientSize;
        if (s.Width < 50 || s.Height < 50) return;
        FitTo(s);
        _needsFit = false;
        _surface.Invalidate();
    }

    private void FitTo(Size s)
    {
        if (_scene is null) return;
        bool face = _preset.Equals("Face", StringComparison.OrdinalIgnoreCase) && _camera.PitchDegrees == 0 && _camera.YawDegrees == 0;
        IEnumerable<Vector3> pts = _scene.Segments
            .Where(seg => !(face && seg.Kind == Drill3DSegmentKind.PreviousRing))
            .SelectMany(seg => new[] { seg.A, seg.B });
        _camera.Fit(pts, s.Width, s.Height, 0.1f);
    }

    private void RebuildScene()
    {
        _scene = _design is null ? null : Drill3DSceneBuilder.Build(_design, _previous.Checked);
    }

    /// <summary>Draws the view into any surface (used by the control and by the smoke PNG export).</summary>
    public void Render(Graphics g, Size size)
    {
        if (_needsFit && _scene is not null && size.Width >= 50) { FitTo(size); _needsFit = false; }
        Draw(g, size);
    }

    public Bitmap RenderToBitmap(int width, int height)
    {
        Bitmap bmp = new(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        FitTo(new Size(width, height));
        _needsFit = false;
        Draw(g, new Size(width, height));
        return bmp;
    }

    // ---- drawing -------------------------------------------------------------------------------------------

    private static Color Lighten(Color c, float amount) => Color.FromArgb(
        c.R + (int)((255 - c.R) * amount), c.G + (int)((255 - c.G) * amount), c.B + (int)((255 - c.B) * amount));

    private static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static Color GroupColourOnDark(HoleGroupType g) => Lighten(BlastCanvasControl.GroupColor(g), 0.28f);

    private static readonly Color[] DelayRamp =
    [
        Color.FromArgb(70, 200, 255), Color.FromArgb(70, 230, 160), Color.FromArgb(240, 225, 70),
        Color.FromArgb(255, 150, 50), Color.FromArgb(255, 80, 120), Color.FromArgb(220, 120, 255)
    ];

    private static Color DelayColour(int delay, int max)
    {
        if (max <= 0) return DelayRamp[0];
        float t = Math.Clamp((float)delay / max, 0f, 1f) * (DelayRamp.Length - 1);
        int i = Math.Min((int)t, DelayRamp.Length - 2);
        return Mix(DelayRamp[i], DelayRamp[i + 1], t - i);
    }

    private static readonly Color BottomChargeColour = Color.FromArgb(255, 112, 40);
    private static readonly Color ColumnChargeColour = Color.FromArgb(255, 205, 64);
    private static readonly Color StemColour = Color.FromArgb(150, 168, 190);

    private (Color Colour, float Width) Style(Drill3DSegment s, Drill3DScene scene)
    {
        switch (s.Kind)
        {
            case Drill3DSegmentKind.ShellRing: return (ShellColour, 1.1f);
            case Drill3DSegmentKind.ShellLine: return (Mix(ShellColour, Background, 0.35f), 0.9f);
            case Drill3DSegmentKind.PreviousRing: return (Mix(ShellColour, Background, 0.62f), 0.9f);
        }
        Color baseColour = _mode switch
        {
            Drill3DColourMode.Delay => s.Group == HoleGroupType.Empty ? GroupColourOnDark(HoleGroupType.Empty) : DelayColour(s.DelayNumber, scene.MaxDelayNumber),
            Drill3DColourMode.Charge => Color.FromArgb(104, 122, 146),
            _ => GroupColourOnDark(s.Group)
        };
        switch (s.Kind)
        {
            case Drill3DSegmentKind.HoleAxis:
                return (s.Group == HoleGroupType.Empty ? baseColour : Mix(baseColour, Background, 0.25f), s.Group == HoleGroupType.Empty ? 2.2f : 1.2f);
            case Drill3DSegmentKind.Stemming:
                return (_mode == Drill3DColourMode.Charge ? StemColour : Mix(baseColour, StemColour, 0.55f), 2.4f);
            case Drill3DSegmentKind.BottomCharge:
                return (_mode == Drill3DColourMode.Charge ? BottomChargeColour : baseColour, 4.2f);
            default:
                return (_mode == Drill3DColourMode.Charge ? ColumnChargeColour : Lighten(baseColour, 0.12f), 3.6f);
        }
    }

    private void Draw(Graphics g, Size size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (LinearGradientBrush bg = new(new Rectangle(0, 0, size.Width, Math.Max(1, size.Height)), BackgroundFar, Background, 90f))
            g.FillRectangle(bg, 0, 0, size.Width, size.Height);
        if (_scene is null)
        {
            using Font f = new("Segoe UI", 10f);
            g.DrawString("Calculate a design to see the 3D view.", f, new SolidBrush(TextColour), 24, 24);
            return;
        }

        Drill3DScene scene = _scene;
        float w = size.Width, h = size.Height;
        var items = new List<(ProjectedPoint A, ProjectedPoint B, Drill3DSegment S, float Depth)>(scene.Segments.Count);
        float dMin = float.MaxValue, dMax = float.MinValue;
        foreach (Drill3DSegment s in scene.Segments)
        {
            ProjectedPoint a = _camera.Project(s.A, w, h), b = _camera.Project(s.B, w, h);
            if (!a.InFront && !b.InFront) continue;
            float depth = (a.Depth + b.Depth) * 0.5f;
            items.Add((a, b, s, depth));
            dMin = Math.Min(dMin, depth); dMax = Math.Max(dMax, depth);
        }
        items.Sort((x, y) => y.Depth.CompareTo(x.Depth)); // far first
        float range = Math.Max(0.001f, dMax - dMin);

        foreach (var it in items)
        {
            float near = 1f - (it.Depth - dMin) / range; // 1 near, 0 far
            (Color c, float width) = Style(it.S, scene);
            Color shown = Mix(Background, c, 0.45f + 0.55f * near);
            float pw = Math.Max(0.8f, width * (0.7f + 0.3f * near) * ScaleForSize(size));
            using Pen pen = new(shown, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (it.S.Kind == Drill3DSegmentKind.PreviousRing && it.S.A.Z < 0) pen.DashStyle = DashStyle.Dash;
            if (it.S.Kind is Drill3DSegmentKind.BottomCharge or Drill3DSegmentKind.ColumnCharge or Drill3DSegmentKind.Stemming)
                pen.StartCap = pen.EndCap = LineCap.Flat;
            g.DrawLine(pen, it.A.X, it.A.Y, it.B.X, it.B.Y);
        }

        // Collar dots and toe markers on top.
        float dotR = 3.6f * ScaleForSize(size);
        foreach (Drill3DCollar c in scene.Collars.OrderByDescending(c => _camera.Project(c.Position, w, h).Depth))
        {
            ProjectedPoint p = _camera.Project(c.Position, w, h);
            if (!p.InFront) continue;
            Color fill = _mode == Drill3DColourMode.Delay && !c.IsEmpty ? DelayColour(c.DelayNumber, scene.MaxDelayNumber) : GroupColourOnDark(c.Group);
            using SolidBrush brush = new(fill);
            using Pen ring = new(Color.FromArgb(235, 240, 246), 1.1f);
            g.FillEllipse(brush, p.X - dotR, p.Y - dotR, dotR * 2, dotR * 2);
            g.DrawEllipse(ring, p.X - dotR, p.Y - dotR, dotR * 2, dotR * 2);
            if (c.IsEmpty)
            {
                using Pen x = new(Background, 1.2f);
                g.DrawLine(x, p.X - dotR * 0.6f, p.Y - dotR * 0.6f, p.X + dotR * 0.6f, p.Y + dotR * 0.6f);
                g.DrawLine(x, p.X - dotR * 0.6f, p.Y + dotR * 0.6f, p.X + dotR * 0.6f, p.Y - dotR * 0.6f);
            }
        }

        DrawTriad(g, size);
        DrawLegend(g, size, scene);
        using Font small = new("Segoe UI", 8.5f);
        using SolidBrush text = new(Color.FromArgb(170, 182, 196));
        int charged = scene.Collars.Count(c => !c.IsEmpty);
        g.DrawString($"{scene.Collars.Count} holes ({charged} charged)   toe plane {scene.ToeDepth:0.00} m   {_preset} view", small, text, 12, 10);
    }

    private static float ScaleForSize(Size s) => Math.Clamp(s.Height / 700f, 0.85f, 1.6f);

    private void DrawTriad(Graphics g, Size size)
    {
        (_, Vector3 r, Vector3 u) = _camera.Basis();
        float k = 20f * ScaleForSize(size);
        PointF o = new(120 * ScaleForSize(size), size.Height - 56 * ScaleForSize(size));
        using Font f = new("Segoe UI", 8.5f, FontStyle.Bold);
        (Vector3 axis, string label, Color col)[] axes =
        [
            (Vector3.UnitX, "X", Color.FromArgb(255, 110, 110)),
            (Vector3.UnitY, "Y", Color.FromArgb(120, 225, 130)),
            (Vector3.UnitZ, "Z (advance)", Color.FromArgb(120, 170, 255))
        ];
        foreach ((Vector3 axis, string label, Color col) in axes)
        {
            PointF dirv = new(Vector3.Dot(axis, r), -Vector3.Dot(axis, u));
            bool shortAxis = Math.Abs(dirv.X) + Math.Abs(dirv.Y) < 0.3f;
            if (shortAxis) dirv = new PointF(-0.55f, 0.45f);
            PointF e = new(o.X + dirv.X * k * 2.2f, o.Y + dirv.Y * k * 2.2f);
            using Pen p = new(col, 2f) { EndCap = LineCap.ArrowAnchor };
            g.DrawLine(p, o, e);
            using SolidBrush b = new(col);
            SizeF ls = g.MeasureString(label, f);
            float lx = dirv.X >= 0 ? e.X + 4 : e.X - ls.Width - 4;
            g.DrawString(label, f, b, lx, e.Y - ls.Height / 2 + (dirv.Y < -0.5f ? -6 : 0));
        }
    }

    private void DrawLegend(Graphics g, Size size, Drill3DScene scene)
    {
        using Font f = new("Segoe UI", 8.5f);
        using SolidBrush text = new(TextColour);
        var rows = new List<(string Label, Color Colour, float Width, bool Dash)>();
        switch (_mode)
        {
            case Drill3DColourMode.Group:
                foreach (HoleGroupType gt in scene.Collars.Select(c => c.Group).Distinct().OrderBy(x => (int)x))
                    rows.Add((gt.ToString(), GroupColourOnDark(gt), 4f, false));
                rows.Add(("Stemming", Mix(GroupColourOnDark(HoleGroupType.Stoping), StemColour, 0.55f), 2.4f, false));
                break;
            case Drill3DColourMode.Delay:
                break;
            default:
                rows.Add(("Bottom charge", BottomChargeColour, 4.2f, false));
                rows.Add(("Column charge", ColumnChargeColour, 3.6f, false));
                rows.Add(("Stemming", StemColour, 2.4f, false));
                rows.Add(("Uncharged hole", Color.FromArgb(104, 122, 146), 1.2f, false));
                break;
        }
        rows.Add(("Tunnel shell", ShellColour, 1.1f, false));
        if (_previous.Checked) rows.Add(("Previous round", Mix(ShellColour, Background, 0.5f), 1f, true));

        int rowH = 18;
        int extra = _mode == Drill3DColourMode.Delay ? 44 : 0;
        int boxW = 168, boxH = 26 + rows.Count * rowH + 10 + extra;
        Rectangle box = new(size.Width - boxW - 12, size.Height - boxH - 12, boxW, boxH);
        using (SolidBrush fill = new(Color.FromArgb(200, 16, 21, 28)))
        using (Pen edge = new(Color.FromArgb(70, 92, 116)))
        {
            g.FillRectangle(fill, box);
            g.DrawRectangle(edge, box);
        }
        string title = _mode switch { Drill3DColourMode.Delay => "Delay number", Drill3DColourMode.Charge => "Charge", _ => "Hole group" };
        using (Font bold = new("Segoe UI", 8.5f, FontStyle.Bold))
            g.DrawString(title, bold, text, box.X + 8, box.Y + 5);
        int y = box.Y + 26;
        if (_mode == Drill3DColourMode.Delay)
        {
            Rectangle bar = new(box.X + 8, y + 2, boxW - 16, 12);
            using (LinearGradientBrush lg = new(bar, DelayRamp[0], DelayRamp[^1], 0f))
            {
                ColorBlend blend = new(DelayRamp.Length)
                {
                    Colors = DelayRamp,
                    Positions = Enumerable.Range(0, DelayRamp.Length).Select(i => i / (float)(DelayRamp.Length - 1)).ToArray()
                };
                lg.InterpolationColors = blend;
                g.FillRectangle(lg, bar);
            }
            g.DrawString("1", f, text, bar.X - 1, bar.Bottom + 1);
            string maxText = scene.MaxDelayNumber.ToString();
            SizeF ms = g.MeasureString(maxText, f);
            g.DrawString(maxText, f, text, bar.Right - ms.Width + 3, bar.Bottom + 1);
            y += 44;
        }
        foreach ((string label, Color colour, float width, bool dash) in rows)
        {
            using Pen p = new(colour, Math.Min(width, 5f)) { DashStyle = dash ? DashStyle.Dash : DashStyle.Solid };
            g.DrawLine(p, box.X + 8, y + rowH / 2 - 1, box.X + 34, y + rowH / 2 - 1);
            g.DrawString(label, f, text, box.X + 42, y);
            y += rowH;
        }
    }

    // ---- mouse ---------------------------------------------------------------------------------------------

    private sealed class ViewSurface : Control
    {
        private readonly Drill3DViewControl _owner;

        public ViewSurface(Drill3DViewControl owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e) => _owner.Render(e.Graphics, ClientSize);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            _owner._lastMouse = e.Location;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point last = _owner._lastMouse;
            int dx = e.X - last.X, dy = e.Y - last.Y;
            if ((e.Button & MouseButtons.Left) != 0) { _owner._camera.Orbit(-dx, dy); Invalidate(); }
            else if ((e.Button & (MouseButtons.Right | MouseButtons.Middle)) != 0) { _owner._camera.Pan(dx, dy, ClientSize.Height); Invalidate(); }
            _owner._lastMouse = e.Location;
            base.OnMouseMove(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            float factor = e.Delta > 0 ? 0.88f : 1f / 0.88f;
            _owner._camera.ZoomAt(factor, e.X, e.Y, ClientSize.Width, ClientSize.Height);
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            _owner.FitView();
            base.OnMouseDoubleClick(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_owner._needsFit) _owner.FitView();
        }
    }
}
