using System.Drawing;

namespace NepalBlastDesigner.UI;

internal static class UiPalette
{
    public static readonly Color Accent = Color.FromArgb(47, 93, 140);
    public static readonly Color Panel = Color.FromArgb(245, 246, 248);
    public static readonly Color PanelHeader = Color.FromArgb(242, 243, 245);
    public static readonly Color Border = Color.FromArgb(208, 212, 217);
    public static readonly Color GridLine = Color.FromArgb(225, 228, 232);
    public static readonly Color GridSelection = Color.FromArgb(233, 236, 239);
    public static readonly Color Text = Color.FromArgb(31, 35, 40);
    public static readonly Color MutedText = Color.FromArgb(85, 96, 108);
    public static readonly Color Stale = Color.FromArgb(179, 105, 25);
    public static readonly Color Warning = Color.FromArgb(214, 137, 16);
    public static readonly Color Ok = Color.FromArgb(40, 120, 60);

    // UI-59..63 shell, tree and step-bar colours (named so a theme can replace them in one place).
    public static readonly Color Surface = Color.White;
    public static readonly Color DialogBorder = Color.FromArgb(205, 211, 218);
    public static readonly Color DialogText = Color.FromArgb(35, 43, 52);
    public static readonly Color DialogMutedText = Color.FromArgb(91, 103, 116);
    public static readonly Color Error = Color.FromArgb(192, 57, 43);
    public static readonly Color NavSelection = Color.FromArgb(226, 236, 247);
    public static readonly Color NavHover = Color.FromArgb(243, 246, 249);
    public static readonly Color SectionHeader = Color.FromArgb(233, 237, 241);
    public static readonly Color GridHeader = Color.FromArgb(238, 241, 244);
    public static readonly Color StepHover = Color.FromArgb(225, 233, 242);
    public static readonly Color OutsideRange = Color.FromArgb(255, 243, 205);
    public static readonly Color ReadOnlyField = Color.FromArgb(247, 249, 251);
    public static readonly Color DisabledFill = Color.FromArgb(226, 230, 235);
    public static readonly Color DisabledText = Color.FromArgb(120, 128, 138);
    public static readonly Color StatusDivider = Color.FromArgb(120, 255, 255, 255);
}
