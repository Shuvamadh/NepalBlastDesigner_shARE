using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

internal sealed class PhaseStripControl : UserControl
{
    private readonly Dictionary<DesignPhase, Button> _buttons = [];
    private readonly Button _back = new();
    private readonly Button _next = new();
    private DesignPhase _selectedPhase = DesignPhase.Profile;

    public PhaseStripControl()
    {
        Dock = DockStyle.Fill;
        Height = 36;
        BackColor = UiPalette.PanelHeader;
        Padding = new Padding(6, 4, 6, 4);

        FlowLayoutPanel row = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = UiPalette.PanelHeader
        };

        ConfigureNav(_back, "< Back");
        _back.Click += (_, _) => SelectPrevious();
        row.Controls.Add(_back);

        foreach (DesignPhase phase in Enum.GetValues<DesignPhase>())
        {
            Button button = new()
            {
                Text = $"{(int)phase} {phase.DisplayName()}",
                Width = phase == DesignPhase.RoundSheet ? 118 : 95,
                Height = 26,
                Margin = new Padding(3, 0, 3, 0),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Tag = phase
            };
            button.FlatAppearance.BorderColor = UiPalette.Border;
            button.Click += (_, _) => SelectedPhase = (DesignPhase)button.Tag;
            _buttons.Add(phase, button);
            row.Controls.Add(button);

            if (phase != DesignPhase.RoundSheet)
            {
                row.Controls.Add(new Label
                {
                    Text = ">",
                    Width = 14,
                    Height = 26,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = UiPalette.MutedText,
                    Font = new Font("Segoe UI", 8f, FontStyle.Bold)
                });
            }
        }

        ConfigureNav(_next, "Next >");
        _next.Click += (_, _) => SelectNext();
        row.Controls.Add(_next);

        Controls.Add(row);
        ApplyVisualState();
    }

    public event EventHandler<DesignPhase>? SelectedPhaseChanged;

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

    private static void ConfigureNav(Button button, string text)
    {
        button.Text = text;
        button.Width = 62;
        button.Height = 26;
        button.Margin = new Padding(2, 0, 8, 0);
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = Color.White;
        button.ForeColor = UiPalette.Accent;
        button.Font = new Font("Segoe UI", 8f);
        button.FlatAppearance.BorderColor = UiPalette.Border;
    }

    private void ApplyVisualState()
    {
        foreach ((DesignPhase phase, Button button) in _buttons)
        {
            bool selected = phase == _selectedPhase;
            button.BackColor = selected ? UiPalette.Accent : Color.White;
            button.ForeColor = selected ? Color.White : UiPalette.Text;
            button.FlatAppearance.BorderColor = selected ? UiPalette.Accent : UiPalette.Border;
        }

        _back.Enabled = _selectedPhase != DesignPhase.Profile;
        _next.Enabled = _selectedPhase != DesignPhase.RoundSheet;
    }
}
