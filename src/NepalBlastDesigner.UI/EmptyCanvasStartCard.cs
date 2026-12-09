using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>
/// UI-46: small card centred over an empty canvas (no design, section not confirmed). It is a child control of the
/// canvas, so the canvas never paints it and it never ends up in a canvas bitmap when hidden.
/// </summary>
internal sealed class EmptyCanvasStartCard : Panel
{
    public event EventHandler? TemplateRequested;
    public event EventHandler? SectionRequested;

    public EmptyCanvasStartCard()
    {
        Font heading = new("Segoe UI Semibold", 11f);
        Font body = new("Segoe UI", 9f);
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        Padding = new Padding(16, 12, 16, 14);
        Width = 420;

        Label title = new()
        {
            Text = "Start a blast design",
            Font = heading,
            ForeColor = UiPalette.Text,
            AutoSize = false,
            Height = heading.Height + 4,
            Dock = DockStyle.Top
        };
        Label text = new()
        {
            Text = "Pick a template for a complete starting design, or define the tunnel section yourself.",
            Font = body,
            ForeColor = UiPalette.MutedText,
            AutoSize = false,
            Height = body.Height * 2 + 8,
            Dock = DockStyle.Top
        };
        Button template = MakeButton("Start from template", primary: true, body);
        Button section = MakeButton("Define section", primary: false, body);
        template.Click += (_, e) => TemplateRequested?.Invoke(this, e);
        section.Click += (_, e) => SectionRequested?.Invoke(this, e);

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Top,
            Height = template.Height + 6,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0)
        };
        buttons.Controls.Add(template);
        buttons.Controls.Add(section);

        // Docked top-down: later controls are placed first, so add in reverse reading order.
        Controls.Add(buttons);
        Controls.Add(text);
        Controls.Add(title);
        Height = Padding.Vertical + title.Height + text.Height + buttons.Height + 4;
    }

    private static Button MakeButton(string text, bool primary, Font font)
    {
        Button button = new()
        {
            Text = text,
            Font = font,
            AutoSize = false,
            Width = TextRenderer.MeasureText(text, font).Width + 34,
            Height = font.Height + 14,
            FlatStyle = FlatStyle.Flat,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 8, 0),
            BackColor = primary ? UiPalette.Accent : Color.White,
            ForeColor = primary ? Color.White : UiPalette.Accent
        };
        button.FlatAppearance.BorderColor = primary ? UiPalette.Accent : UiPalette.Border;
        return button;
    }

    /// <summary>Centres the card in <paramref name="host"/>; call on host resize.</summary>
    public void CentreIn(Control host) =>
        Location = new Point(Math.Max(0, (host.ClientSize.Width - Width) / 2), Math.Max(0, (host.ClientSize.Height - Height) / 2));
}
