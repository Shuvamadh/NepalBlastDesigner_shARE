namespace NepalBlastDesigner.UI;

/// <summary>Keyboard shortcuts and the Recent list. The ribbon is the only visible command surface (UI-37).</summary>
public sealed partial class MainForm
{
    /// <summary>
    /// The menu strip sits in a row of height zero and is never seen: it only carries the shortcuts. Every item
    /// does what its ribbon button does.
    /// </summary>
    private MenuStrip BuildShortcutMenu()
    {
        ToolStripMenuItem shortcuts = new("Shortcuts");
        void Add(string text, Keys keys, Action action) =>
            shortcuts.DropDownItems.Add(new ToolStripMenuItem(text, null, (_, _) => action()) { ShortcutKeys = keys });

        Add("New", Keys.Control | Keys.N, NewProject);
        Add("Open", Keys.Control | Keys.O, async () => await OpenProjectAsync().ConfigureAwait(true));
        Add("Save", Keys.Control | Keys.S, async () => await SaveProjectAsync().ConfigureAwait(true));
        Add("Save As", Keys.Control | Keys.Shift | Keys.S, async () => await SaveProjectAsAsync().ConfigureAwait(true));
        Add("Print the Round Sheet", Keys.Control | Keys.P, PrintRoundSheet);
        Add("Export the Round Sheet PDF", Keys.Control | Keys.E, ExportOutputPagePdf);
        Add("Undo", Keys.Control | Keys.Z, UndoHoleEdit);
        Add("Redo", Keys.Control | Keys.Y, RedoHoleEdit);
        Add("Compute", Keys.F5, Compute);
        Add("Section view", Keys.F7, ToggleSectionView);

        MenuStrip menu = new();
        menu.Items.Add(shortcuts);
        return menu;
    }

    /// <summary>Ctrl+0 fits the drawing, Ctrl+plus and Ctrl+minus zoom about its centre.</summary>
    private bool ZoomByKey(Keys key)
    {
        switch (key)
        {
            case Keys.D0 or Keys.NumPad0:
                _canvas.ZoomToFit();
                return true;
            case Keys.Oemplus or Keys.Add:
                _canvas.ZoomBy(1.25f);
                return true;
            case Keys.OemMinus or Keys.Subtract:
                _canvas.ZoomBy(0.8f);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The project files opened or saved last, as a menu under the File button.</summary>
    private void ShowRecentProjects()
    {
        ContextMenuStrip menu = BuildRecentMenu();
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        if (_ribbon.FileButtonScreenBounds is Rectangle bounds) menu.Show(new Point(bounds.Left, bounds.Bottom));
        else menu.Show(Cursor.Position);
    }

    internal ContextMenuStrip BuildRecentMenu()
    {
        ContextMenuStrip menu = new() { ShowImageMargin = false };
        AddRecentItems(menu.Items);
        return menu;
    }

    private void AddRecentItems(ToolStripItemCollection items)
    {
        IReadOnlyList<string> recent = UserPreferences.RecentProjects;
        if (recent.Count == 0)
        {
            items.Add("No recent projects").Enabled = false;
            return;
        }
        foreach (string path in recent)
        {
            ToolStripItem item = items.Add(Path.GetFileName(path), null, async (_, _) => await OpenRecentAsync(path).ConfigureAwait(true));
            item.ToolTipText = path;
            item.Enabled = path != _projectPath;
        }
    }

    /// <summary>
    /// UI-43: the application menu under the ribbon's File button. Every item runs the same command as its former ribbon
    /// button (OnRibbonCommand), so there is one implementation of each. Shortcut text is display only; the hidden menu strip owns the keys.
    /// </summary>
    private void ShowFileMenu()
    {
        ContextMenuStrip menu = BuildFileMenu();
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        if (_ribbon.FileButtonScreenBounds is Rectangle bounds) menu.Show(new Point(bounds.Left, bounds.Bottom));
        else menu.Show(this, new Point(0, 0));
    }

    internal ContextMenuStrip BuildFileMenu()
    {
        ContextMenuStrip menu = new() { ShowItemToolTips = true };
        ToolStripMenuItem Item(string text, string command, string? shortcut = null) =>
            new(text, null, (_, _) => OnRibbonCommand(this, command)) { ShortcutKeyDisplayString = shortcut };

        menu.Items.Add(Item("New", RibbonCommands.NewProject, "Ctrl+N"));
        menu.Items.Add(Item("New from template...", RibbonCommands.NewFromTemplate));
        menu.Items.Add(Item("Open...", RibbonCommands.Open, "Ctrl+O"));
        ToolStripMenuItem recent = new("Recent");
        AddRecentItems(recent.DropDownItems);
        recent.DropDown.ShowItemToolTips = true;
        menu.Items.Add(recent);
        menu.Items.Add(Item("Save", RibbonCommands.Save, "Ctrl+S"));
        menu.Items.Add(Item("Save as...", RibbonCommands.SaveAs, "Ctrl+Shift+S"));
        menu.Items.Add(Item("Recover work...", RibbonCommands.Recover));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Save as template...", RibbonCommands.SaveAsTemplate));
        menu.Items.Add(Item("Demo round", RibbonCommands.DemoDefaults));
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem import = new("Import");
        import.DropDownItems.Add(Item("Explosive library CSV...", RibbonCommands.ImportExplosives));
        import.DropDownItems.Add(Item("Rock database CSV...", RibbonCommands.ImportRockUnits));
        import.DropDownItems.Add(Item("Detonator series CSV...", RibbonCommands.ImportDetonatorSeries));
        menu.Items.Add(import);
        ToolStripMenuItem export = new("Export");
        export.DropDownItems.Add(Item("Explosive library CSV...", RibbonCommands.ExportExplosives));
        export.DropDownItems.Add(Item("Rock database CSV...", RibbonCommands.ExportRockUnits));
        menu.Items.Add(export);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Project settings...", RibbonCommands.ProjectSettings));
        menu.Items.Add(Item("Options...", RibbonCommands.DisplayOptions));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("About...", RibbonCommands.About));
        menu.Items.Add(Item("Exit", RibbonCommands.Exit));
        return menu;
    }

    internal Task OpenRecentAsync(string path) => RunCommandAsync("Open Project", async () =>
    {
        if (!await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) return;
        await LoadProjectFileAsync(path).ConfigureAwait(true);
    });
}
