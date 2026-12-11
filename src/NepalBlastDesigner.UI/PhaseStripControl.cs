using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>Status of one workflow step as shown by the step bar (UI-60). The selected step is drawn as current.</summary>
internal enum PhaseStepStatus { Todo, Done, Warning }

/// <summary>Status and a short live text for one step, e.g. "54 holes". Empty text shows the name only.</summary>
internal sealed record PhaseStepInfo(PhaseStepStatus Status, string Meta);

internal sealed class PhaseStripControl : UserControl
{
    private readonly Button _back = new();
    private readonly Button _next = new();
    private readonly StepBar _bar = new();
    private DesignPhase _selectedPhase = DesignPhase.Profile;

    public PhaseStripControl()
    {
        Dock = DockStyle.Fill;
        BackColor = UiPalette.PanelHeader;
        Padding = new Padding(6, 3, 6, 3);
        Height = PreferredStripHeight;

        ConfigureNav(_back, "< Back");
        ConfigureNav(_next, "Next >");
        _back.Dock = DockStyle.Left;
        _next.Dock = DockStyle.Right;
        _back.Click += (_, _) => SelectPrevious();
        _next.Click += (_, _) => SelectNext();
        _bar.Dock = DockStyle.Fill;
        _bar.PhaseClicked += (_, phase) => SelectedPhase = phase;

        Controls.Add(_bar);
        Controls.Add(_next);
        Controls.Add(_back);
        ApplyVisualState();
    }

    public event EventHandler<DesignPhase>? SelectedPhaseChanged;

    /// <summary>Preferred height from the font, so nothing clips at 125 / 150 %. The nav buttons need the font height
    /// plus border and text margin; +18 with 4 px padding clipped "&lt; Back" / "Next &gt;" at 150 %.</summary>
    public int PreferredStripHeight => Math.Max(_bar.Font.Height, Font.Height) + 22;

    public DesignPhase SelectedPhase
    {
        get => _selectedPhase;
        set
        {
            if (_selectedPhase == value) return;
            _selectedPhase = value;
            ApplyVisualState();
            SelectedPhaseChanged?.Invoke(this, value);
        }
    }

    /// <summary>Live per-step status (derived by MainForm from the inputs, the computed design and its warnings).</summary>
    public void SetSteps(IReadOnlyDictionary<DesignPhase, PhaseStepInfo> steps)
    {
        _bar.Steps = steps;
        _bar.Invalidate();
    }

    private void SelectPrevious()
    {
        int current = (int)_selectedPhase;
        if (current > 1) SelectedPhase = (DesignPhase)(current - 1);
    }

    private void SelectNext()
    {
        int current = (int)_selectedPhase;
        if (current < 6) SelectedPhase = (DesignPhase)(current + 1);
    }

    private void ConfigureNav(Button button, string text)
    {
        button.Text = text;
        button.AutoSize = false;
        button.Width = TextRenderer.MeasureText(text, Font).Width + 26;
        button.Margin = Padding.Empty;
        button.Padding = Padding.Empty;
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = Color.White;
        button.ForeColor = UiPalette.Accent;
        button.UseMnemonic = false;
        button.FlatAppearance.BorderColor = UiPalette.Border;
    }

    private void ApplyVisualState()
    {
        _bar.Selected = _selectedPhase;
        _bar.Invalidate();
        _back.Enabled = _selectedPhase != DesignPhase.Profile;
        _next.Enabled = _selectedPhase != DesignPhase.RoundSheet;
    }

    /// <summary>The six step chips, owner-drawn so the live text can be dropped when a chip gets narrow.</summary>
    private sealed class StepBar : Control
    {
        private readonly Dictionary<DesignPhase, Rectangle> _hit = [];
        public IReadOnlyDictionary<DesignPhase, PhaseStepInfo> Steps { get; set; } = new Dictionary<DesignPhase, PhaseStepInfo>();
        public DesignPhase Selected { get; set; } = DesignPhase.Profile;
        public event EventHandler<DesignPhase>? PhaseClicked;

        public StepBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = new Font("Segoe UI", 9f);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            foreach ((DesignPhase phase, Rectangle rect) in _hit)
                if (rect.Contains(e.Location)) { PhaseClicked?.Invoke(this, phase); return; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiPalette.PanelHeader);
            _hit.Clear();
            DesignPhase[] phases = Enum.GetValues<DesignPhase>();
            int gap = Font.Height / 2 + 4; // room for the chevron between chips
            int chipHeight = Math.Min(Height, Font.Height + 10);
            int top = (Height - chipHeight) / 2;
            int chipWidth = (Width - gap * (phases.Length - 1)) / phases.Length;
            using Font bold = new(Font, FontStyle.Bold);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left;
            int pad = 8;

            for (int i = 0; i < phases.Length; i++)
            {
                DesignPhase phase = phases[i];
                Rectangle chip = new(i * (chipWidth + gap), top, chipWidth, chipHeight);
                _hit[phase] = chip;
                bool selected = phase == Selected;
                PhaseStepInfo info = Steps.TryGetValue(phase, out PhaseStepInfo? found) ? found : new PhaseStepInfo(PhaseStepStatus.Todo, "");
                using (Brush back = new SolidBrush(selected ? UiPalette.Accent : Color.White)) g.FillRectangle(back, chip);
                using (Pen border = new(selected ? UiPalette.Accent : UiPalette.Border)) g.DrawRectangle(border, chip.Left, chip.Top, chip.Width - 1, chip.Height - 1);

                string glyph = info.Status == PhaseStepStatus.Warning ? "▲" : selected ? "●" : info.Status == PhaseStepStatus.Done ? "✓" : "○";
                Color glyphColor = selected ? Color.White
                    : info.Status == PhaseStepStatus.Done ? UiPalette.Ok
                    : info.Status == PhaseStepStatus.Warning ? UiPalette.Warning : UiPalette.MutedText;
                Color textColor = selected ? Color.White : UiPalette.Text;
                Color metaColor = selected ? UiPalette.StepHover : info.Status == PhaseStepStatus.Warning ? UiPalette.Stale : UiPalette.MutedText;

                string number = ((int)phase).ToString();
                string name = phase.DisplayName();
                int glyphWidth = TextRenderer.MeasureText(g, glyph, Font, Size.Empty, TextFormatFlags.NoPadding).Width + 5;
                int avail = chip.Width - 2 * pad - glyphWidth;

                // Fit rule: name and number are kept; the live text is dropped first, then the number.
                string head = $"{number} {name}";
                int headWidth = TextRenderer.MeasureText(g, head, bold, Size.Empty, flags).Width;
                string meta = info.Meta;
                int metaWidth = meta.Length == 0 ? 0 : TextRenderer.MeasureText(g, meta, Font, Size.Empty, flags).Width + 6;
                if (headWidth + metaWidth > avail) { meta = ""; metaWidth = 0; }
                if (headWidth > avail)
                {
                    head = name;
                    headWidth = TextRenderer.MeasureText(g, head, bold, Size.Empty, flags).Width;
                }

                int x = chip.Left + pad;
                TextRenderer.DrawText(g, glyph, Font, new Rectangle(x, chip.Top, glyphWidth, chip.Height), glyphColor, flags);
                x += glyphWidth;
                TextRenderer.DrawText(g, head, bold, new Rectangle(x, chip.Top, Math.Max(1, chip.Right - x - 2), chip.Height), textColor, flags | TextFormatFlags.EndEllipsis);
                if (meta.Length > 0)
                    TextRenderer.DrawText(g, meta, Font, new Rectangle(x + headWidth + 6, chip.Top, Math.Max(1, chip.Right - (x + headWidth + 6) - 2), chip.Height), metaColor, flags | TextFormatFlags.EndEllipsis);

                if (i < phases.Length - 1)
                    TextRenderer.DrawText(g, "›", Font, new Rectangle(chip.Right, chip.Top, gap, chip.Height), UiPalette.MutedText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
