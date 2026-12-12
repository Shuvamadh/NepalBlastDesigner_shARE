using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Shared visual and validation treatment for engineering input dialogs. The dialogs keep
/// ownership of their fields and bindings; this class only supplies consistent presentation.
/// </summary>
internal static class EngineeringDialogStyle
{
    private static Color Window => UiPalette.Panel;
    private static Color Surface => UiPalette.Surface;
    private static Color Border => UiPalette.DialogBorder;
    private static Color Text => UiPalette.DialogText;
    private static Color Muted => UiPalette.DialogMutedText;
    private static Color Accent => UiPalette.Accent; // UI-63: one accent app-wide (was 43,111,145)

    internal static void Apply(Form form, string heading, string description, Button primaryButton) =>
        Apply(form, heading, description, primaryButton, withChecks: false);

    /// <summary><paramref name="withChecks"/>: always add the Checks pane (UI-67: a dialog that reports its own checks
    /// through <see cref="SetChecks"/> without guide-tagged input boxes, such as the section dialog).</summary>
    internal static void Apply(Form form, string heading, string description, Button primaryButton, bool withChecks)
    {
        // UI-58: the dialogs are built in 96-dpi pixels. Without AutoScaleDimensions the scale factor is 1, so at
        // 150 % only the fonts grew and every fixed size (dialog, rows, header) stayed small and clipped text.
        form.AutoScaleDimensions = new SizeF(96F, 96F);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.Font = new Font("Segoe UI", 9f);
        form.BackColor = Window;
        form.FormBorderStyle = FormBorderStyle.Sizable;
        form.MaximizeBox = false;
        form.MinimizeBox = false;

        List<Control> existing = [.. form.Controls.Cast<Control>()];
        form.Controls.Clear();

        Panel body = new()
        {
            Dock = DockStyle.Fill,
            BackColor = Window,
            Padding = new Padding(12, 10, 12, 12)
        };
        foreach (Control control in existing) body.Controls.Add(control);

        const int titleHeight = 25;
        const int headerPaddingV = 11 + 8; // header.Padding top+bottom below
        Font noteFont = new("Segoe UI", 8.5f);

        // The description was getting silently clipped mid-sentence (no ellipsis) whenever it
        // needed more than one wrapped line, because the header panel had a fixed Height=72
        // regardless of description length - found via --screenshot-input-dialogs across
        // several real dialogs (2026-08-23). Measure the actual wrapped height instead of
        // guessing a fixed number, since description length varies a lot per dialog.
        int measureWidth = Math.Max(200, form.Width - 18 - 18 - 8 - 4); // header padding + accent bar + note's own left padding
        Size measured = TextRenderer.MeasureText(description, noteFont, new Size(measureWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        int headerHeight = Math.Max(56, titleHeight + headerPaddingV + measured.Height + 4);

        Panel header = new()
        {
            Dock = DockStyle.Top,
            Height = headerHeight,
            BackColor = Surface,
            Padding = new Padding(18, 11, 18, 8)
        };
        Panel accent = new() { Dock = DockStyle.Left, Width = 4, BackColor = Accent };
        Label title = new()
        {
            Dock = DockStyle.Top,
            Height = titleHeight,
            Text = heading,
            Font = new Font("Segoe UI Semibold", 12f),
            ForeColor = Text,
            Padding = new Padding(8, 0, 0, 0)
        };
        Label note = new()
        {
            Dock = DockStyle.Fill,
            Text = description,
            Font = noteFont,
            ForeColor = Muted,
            Padding = new Padding(8, 2, 0, 0)
        };
        header.Controls.Add(note);
        header.Controls.Add(title);
        header.Controls.Add(accent);

        // UI-58: the sizes above are 96-dpi estimates. Once the dialog has its real DPI and width, size the
        // title and the header from the fonts as drawn, so neither the title descenders nor the last line of
        // the description is cut at 125-200 % or when the dialog is resized.
        bool fitting = false;
        void FitHeader()
        {
            if (fitting || header.Width <= 0) return;
            fitting = true;
            try
            {
                int lineGap = Math.Max(2, title.Font.Height / 6);
                title.Height = title.Font.Height + lineGap;
                int textWidth = Math.Max(100, header.ClientSize.Width - header.Padding.Horizontal - accent.Width - note.Padding.Horizontal);
                Size noteSize = TextRenderer.MeasureText(description, note.Font, new Size(textWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                int wanted = header.Padding.Vertical + title.Height + note.Padding.Vertical + noteSize.Height + lineGap;
                if (header.Height != wanted) header.Height = wanted;
            }
            finally { fitting = false; }
        }
        form.Load += (_, _) => FitHeader();
        header.SizeChanged += (_, _) => FitHeader();
        form.DpiChanged += (_, _) => form.BeginInvoke(FitHeader);

        form.Controls.Add(body);
        form.Controls.Add(header);
        header.Paint += (_, e) =>
        {
            using Pen line = new(Border);
            e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        StyleTree(body);
        StylePrimaryButton(primaryButton);
        BuildShell(form, body, primaryButton, withChecks);
        DialogScreenFit.Attach(form);
    }

    private const int NavWidth = 200;
    private const int ChecksHeight = 90;

    /// <summary>UI-59: page list (when the body holds a TabControl with two or more pages), Checks pane and
    /// standard footer. The dialogs keep every control they created; this only re-parents and restyles.</summary>
    private static void BuildShell(Form form, Panel body, Button primaryButton, bool withChecks)
    {
        DialogShellState state = new(form);
        TabControl? tabs = body.Controls.OfType<TabControl>().FirstOrDefault(t => t.TabPages.Count >= 2);

        // Footer: the container that holds the primary button, when it is a direct bottom-docked child of the body.
        Control? footer = primaryButton.Parent;
        while (footer is not null && footer.Parent != body) footer = footer.Parent;
        if (footer is not null && footer.Dock != DockStyle.Bottom) footer = null;

        int growWidth = 0, growHeight = 0;
        if (tabs is not null)
        {
            int index = body.Controls.GetChildIndex(tabs);
            Panel host = new() { Dock = DockStyle.Fill, BackColor = Surface, BorderStyle = BorderStyle.FixedSingle };
            EngineeringDialogNav nav = new(tabs) { Width = NavWidth };
            body.Controls.Remove(tabs);
            tabs.Dock = DockStyle.Fill;
            host.Controls.Add(tabs);
            host.Controls.Add(nav);
            body.Controls.Add(host);
            body.Controls.SetChildIndex(host, index);
            foreach (TabPage page in tabs.TabPages)
            {
                // A page holding only the scrolling grid made by CreateInputPage runs edge to edge.
                bool gridPage = page.Controls.Count == 1 && page.Controls[0] is Panel { AutoScroll: true };
                page.Padding = gridPage ? Padding.Empty : new Padding(8);
            }
            TabStripHider.Attach(tabs);
            state.Tabs = tabs;
            state.Nav = nav;
            growWidth = NavWidth;
        }

        if (footer is not null) WrapFooter(form, body, footer, primaryButton);

        if (withChecks || tabs is not null || AnyGuide(body))
        {
            DialogChecksPane pane = new();
            body.Controls.Add(pane);
            if (footer?.Parent is { } footerHost && footerHost != body) body.Controls.SetChildIndex(pane, body.Controls.GetChildIndex(footerHost));
            state.AttachPane(pane);
            growHeight = ChecksHeight;
        }

        if (growWidth > 0 || growHeight > 0)
        {
            // Sizes are 96-dpi pixels here; the form's AutoScale scales them with the rest of the dialog.
            form.MinimumSize = new Size(form.MinimumSize.Width + growWidth, form.MinimumSize.Height + growHeight);
            form.Size = new Size(form.Width + growWidth, form.Height + growHeight);
        }
    }

    private static bool AnyGuide(Control root) =>
        root.Controls.Cast<Control>().Any(c => GuideOf(c) is not null || (c.HasChildren && AnyGuide(c)));

    private static void WrapFooter(Form form, Panel body, Control footer, Button primaryButton)
    {
        int index = body.Controls.GetChildIndex(footer);
        Panel host = new() { Dock = DockStyle.Bottom, Height = Math.Max(footer.Height, 46), BackColor = Window };
        body.Controls.Remove(footer);
        footer.Dock = DockStyle.Fill;
        footer.BackColor = Window;
        host.Controls.Add(footer);

        // Cancel sits left of the primary button, both right-aligned.
        if (footer is FlowLayoutPanel { FlowDirection: FlowDirection.RightToLeft } flow
            && form.CancelButton is Button cancel && cancel.Parent == flow && primaryButton.Parent == flow)
        {
            flow.Controls.SetChildIndex(primaryButton, 0);
            flow.Controls.SetChildIndex(cancel, 1);
        }

        // Help (F1) opens the quick-start guide that ships with the program (HelpFiles).
        // Dock ignores Margin, so the button fills a padded wrapper: normal height, centred like Cancel/Apply.
        Button help = new() { Text = "Help (F1)", Dock = DockStyle.Fill, TabStop = false };
        StyleSecondaryButton(help);
        help.Height = 30;
        Panel helpHost = new() { Dock = DockStyle.Left, Width = 112, Padding = new Padding(8, 8, 8, 8), BackColor = Window };
        helpHost.Controls.Add(help);
        help.Click += (_, _) => HelpFiles.Open(form, HelpFiles.QuickStart);
        host.Controls.Add(helpHost);
        form.KeyPreview = true;
        form.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F1 && e.Modifiers == Keys.None) { e.Handled = true; HelpFiles.Open(form, HelpFiles.QuickStart); }
        };
        host.Paint += (_, e) =>
        {
            using Pen line = new(Border);
            e.Graphics.DrawLine(line, 0, 0, host.Width, 0);
        };
        body.Controls.Add(host);
        body.Controls.SetChildIndex(host, index);
    }

    /// <summary>Replaces the page-list footnote text (muted, under the list). Does nothing for a dialog without a page list.</summary>
    internal static void SetNavFootnote(Form form, string? text) => DialogShellState.Of(form)?.Nav?.SetFootnote(text);

    /// <summary>UI-59: draws a status glyph and a muted right-aligned meta text before/after the page title in the page list.</summary>
    internal static void SetPageStatus(TabPage page, PageStatus status, string? meta)
    {
        EngineeringDialogNav.SetStatus(page, status, meta);
        DialogShellState.Of(page.FindForm())?.Nav?.RefreshList();
    }

    /// <summary>UI-59: replaces the dialog-supplied lines of the Checks pane. Ignored for a form not styled by Apply.</summary>
    internal static void SetChecks(Form form, IEnumerable<DialogCheck> checks)
    {
        if (DialogShellState.Of(form) is not { } state) return;
        state.Explicit.Clear();
        state.Explicit.AddRange(checks);
        state.Refresh();
    }

    internal static bool ShowValidation(Form owner, string subject, IEnumerable<string> errors)
    {
        string[] messages = [.. errors.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct()];
        // UI-59: a dialog styled with a Checks pane lists the errors there (no modal box).
        if (DialogShellState.Of(owner) is { Pane: not null } state)
        {
            state.Validation.Clear();
            state.Validation.AddRange(messages.Select(m => new DialogCheck(DialogCheckLevel.Error, null, m)));
            state.Refresh();
            if (messages.Length == 0) return true;
            state.Pane.Collapsed = false;
            return false;
        }
        if (messages.Length == 0) return true;
        MessageBox.Show(owner,
            "Please correct the following inputs:" + Environment.NewLine + Environment.NewLine +
            string.Join(Environment.NewLine, messages.Select(e => "- " + e)),
            subject,
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
        return false;
    }

    private static Color HeaderFill => UiPalette.GridHeader;

    /// <summary>UI-59: a four-column property grid, Parameter | Value | Unit | Typical range, with a grey
    /// header row and 1 px row separators. <see cref="AddInputRow"/> fills it; info bands and other
    /// full-width controls span the Value, Unit and Range columns.</summary>
    internal static TableLayoutPanel CreateInputTable()
    {
        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 0,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = Surface
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));

        table.RowCount = 1;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        string[] titles = ["Parameter", "Value", "Unit", "Typical range"];
        for (int column = 0; column < titles.Length; column++)
        {
            table.Controls.Add(new Label
            {
                Text = titles[column],
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(column == 0 ? 8 : 4, 0, 4, 0),
                Font = new Font("Segoe UI Semibold", 8.25f),
                ForeColor = Muted,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                Margin = Padding.Empty
            }, column, 0);
        }
        // Header fill and 1 px separators are painted per cell, so they follow the rows' real (DPI-scaled) bounds.
        table.CellPaint += (_, e) =>
        {
            if (e.Row == 0)
                using (SolidBrush fill = new(HeaderFill)) e.Graphics.FillRectangle(fill, e.CellBounds);
            using Pen line = new(e.Row == 0 ? Border : UiPalette.GridLine);
            e.Graphics.DrawLine(line, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
        };
        return table;
    }

    private const int CompactRowHeight = 26;

    /// <summary>Adds one grid row. <paramref name="height"/> is a minimum for tall editors: the default (or
    /// anything up to 38) gives the compact 26 px row, which still grows for a wrapping caption or a tall editor.</summary>
    internal static void AddInputRow(TableLayoutPanel table, string caption, Control editor, int height = 38, int assumedLabelColumnWidth = 250, string? guideKey = null)
    {
        int row = table.RowCount++;
        // UI-33: an input with a DesignInputGuide entry takes its label, unit, typical range and tooltip from the
        // guide, so every dialog describes an input the same way. Without one, "Label, unit" is split here.
        InputGuideEntry? guide = DesignInputGuide.Find(guideKey);
        bool fullWidth = IsFullWidth(editor);
        string label, unit = "", range = "";
        if (guide is not null)
        {
            label = fullWidth ? guide.Caption : guide.Label + CaptionSuffix(guide);
            if (!fullWidth) { unit = guide.Unit; range = RangeOnly(guide); }
        }
        else if (fullWidth) label = caption;
        else (label, unit) = SplitCaption(caption);

        // Long captions (e.g. "Planned round advance (set in Drilling & Cut)") would be cut off mid-word because
        // a label cannot wrap past a fixed row height, so measure the caption and grow the row. table.Width is not
        // meaningful yet (the table is laid out by its eventual parent), hence the caller's column-width estimate.
        Size measuredCaption = TextRenderer.MeasureText(label, table.Font,
            new Size(assumedLabelColumnWidth, int.MaxValue), TextFormatFlags.WordBreak);
        int rowMin = height <= 38 ? CompactRowHeight : height;
        int rowHeight = Math.Max(rowMin, Math.Max(editor.MinimumSize.Height + 10, measuredCaption.Height + 10));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));

        Label parameter = new()
        {
            Text = label,
            Dock = DockStyle.Fill,
            AutoEllipsis = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 6, 0),
            Margin = Padding.Empty,
            ForeColor = Text,
            // A literal "&" in a caption (e.g. "set in Drilling & Cut") must be displayed, not swallowed as a
            // mnemonic marker; see RibbonShellControl.cs for the same fix on ribbon buttons.
            UseMnemonic = false
        };
        table.Controls.Add(parameter, 0, row);
        editor.Margin = new Padding(4, 1, 4, 1);
        // UI-69: a single-line editor in a row made taller by a wrapped caption sat at the top of its cell while the
        // caption, unit and range were centred. Anchored left and right it is centred like them; full-width
        // editors (notes, info bands, grids) still fill the cell.
        if (fullWidth) editor.Dock = DockStyle.Fill;
        else
        {
            editor.Dock = DockStyle.None;
            editor.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }
        table.Controls.Add(editor, 1, row);
        if (fullWidth)
        {
            table.SetColumnSpan(editor, 3);
        }
        else
        {
            Label unitLabel = MutedCell(unit, 4);
            Label rangeLabel = MutedCell(range, 4);
            table.Controls.Add(unitLabel, 2, row);
            table.Controls.Add(rangeLabel, 3, row);
            if (editor is TextBox { Multiline: false } box && (unit.Length > 0 || guide?.TypicalMin is not null || guide?.TypicalMax is not null))
                box.TextAlign = HorizontalAlignment.Right; // numbers line up on the right edge
            if (guide is not null)
            {
                GuideTips.SetToolTip(unitLabel, guide.Tooltip);
                GuideTips.SetToolTip(rangeLabel, guide.Tooltip);
                if (guide.Use is InputUse.RecordOnly or InputUse.Retired) { unitLabel.ForeColor = Muted; rangeLabel.ForeColor = Muted; }
            }
        }
        if (guide is not null) AttachGuide(parameter, editor, guide);
    }

    private static Label MutedCell(string text, int left) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(left, 0, 4, 0),
        Margin = Padding.Empty,
        ForeColor = Muted,
        UseMnemonic = false
    };

    /// <summary>Info bands, multi-line and other non-field controls span the Value, Unit and Range columns.</summary>
    private static bool IsFullWidth(Control editor) =>
        editor is Label || editor.MinimumSize.Height > 40 ||
        editor is not (TextBox { Multiline: false } or ComboBox or NumericUpDown or CheckBox or DateTimePicker or MaskedTextBox);

    private static string CaptionSuffix(InputGuideEntry guide) => guide.Use switch
    {
        InputUse.RecordOnly => " (record only)",
        InputUse.Retired => " (not used)",
        _ => ""
    };

    /// <summary>Typical range without the unit (it has its own column): "0.5 to 3", "at least 5" or "at most 90".</summary>
    internal static string RangeOnly(InputGuideEntry guide)
    {
        static string Num(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        if (guide.TypicalMin is double min && guide.TypicalMax is double max) return $"{Num(min)} to {Num(max)}";
        if (guide.TypicalMin is double only) return "at least " + Num(only);
        return guide.TypicalMax is double top ? "at most " + Num(top) : "";
    }

    private static readonly HashSet<string> UnitTokens = new(StringComparer.Ordinal)
    {
        "m", "mm", "cm", "km", "kg", "g", "t", "%", "deg", "\u00B0", "MPa", "GPa", "kPa", "kN", "kg/m3", "kg/m", "m/s", "mm/s",
        "ms", "s", "g/cm3", "MJ/kg", "L/kg", "m2", "m3", "Hz", "h"
    };

    private static bool IsUnit(string text) => text.Length <= 10 && UnitTokens.Contains(text);

    /// <summary>Splits a caption "Label, unit" (or "Label (unit)") into label and unit when the unit is a
    /// short known token; "Label, unit (note)" keeps the note with the label. Anything else stays whole.</summary>
    internal static (string Label, string Unit) SplitCaption(string caption)
    {
        int comma = caption.LastIndexOf(", ", StringComparison.Ordinal);
        if (comma > 0)
        {
            string tail = caption[(comma + 2)..];
            if (IsUnit(tail)) return (caption[..comma], tail);
            int space = tail.IndexOf(" (", StringComparison.Ordinal);
            if (space > 0 && tail.EndsWith(')') && IsUnit(tail[..space])) return (caption[..comma] + tail[space..], tail[..space]);
        }
        if (caption.EndsWith(')'))
        {
            int open = caption.LastIndexOf(" (", StringComparison.Ordinal);
            if (open > 0 && IsUnit(caption[(open + 2)..^1])) return (caption[..open], caption[(open + 2)..^1]);
        }
        return (caption, "");
    }

    private static readonly ToolTip GuideTips = new() { AutoPopDelay = 30000, InitialDelay = 350, ReshowDelay = 100, ShowAlways = true };
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, InputGuideEntry> Bindings = [];

    /// <summary>The guide entry a numeric box was attached to by <see cref="AttachGuide(Control?, Control, InputGuideEntry)"/>, if any.</summary>
    internal static InputGuideEntry? GuideOf(Control control) => Bindings.TryGetValue(control, out InputGuideEntry? g) ? g : null;

    private static Color OutsideRange => UiPalette.OutsideRange;

    /// <summary>UI-33: tooltip with help, unit, typical range and how the calculation uses the
    /// input; record-only captions in muted text; a numeric box outside the typical range turns
    /// amber (a prompt to check, not a validation error - the dialog's own checks still apply).</summary>
    internal static void AttachGuide(Control? label, Control editor, InputGuideEntry guide)
    {
        string tip = guide.Tooltip;
        if (label is not null)
        {
            GuideTips.SetToolTip(label, tip);
            if (guide.Use is InputUse.RecordOnly or InputUse.Retired) label.ForeColor = Muted;
        }
        GuideTips.SetToolTip(editor, tip);
        if (editor is TextBox box && (guide.TypicalMin is not null || guide.TypicalMax is not null))
        {
            Bindings.Remove(box);
            Bindings.Add(box, guide);
            void Update()
            {
                if (box.ReadOnly) return;
                bool outside = double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
                    && guide.IsOutsideTypicalRange(v);
                box.BackColor = outside ? OutsideRange : Surface;
                DialogShellState.Of(box)?.Refresh(); // live "outside the typical range" line in the Checks pane
                GuideTips.SetToolTip(box, outside ? $"Outside the typical range ({guide.RangeText}). Check the value.{Environment.NewLine}{Environment.NewLine}{tip}" : tip);
            }
            box.TextChanged += (_, _) => Update();
            box.HandleCreated += (_, _) => Update();
        }
    }

    /// <summary>Same as <see cref="AttachGuide(Control?, Control, InputGuideEntry)"/> by guide key;
    /// does nothing for a key the guide does not list.</summary>
    internal static void AttachGuide(Control? label, Control editor, string key)
    {
        if (DesignInputGuide.Find(key) is InputGuideEntry guide) AttachGuide(label, editor, guide);
    }

    internal static TabPage CreateInputPage(string title, Control content)
    {
        TabPage page = new(title) { Padding = new Padding(0), BackColor = Surface };
        if (content is TableLayoutPanel)
        {
            Panel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Surface };
            scroller.Controls.Add(content);
            page.Controls.Add(scroller);
        }
        else
        {
            content.Dock = DockStyle.Fill;
            page.Controls.Add(content);
        }
        return page;
    }

    internal static Label CreateInfoBand(string text, bool multiline = false)
    {
        // A fixed MinimumSize.Height=76 silently clipped longer multiline notes (no ellipsis,
        // AutoEllipsis is off for multiline by design) - found via --screenshot-input-dialogs
        // across several real dialogs (2026-08-23), e.g. ExplosiveProductDialog's "Library
        // note" cut off mid-sentence while DetonatorDelayDialog's shorter "Verification note"
        // happened to fit. AddInputRow already grows the table row to match
        // editor.MinimumSize.Height, so computing an accurate minimum here is sufficient - no
        // other layout change needed. ~440px assumes the standard 62%-width editor column at
        // a ~800px dialog width (measured from CreateInputTable's column split); re-check with
        // a screenshot if a dialog is meaningfully narrower than that.
        const int assumedTextWidth = 400;
        int minHeight = 28;
        if (multiline)
        {
            Font font = new("Segoe UI", 9f);
            // Label renders via GDI+ (Graphics.DrawString), not GDI - TextRenderer.MeasureText
            // (GDI) first tried here measured noticeably narrower/shorter than the real
            // rendering, so the computed minimum still clipped. Graphics.MeasureString matches
            // the actual renderer.
            using Bitmap probe = new(1, 1);
            using Graphics g = Graphics.FromImage(probe);
            SizeF measured = g.MeasureString(text, font, assumedTextWidth, StringFormat.GenericTypographic);
            minHeight = Math.Max(76, (int)Math.Ceiling(measured.Height) + 20); // + Padding(8,6,8,6) vertical + margin
        }

        return new Label
        {
            Text = text,
            AutoEllipsis = !multiline,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = UiPalette.ReadOnlyField,
            ForeColor = Muted,
            Padding = new Padding(8, 6, 8, 6),
            MinimumSize = new Size(0, minHeight),
            TextAlign = multiline ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft
        };
    }

    private static void StyleTree(Control root)
    {
        foreach (Control control in root.Controls)
        {
            control.Font ??= new Font("Segoe UI", 9f);
            control.Margin = new Padding(4);

            switch (control)
            {
                case TabControl tabs:
                    tabs.Padding = new Point(16, 5);
                    tabs.BackColor = Window;
                    foreach (TabPage page in tabs.TabPages)
                    {
                        page.BackColor = Surface;
                        page.Padding = new Padding(12);
                    }
                    break;
                case TableLayoutPanel table when table.ColumnCount == 2 && table.ColumnStyles.Count == 0:
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
                    table.BackColor = Surface;
                    break;
                case GroupBox group:
                    group.ForeColor = Text;
                    group.BackColor = Surface;
                    group.Padding = new Padding(10, 8, 10, 10);
                    break;
                case TextBox box:
                    box.BorderStyle = BorderStyle.FixedSingle;
                    box.BackColor = box.ReadOnly ? UiPalette.ReadOnlyField : Surface;
                    box.ForeColor = box.ReadOnly ? Muted : Text;
                    break;
                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.System;
                    combo.BackColor = Surface;
                    break;
                case NumericUpDown numeric:
                    numeric.BorderStyle = BorderStyle.FixedSingle;
                    numeric.BackColor = Surface;
                    break;
                case DataGridView grid:
                    EngineeringGrid.Apply(grid, readOnly: false);
                    grid.BackgroundColor = Surface;
                    grid.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case Label label:
                    label.ForeColor = label.ForeColor == SystemColors.ControlText ? Text : label.ForeColor;
                    break;
                case Button button:
                    StyleSecondaryButton(button);
                    break;
            }

            if (control.HasChildren) StyleTree(control);
        }
    }

    /// <summary>
    /// One-line column headers: wrapping header text sits higher than single-line neighbours and is cut. Turns
    /// wrapping off and keeps every column at least as wide as its (bold) header at the grid's current DPI.
    /// </summary>
    internal static void FitGridHeaders(DataGridView grid)
    {
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        void Fit()
        {
            Font font = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                int w = TextRenderer.MeasureText(column.HeaderText, font, new Size(int.MaxValue, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                // The grid's own header measure includes the cell's text margins, which the plain measure missed.
                int header = grid.IsHandleCreated ? column.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, true) : 0;
                column.MinimumWidth = Math.Max(20, Math.Max(header + grid.LogicalToDeviceUnits(4), w + grid.LogicalToDeviceUnits(14)));
            }
        }
        grid.HandleCreated += (_, _) => Fit();
        grid.DpiChangedAfterParent += (_, _) => Fit();
        // The dialog's DPI scaling can enlarge the header font after the handle exists; measuring only then left
        // headers such as "Density [kg/m³]" clipped at 150 %. Measure again with the font that is drawn.
        grid.FontChanged += (_, _) => Fit();
        grid.ColumnHeadersDefaultCellStyleChanged += (_, _) => Fit();
        grid.VisibleChanged += (_, _) => { if (grid.Visible) Fit(); };
        if (grid.IsHandleCreated) Fit();
    }

    private static void StylePrimaryButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = Accent;
        button.ForeColor = Color.White;
        button.Font = new Font("Segoe UI Semibold", 9f);
        button.Height = Math.Max(30, button.Height);
        button.Width = Math.Max(96, button.Width);
        button.Text = button.Text.Equals("OK", StringComparison.OrdinalIgnoreCase) ? "Apply" : button.Text;
        // A disabled flat button draws system grey text whatever ForeColor says: grey text on the accent fill is unreadable,
        // so the disabled state uses a light fill and the enabled state the accent fill with white text.
        void Paint()
        {
            button.BackColor = button.Enabled ? Accent : UiPalette.DisabledFill;
            button.ForeColor = button.Enabled ? Color.White : UiPalette.DisabledText;
        }
        button.EnabledChanged += (_, _) => Paint();
        Paint();
    }

    private static void StyleSecondaryButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.BorderSize = 1;
        button.BackColor = Surface;
        button.ForeColor = Text;
        button.Height = Math.Max(30, button.Height);
    }
}
