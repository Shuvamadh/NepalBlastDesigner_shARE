using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Shared visual and validation treatment for engineering input dialogs. The dialogs keep
/// ownership of their fields and bindings; this class only supplies consistent presentation.
/// </summary>
internal static class EngineeringDialogStyle
{
    private static readonly Color Window = Color.FromArgb(245, 246, 248);
    private static readonly Color Surface = Color.White;
    private static readonly Color Border = Color.FromArgb(205, 211, 218);
    private static readonly Color Text = Color.FromArgb(35, 43, 52);
    private static readonly Color Muted = Color.FromArgb(91, 103, 116);
    private static readonly Color Accent = Color.FromArgb(43, 111, 145);

    internal static void Apply(Form form, string heading, string description, Button primaryButton)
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
        int headerHeight = Math.Max(72, titleHeight + headerPaddingV + measured.Height + 4);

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
        StyleTree(body);
        StylePrimaryButton(primaryButton);
        DialogScreenFit.Attach(form);
    }

    internal static bool ShowValidation(Form owner, string subject, IEnumerable<string> errors)
    {
        string[] messages = [.. errors.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct()];
        if (messages.Length == 0) return true;
        MessageBox.Show(owner,
            "Please correct the following inputs:" + Environment.NewLine + Environment.NewLine +
            string.Join(Environment.NewLine, messages.Select(e => "- " + e)),
            subject,
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
        return false;
    }

    internal static TableLayoutPanel CreateInputTable()
    {
        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 0,
            Padding = new Padding(12, 10, 12, 12),
            BackColor = Surface
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        return table;
    }

    internal static void AddInputRow(TableLayoutPanel table, string caption, Control editor, int height = 38, int assumedLabelColumnWidth = 250, string? guideKey = null)
    {
        int row = table.RowCount++;
        // UI-33: an input with a DesignInputGuide entry takes its caption (label, unit, and a
        // "record only" marker when no calculation reads it) and its tooltip from the guide, so
        // every dialog describes an input the same way.
        InputGuideEntry? guide = DesignInputGuide.Find(guideKey);
        if (guide is not null) caption = guide.Caption;

        // Long captions (e.g. "Planned round advance, m (set in Drilling & Cut)") were being
        // silently cut off mid-word because the label had no way to wrap and the row height
        // never grew to fit it - found via --screenshot-input-dialogs (06_drilling_and_cut,
        // 08_charging_adjustments, 2026-09-23). table.Width is not yet meaningful here (the
        // table is docked/auto-sized by its eventual parent, laid out after this call), so
        // assume the label column's approximate real width the same way CreateInfoBand assumes
        // its editor column width: 38% of a ~760px dialog, minus the table/label padding.
        // Callers with a narrower dialog (e.g. HolesOnLineDialog) should pass their own
        // narrower estimate so short captions don't get wrapped/clipped unnecessarily.
        Size measuredCaption = TextRenderer.MeasureText(caption, table.Font,
            new Size(assumedLabelColumnWidth, int.MaxValue), TextFormatFlags.WordBreak);
        int rowHeight = Math.Max(height, Math.Max(editor.MinimumSize.Height + 10, measuredCaption.Height + 14));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
        table.Controls.Add(new Label
        {
            Text = caption,
            Dock = DockStyle.Fill,
            AutoEllipsis = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(4, 0, 10, 0),
            ForeColor = Text,
            // Without this, a literal "&" in a caption (e.g. "set in Drilling & Cut") is
            // swallowed as a mnemonic-escape marker instead of being displayed - these labels
            // are not accelerator targets, so mnemonics serve no purpose here. Same root cause
            // documented and fixed for ribbon buttons in RibbonShellControl.cs.
            UseMnemonic = false
        }, 0, row);
        editor.Margin = new Padding(6, 6, 4, 5);
        editor.Dock = DockStyle.Fill;
        table.Controls.Add(editor, 1, row);
        if (guide is not null) AttachGuide((Label)table.GetControlFromPosition(0, row)!, editor, guide);
    }

    private static readonly ToolTip GuideTips = new() { AutoPopDelay = 30000, InitialDelay = 350, ReshowDelay = 100, ShowAlways = true };
    private static readonly Color OutsideRange = Color.FromArgb(255, 243, 205);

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
            void Update()
            {
                if (box.ReadOnly) return;
                bool outside = double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
                    && guide.IsOutsideTypicalRange(v);
                box.BackColor = outside ? OutsideRange : Surface;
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
            BackColor = Color.FromArgb(247, 249, 251),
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
                    box.BackColor = box.ReadOnly ? Color.FromArgb(247, 249, 251) : Surface;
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
