using System.Runtime.CompilerServices;
using System.Windows.Forms;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// UI-59: per-dialog state of a form styled by <see cref="EngineeringDialogStyle.Apply"/>: the page list,
/// the Checks pane and the three sources of check lines (validation errors, explicit checks set by the
/// dialog, live typical-range warnings collected from the guide-attached boxes).
/// </summary>
internal sealed class DialogShellState
{
    private static readonly ConditionalWeakTable<Form, DialogShellState> Shells = [];
    private IReadOnlyList<DialogChecksPane.Item>? _last;

    internal DialogShellState(Form form) { Form = form; Shells.Add(form, this); }

    internal Form Form { get; }
    internal TabControl? Tabs { get; set; }
    internal EngineeringDialogNav? Nav { get; set; }
    internal DialogChecksPane? Pane { get; private set; }
    internal List<DialogCheck> Validation { get; } = [];
    internal List<DialogCheck> Explicit { get; } = [];

    internal static DialogShellState? Of(Form? form) => form is not null && Shells.TryGetValue(form, out DialogShellState? s) ? s : null;

    internal static DialogShellState? Of(Control? control) => Of(control?.FindForm());

    internal void AttachPane(DialogChecksPane pane)
    {
        Pane = pane;
        pane.Activated += target =>
        {
            for (Control? c = target; c is not null; c = c.Parent)
                if (c is TabPage page && Tabs is not null && Tabs.TabPages.Contains(page)) { Tabs.SelectedTab = page; break; }
            target.Focus();
        };
        Form.Load += (_, _) => Refresh();
        Refresh();
    }

    internal void Refresh()
    {
        if (Pane is null || Pane.IsDisposed) return;
        List<DialogChecksPane.Item> items = [];
        items.AddRange(Validation.Select(c => new DialogChecksPane.Item(c, null)));
        items.AddRange(Explicit.Select(c => new DialogChecksPane.Item(c, null)));
        CollectLive(Form, items);
        if (_last is not null && _last.SequenceEqual(items)) return;
        _last = items;
        Pane.SetItems(items);
    }

    private static void CollectLive(Control root, List<DialogChecksPane.Item> items)
    {
        foreach (Control control in root.Controls)
        {
            if (control is TextBox { ReadOnly: false } box && EngineeringDialogStyle.GuideOf(box) is { Use: not InputUse.Retired } guide)
            {
                string text = box.Text.Trim();
                if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && guide.IsOutsideTypicalRange(v))
                {
                    string unit = string.IsNullOrEmpty(guide.Unit) ? "" : " " + guide.Unit;
                    items.Add(new DialogChecksPane.Item(new DialogCheck(DialogCheckLevel.Warning, null,
                        $"{guide.Label} {text}{unit} is outside the typical range {guide.RangeText}"), box));
                }
            }
            if (control.HasChildren) CollectLive(control, items);
        }
    }
}
