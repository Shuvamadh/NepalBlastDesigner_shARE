using System.Drawing.Drawing2D;
using NepalBlastDesigner.Intelligence;

namespace NepalBlastDesigner.UI;

public sealed class LearningDashboardControl : Control
{
    private List<LearningRecord> _records = [];

    public LearningDashboardControl()
    {
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        BackColor = Color.White;
        MinimumSize = new Size(320, 180);
    }

    public void LoadRecords(IEnumerable<LearningRecord> records)
    {
        _records = records.ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle left = new(12, 12, Math.Max(120, Width / 2 - 18), Height - 24);
        Rectangle rightTop = new(Width / 2 + 6, 12, Math.Max(120, Width / 2 - 18), Math.Max(90, Height / 2 - 18));
        Rectangle rightBottom = new(Width / 2 + 6, Height / 2 + 6, Math.Max(120, Width / 2 - 18), Math.Max(90, Height / 2 - 18));
        DrawScatter(e.Graphics, left);
        DrawPullBars(e.Graphics, rightTop);
        DrawCycleBars(e.Graphics, rightBottom);
    }

    private void DrawScatter(Graphics g, Rectangle r)
    {
        DrawPanel(g, r, "Planned vs Actual Advance");
        Rectangle plot = Rectangle.Inflate(r, -42, -34);
        plot.Y += 10;
        plot.Height -= 10;
        if (plot.Width <= 10 || plot.Height <= 10) return;
        using Pen axis = new(Color.FromArgb(90, 95, 100));
        g.DrawRectangle(axis, plot);
        using Pen ideal = new(Color.FromArgb(80, 140, 80), 1) { DashStyle = DashStyle.Dash };
        g.DrawLine(ideal, plot.Left, plot.Bottom, plot.Right, plot.Top);
        TextRenderer.DrawText(g, "planned", Font, new Point(plot.Right - 50, plot.Bottom + 4), Color.DimGray);
        TextRenderer.DrawText(g, "actual", Font, new Point(plot.Left - 36, plot.Top - 18), Color.DimGray);

        if (_records.Count == 0)
        {
            TextRenderer.DrawText(g, "Add verified field results to display trend", Font, plot, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        double max = Math.Max(1, _records.Max(r => Math.Max(r.Features.PlannedAdvance, r.Result.ActualAdvance)));
        using Brush point = new SolidBrush(Color.FromArgb(48, 93, 190));
        foreach (LearningRecord record in _records)
        {
            double px = record.Features.PlannedAdvance / max;
            double py = record.Result.ActualAdvance / max;
            float x = plot.Left + (float)(px * plot.Width);
            float y = plot.Bottom - (float)(py * plot.Height);
            g.FillEllipse(point, x - 4, y - 4, 8, 8);
        }
    }

    private void DrawPullBars(Graphics g, Rectangle r)
    {
        DrawPanel(g, r, "Pull Efficiency by Rock Class");
        Rectangle plot = Rectangle.Inflate(r, -30, -34);
        plot.Y += 10;
        plot.Height -= 10;
        if (plot.Width <= 10 || plot.Height <= 10) return;

        List<PullEfficiencySummary> summaries = FieldResultAnalyzer.PullEfficiencyByRockClass(_records);
        if (summaries.Count == 0)
        {
            TextRenderer.DrawText(g, "No calibration-grade records yet", Font, plot, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        int gap = 10;
        int barWidth = Math.Max(18, (plot.Width - gap * (summaries.Count + 1)) / summaries.Count);
        using Brush barBrush = new SolidBrush(Color.FromArgb(68, 125, 163));
        using Pen axis = new(Color.FromArgb(90, 95, 100));
        g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
        for (int i = 0; i < summaries.Count; i++)
        {
            PullEfficiencySummary s = summaries[i];
            double value = Math.Clamp(s.AveragePullEfficiency, 0, 1.2);
            int h = (int)(plot.Height * Math.Min(1, value));
            int x = plot.Left + gap + i * (barWidth + gap);
            Rectangle bar = new(x, plot.Bottom - h, barWidth, h);
            g.FillRectangle(barBrush, bar);
            g.DrawRectangle(Pens.White, bar);
            TextRenderer.DrawText(g, $"{s.AveragePullEfficiency:P0}", Font, new Rectangle(x - 4, bar.Top - 20, barWidth + 8, 18), Color.Black, TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, s.GroupName, Font, new Rectangle(x - 18, plot.Bottom + 4, barWidth + 36, 30), Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }
    }

    private void DrawCycleBars(Graphics g, Rectangle r)
    {
        DrawPanel(g, r, "Cycle Time by Equipment / Cut");
        Rectangle plot = Rectangle.Inflate(r, -30, -34);
        plot.Y += 10;
        plot.Height -= 10;
        if (plot.Width <= 10 || plot.Height <= 10) return;

        List<CycleTimeSummary> summaries = FieldResultAnalyzer.CycleTimeByEquipment(_records).Take(5).ToList();
        if (summaries.Count == 0)
        {
            TextRenderer.DrawText(g, "Add cycle time in field results", Font, plot, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        double max = Math.Max(1, summaries.Max(s => s.AverageCycleTimeHours));
        int gap = 10;
        int barWidth = Math.Max(18, (plot.Width - gap * (summaries.Count + 1)) / summaries.Count);
        using Brush barBrush = new SolidBrush(Color.FromArgb(138, 112, 67));
        using Pen axis = new(Color.FromArgb(90, 95, 100));
        g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
        for (int i = 0; i < summaries.Count; i++)
        {
            CycleTimeSummary s = summaries[i];
            int h = (int)(plot.Height * Math.Clamp(s.AverageCycleTimeHours / max, 0, 1));
            int x = plot.Left + gap + i * (barWidth + gap);
            Rectangle bar = new(x, plot.Bottom - h, barWidth, h);
            g.FillRectangle(barBrush, bar);
            g.DrawRectangle(Pens.White, bar);
            TextRenderer.DrawText(g, $"{s.AverageCycleTimeHours:F1} h", Font, new Rectangle(x - 8, bar.Top - 20, barWidth + 16, 18), Color.Black, TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, s.GroupName, Font, new Rectangle(x - 22, plot.Bottom + 4, barWidth + 44, 30), Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }
    }

    private void DrawPanel(Graphics g, Rectangle r, string title)
    {
        using Brush fill = new SolidBrush(Color.FromArgb(250, 251, 252));
        using Pen border = new(Color.FromArgb(170, 176, 182));
        g.FillRectangle(fill, r);
        g.DrawRectangle(border, r);
        TextRenderer.DrawText(g, title, new Font(Font, FontStyle.Bold), new Rectangle(r.Left + 8, r.Top + 6, r.Width - 16, 20), Color.Black);
    }
}
