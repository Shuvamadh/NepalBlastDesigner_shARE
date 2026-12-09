using System.Drawing.Drawing2D;

namespace NepalBlastDesigner.UI;

/// <summary>Shared ISO 129-1-inspired paper-space dimension style for engineering sheets.</summary>
internal static class DimensionRenderer
{
    private static readonly Color Ink = Color.FromArgb(48, 62, 76);

    public static void DrawLinear(Graphics graphics, PointF start, PointF end, float offset, string text, Font font)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 2f) return;

        float nx = -dy / length;
        float ny = dx / length;
        PointF dimensionStart = new(start.X + nx * offset, start.Y + ny * offset);
        PointF dimensionEnd = new(end.X + nx * offset, end.Y + ny * offset);
        using Pen pen = new(Ink, 0.75f) { LineJoin = LineJoin.Miter };
        float extensionGap = Math.Sign(offset == 0 ? 1 : offset) * 1.5f;
        graphics.DrawLine(pen, start.X + nx * extensionGap, start.Y + ny * extensionGap,
            dimensionStart.X + nx * 3f, dimensionStart.Y + ny * 3f);
        graphics.DrawLine(pen, end.X + nx * extensionGap, end.Y + ny * extensionGap,
            dimensionEnd.X + nx * 3f, dimensionEnd.Y + ny * 3f);
        graphics.DrawLine(pen, dimensionStart, dimensionEnd);
        DrawArrow(graphics, dimensionStart, new PointF(dx / length, dy / length));
        DrawArrow(graphics, dimensionEnd, new PointF(-dx / length, -dy / length));

        Size size = TextRenderer.MeasureText(graphics, text, font, Size.Empty, TextFormatFlags.NoPadding);
        PointF middle = new((dimensionStart.X + dimensionEnd.X) / 2f, (dimensionStart.Y + dimensionEnd.Y) / 2f);
        Rectangle label = new((int)(middle.X - size.Width / 2f), (int)(middle.Y - size.Height - 2f), size.Width, size.Height);
        using Brush mask = new SolidBrush(Color.FromArgb(238, Color.White));
        graphics.FillRectangle(mask, Rectangle.Inflate(label, 2, 0));
        TextRenderer.DrawText(graphics, text, font, label, Ink, TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter);
    }

    public static void DrawLeader(Graphics graphics, PointF feature, PointF elbow, PointF textPoint, string text, Font font)
    {
        using Pen pen = new(Ink, 0.75f);
        graphics.DrawLine(pen, feature, elbow);
        graphics.DrawLine(pen, elbow, textPoint);
        PointF direction = Unit(new PointF(elbow.X - feature.X, elbow.Y - feature.Y));
        DrawArrow(graphics, feature, direction);
        Size size = TextRenderer.MeasureText(graphics, text, font, Size.Empty, TextFormatFlags.NoPadding);
        Rectangle label = new((int)textPoint.X + 2, (int)textPoint.Y - size.Height / 2, size.Width, size.Height);
        using Brush mask = new SolidBrush(Color.FromArgb(238, Color.White));
        graphics.FillRectangle(mask, Rectangle.Inflate(label, 2, 0));
        TextRenderer.DrawText(graphics, text, font, label, Ink, TextFormatFlags.NoPadding);
    }

    private static void DrawArrow(Graphics graphics, PointF tip, PointF direction)
    {
        PointF unit = Unit(direction);
        PointF normal = new(-unit.Y, unit.X);
        const float length = 5f;
        const float halfWidth = 2f;
        PointF back = new(tip.X + unit.X * length, tip.Y + unit.Y * length);
        PointF[] triangle =
        [
            tip,
            new PointF(back.X + normal.X * halfWidth, back.Y + normal.Y * halfWidth),
            new PointF(back.X - normal.X * halfWidth, back.Y - normal.Y * halfWidth)
        ];
        using Brush brush = new SolidBrush(Ink);
        graphics.FillPolygon(brush, triangle);
    }

    private static PointF Unit(PointF vector)
    {
        float length = MathF.Sqrt(vector.X * vector.X + vector.Y * vector.Y);
        return length < 0.001f ? new PointF(1f, 0f) : new PointF(vector.X / length, vector.Y / length);
    }
}
