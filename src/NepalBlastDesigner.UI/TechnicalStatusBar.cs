using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>UI-60: accent-blue status bar with white text; checked toggle buttons get a translucent white plate.</summary>
internal sealed class TechnicalStatusRenderer : ToolStripProfessionalRenderer
{
    private sealed class Colors : ProfessionalColorTable
    {
        public Colors() { UseSystemColors = false; }
        public override Color SeparatorDark => UiPalette.StatusDivider;
        public override Color SeparatorLight => Color.Transparent;
        public override Color StatusStripGradientBegin => TechnicalChrome.StatusBar;
        public override Color StatusStripGradientEnd => TechnicalChrome.StatusBar;
    }

    public TechnicalStatusRenderer() : base(new Colors()) { RoundedEdges = false; }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using Brush back = new SolidBrush(TechnicalChrome.StatusBar);
        e.Graphics.FillRectangle(back, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

    /// <summary>UI-20: a status label that is too narrow ends in "..." (full text in its tooltip) instead of a cut letter.</summary>
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.Item is ToolStripStatusLabel { Spring: true } label)
        {
            e.TextFormat |= TextFormatFlags.EndEllipsis;
            label.ToolTipText = TextRenderer.MeasureText(label.Text, label.Font).Width > e.TextRectangle.Width ? label.Text : null;
        }
        base.OnRenderItemText(e);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is not ToolStripButton button) { base.OnRenderButtonBackground(e); return; }
        Rectangle rect = new(0, 1, button.Width - 1, button.Height - 3);
        int alpha = button.Checked ? 70 : button.Selected ? 35 : 0;
        if (alpha == 0) return;
        using Brush fill = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
        e.Graphics.FillRectangle(fill, rect);
        using Pen edge = new(Color.FromArgb(button.Checked ? 160 : 90, 255, 255, 255));
        e.Graphics.DrawRectangle(edge, rect);
    }
}
