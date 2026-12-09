using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

// UI-46 empty-canvas card and UI-47 start page. Kept out of MainForm.cs; nothing here runs in unattended runs.
public sealed partial class MainForm
{
    private EmptyCanvasStartCard? _startCard;

    private void BuildStartCard()
    {
        EmptyCanvasStartCard card = new() { Visible = false };
        card.TemplateRequested += (_, _) => OpenStartFromTemplate();
        card.SectionRequested += (_, _) => OpenTunnelSectionWizard();
        _canvas.Controls.Add(card);
        _canvas.Resize += (_, _) => card.CentreIn(_canvas);
        _startCard = card;
        card.CentreIn(_canvas);
    }

    /// <summary>Shown only for an empty canvas: no design and the section not confirmed. Never in smoke or screenshot runs.</summary>
    private void UpdateStartCard()
    {
        if (_startCard is null) return;
        bool show = !UnattendedMode && _design is null && !_input.SectionDefinitionConfirmed;
        if (show) _startCard.CentreIn(_canvas);
        if (_startCard.Visible != show) _startCard.Visible = show;
        if (show) _startCard.BringToFront();
    }

    private void ShowStartPageAtLaunch()
    {
        // A project path or any option on the command line means the user already chose what to open.
        if (UnattendedMode || !UserPreferences.ShowStartPage || Environment.GetCommandLineArgs().Length > 1) return;
        BeginInvoke(async () => await RunCommandAsync("Start Page", ShowStartPageAsync).ConfigureAwait(true));
    }

    private async Task ShowStartPageAsync()
    {
        if (UnattendedMode) return;
        using StartPageDialog dialog = new(UserPreferences.RecentProjects);
        dialog.ShowDialog(this);
        switch (dialog.Choice)
        {
            case StartPageChoice.Template: OpenStartFromTemplate(); break;
            case StartPageChoice.OpenProject: await OpenProjectAsync().ConfigureAwait(true); break;
            case StartPageChoice.OpenDemo: LoadDemoDefaults(); break;
            case StartPageChoice.OpenRecent when dialog.SelectedRecentPath is { } path:
                await OpenRecentAsync(path).ConfigureAwait(true);
                break;
        }
    }
}
