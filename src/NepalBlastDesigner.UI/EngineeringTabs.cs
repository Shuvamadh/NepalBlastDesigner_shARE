using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>UI-31: one look for the two tab strips of the main window (output pages and tables).</summary>
internal static class EngineeringTabs
{
    private static readonly Font TabFont = new("Segoe UI", 8.5f);
    public static int TabHeight { get; } = TabFont.Height + 10;

    public static void Apply(TabControl tabs)
    {
        tabs.Font = TabFont;
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        tabs.Padding = new Point(12, 4);
        tabs.ItemSize = new Size(tabs.ItemSize.Width, TabHeight);
        tabs.DrawItem += DrawTab;
    }

    private static void DrawTab(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0 || e.Index >= tabs.TabCount) return;
        bool selected = e.Index == tabs.SelectedIndex;
        Rectangle bounds = tabs.GetTabRect(e.Index);
        using (SolidBrush back = new(selected ? Color.White : UiPalette.PanelHeader)) e.Graphics.FillRectangle(back, bounds);
        if (selected)
        {
            // The accent line sits on the outer edge, away from the page the tab belongs to.
            int y = tabs.Alignment == TabAlignment.Bottom ? bounds.Bottom - 3 : bounds.Top;
            using SolidBrush accent = new(UiPalette.Accent);
            e.Graphics.FillRectangle(accent, bounds.Left, y, bounds.Width, 3);
        }
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, TabFont, bounds,
            selected ? UiPalette.Accent : UiPalette.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
