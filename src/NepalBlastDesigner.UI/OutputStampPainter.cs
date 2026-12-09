using System.Drawing.Drawing2D;
using System.Drawing.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-5/EXP-6: GDI+ side of <see cref="OutputStamp"/> for the Round Sheet and for drawings copied to the clipboard.</summary>
internal static class OutputStampPainter
{
    /// <summary>The stamp across <paramref name="area"/>, see-through so the drawing below stays readable.</summary>
    public static void DrawWatermark(Graphics g, Rectangle area, string stamp)
    {
        if (stamp.Length == 0) return;
        GraphicsState state = g.Save();
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using Font probe = new("Arial", 100, FontStyle.Bold, GraphicsUnit.Pixel);
        SizeF unit = g.MeasureString(stamp, probe);
        float size = 100 * Math.Min(area.Width * 0.75f / unit.Width, area.Height * 0.5f / unit.Height);
        using Font font = new("Arial", size, FontStyle.Bold, GraphicsUnit.Pixel);
        using SolidBrush brush = new(Color.FromArgb(38, 190, 20, 20));
        using StringFormat centre = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.TranslateTransform(area.Left + area.Width / 2f, area.Top + area.Height / 2f);
        g.RotateTransform(-30);
        g.DrawString(stamp, font, brush, 0, 0, centre);
        g.Restore(state);
    }

    /// <summary>A copy of <paramref name="picture"/> with the stamp and, below it, the status, version, library and disclaimer lines.</summary>
    public static Bitmap WithStamp(Bitmap picture, BlastDesign design)
    {
        using Font font = new("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel);
        string text = string.Join(Environment.NewLine, OutputStamp.Lines(design));
        int footer;
        using (Graphics probe = Graphics.FromImage(picture))
            footer = (int)Math.Ceiling(probe.MeasureString(text, font, Math.Max(50, picture.Width - 16)).Height) + 12;
        Bitmap result = new(picture.Width, picture.Height + footer);
        using Graphics g = Graphics.FromImage(result);
        g.Clear(Color.White);
        g.DrawImageUnscaled(picture, 0, 0);
        DrawWatermark(g, new Rectangle(0, 0, picture.Width, picture.Height), OutputStamp.Watermark(design));
        g.DrawString(text, font, Brushes.Black, new RectangleF(8, picture.Height + 6, picture.Width - 16, footer));
        return result;
    }
}
