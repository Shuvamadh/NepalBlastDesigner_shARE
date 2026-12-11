namespace NepalBlastDesigner.UI;

/// <summary>
/// UI-58: keeps a dialog inside the working area of the screen it opens on. Once the form has its real
/// (DPI-scaled) size, a form wider or taller than the working area is shrunk to fit and moved fully
/// inside. A form is never grown.
/// </summary>
internal static class DialogScreenFit
{
    private const int Margin = 8;

    internal static void Attach(Form form)
    {
        form.Load += (_, _) => Fit(form);
        form.DpiChanged += (_, _) => { if (form.IsHandleCreated) form.BeginInvoke(() => Fit(form)); };
    }

    private static void Fit(Form form)
    {
        if (form.IsDisposed || form.WindowState != FormWindowState.Normal) return;
        Rectangle area = WorkingArea(form);
        int maxW = Math.Max(200, area.Width - 2 * Margin);
        int maxH = Math.Max(150, area.Height - 2 * Margin);

        Size min = form.MinimumSize;
        if (min.Width > maxW || min.Height > maxH)
            form.MinimumSize = new Size(Math.Min(min.Width, maxW), Math.Min(min.Height, maxH));

        Size size = form.Size;
        Size fitted = new(Math.Min(size.Width, maxW), Math.Min(size.Height, maxH));
        if (fitted != size) form.Size = fitted;

        Rectangle bounds = form.Bounds;
        int x = Math.Min(Math.Max(bounds.X, area.Left + Margin), Math.Max(area.Left + Margin, area.Right - Margin - bounds.Width));
        int y = Math.Min(Math.Max(bounds.Y, area.Top + Margin), Math.Max(area.Top + Margin, area.Bottom - Margin - bounds.Height));
        if (x != bounds.X || y != bounds.Y) form.Location = new Point(x, y);
    }

    private static Rectangle WorkingArea(Form form)
    {
#if SMOKES
        // Screenshot audits: ROUNDCAD_WORKAREA=1920x1010 pretends the screen is a 1080p laptop's working area.
        string? fake = Environment.GetEnvironmentVariable("ROUNDCAD_WORKAREA");
        if (fake is not null && fake.Split('x') is [string w, string h] && int.TryParse(w, out int fw) && int.TryParse(h, out int fh))
            return new Rectangle(0, 0, fw, fh);
#endif
        try
        {
            if (form.Owner is { IsDisposed: false, IsHandleCreated: true } owner) return Screen.FromControl(owner).WorkingArea;
            return Screen.FromRectangle(form.Bounds).WorkingArea;
        }
        catch (Exception)
        {
            return Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
        }
    }
}
