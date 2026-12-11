using System.Drawing.Drawing2D;
using System.Globalization;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Owner-drawn logarithmic Q scale (0.001 - 1000) with one coloured band per rock class. The class limits are
/// the same ones <c>BlastabilityMapper.RockClassFromQ</c> and the Rock Mass Quality class cards use
/// (I &gt; 40, II 10-40, III 1-10, IV 0.1-1, V 0.01-0.1, VI &lt; 0.01). Sizes are 96-dpi numbers multiplied by
/// <see cref="Control.DeviceDpi"/> / 96 at paint time; the plot is inset so the end labels are never clipped.
/// </summary>
internal sealed class QScaleBarControl : Control
{
    private const double MinQ = 0.001;
    private const double MaxQ = 1000.0;

    // Lower limit, upper limit, class label. Order: left (VI) to right (I).
    private static readonly (double Lo, double Hi, string Roman, Color Fill)[] Bands =
    [
        (MinQ, 0.01, "VI", Color.FromArgb(201, 179, 176)),
        (0.01, 0.1, "V", Color.FromArgb(217, 194, 176)),
        (0.1, 1, "IV", Color.FromArgb(230, 215, 184)),
        (1, 10, "III", Color.FromArgb(220, 230, 200)),
        (10, 40, "II", Color.FromArgb(198, 221, 194)),
        (40, MaxQ, "I", Color.FromArgb(181, 211, 185))
    ];

    private static readonly double[] Ticks = [0.001, 0.01, 0.1, 1, 10, 40, 100, 1000];

    private double _q;

    public QScaleBarControl()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Height = 62;
        MinimumSize = new Size(120, 0);
        Font = new Font("Segoe UI", 8.25f);
        TabStop = false;
    }

    /// <summary>Height that fits the marker caption, the bar and the tick labels at the current font and DPI.</summary>
    public int PreferredHeight
    {
        get
        {
            float s = DeviceDpi / 96f;
            return (int)Math.Ceiling(Font.Height + 2 + 8 * s + 18 * s + 4 * s + Font.Height + 8 * s);
        }
    }

    /// <summary>Current Q, or 0 / negative when not yet valid (no marker drawn).</summary>
    public double QValue
    {
        get => _q;
        set { if (_q != value) { _q = value; Invalidate(); } }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float s = DeviceDpi / 96f;
        using Font small = new("Segoe UI", 8f);
        using Font bold = new("Segoe UI", 8.5f, FontStyle.Bold);

        // Horizontal inset = half of the widest end label + a margin, so "0.001" and "1000" are fully visible.
        float labelHalf = Math.Max(g.MeasureString("1000", small).Width, g.MeasureString("0.001", small).Width) / 2f;
        float left = labelHalf + 4 * s;
        float right = Width - labelHalf - 4 * s;
        if (right - left < 40 * s) return;
        float markerRoom = bold.Height + 8 * s;             // marker caption above the bar
        float barTop = markerRoom;
        float barH = 18 * s;
        float barBottom = barTop + barH;

        float X(double q) => left + (float)((Math.Log10(Math.Clamp(q, MinQ, MaxQ)) - Math.Log10(MinQ)) / (Math.Log10(MaxQ) - Math.Log10(MinQ))) * (right - left);

        using Pen white = new(Color.White, Math.Max(1f, s));
        using StringFormat center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        foreach ((double lo, double hi, string roman, Color fill) in Bands)
        {
            RectangleF r = new(X(lo), barTop, X(hi) - X(lo), barH);
            using SolidBrush b = new(fill);
            g.FillRectangle(b, r);
            g.DrawRectangle(white, r.X, r.Y, r.Width, r.Height);
            using SolidBrush ink = new(UiPalette.Text);
            g.DrawString(roman, bold, ink, r, center);
        }

        using Pen tick = new(UiPalette.MutedText, Math.Max(1f, s));
        using SolidBrush muted = new(UiPalette.MutedText);
        foreach (double t in Ticks)
        {
            float x = X(t);
            g.DrawLine(tick, x, barBottom, x, barBottom + 4 * s);
            string label = t.ToString("0.###", CultureInfo.InvariantCulture);
            SizeF size = g.MeasureString(label, small);
            g.DrawString(label, small, muted, x - size.Width / 2f, barBottom + 4 * s);
        }

        if (_q > 0)
        {
            float x = X(_q);
            using Pen mark = new(UiPalette.Accent, Math.Max(2f, 2f * s));
            g.DrawLine(mark, x, barTop - 2 * s, x, barBottom);
            using SolidBrush accent = new(UiPalette.Accent);
            g.FillPolygon(accent, [new PointF(x, barTop - 2 * s), new PointF(x - 4 * s, barTop - 8 * s), new PointF(x + 4 * s, barTop - 8 * s)]);
            string caption = "Q = " + _q.ToString("0.###", CultureInfo.InvariantCulture) + (_q < MinQ || _q > MaxQ ? "  (off scale)" : "");
            SizeF cs = g.MeasureString(caption, bold);
            float cx = Math.Clamp(x - cs.Width / 2f, 0, Math.Max(0, Width - cs.Width));
            g.DrawString(caption, bold, accent, cx, Math.Max(0, barTop - 8 * s - cs.Height));
        }
    }
}
