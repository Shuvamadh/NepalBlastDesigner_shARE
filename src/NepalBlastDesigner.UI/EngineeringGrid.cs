using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

internal static class EngineeringGrid
{
    private static readonly HashSet<DataGridView> AccentWired = [];

    public static void Apply(DataGridView grid, bool readOnly = true)
    {
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = readOnly;
        grid.AllowUserToAddRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.BackgroundColor = Color.White;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = UiPalette.GridLine;
        grid.EnableHeadersVisualStyles = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.Font = new Font("Segoe UI", 8.25f);
        // Heights follow the font: a fixed 24 px header cut the column titles at 150% display scaling.
        grid.ColumnHeadersHeight = Math.Max(24, grid.Font.Height + 10);
        grid.RowTemplate.Height = Math.Max(22, grid.Font.Height + 5);

        grid.ColumnHeadersDefaultCellStyle.BackColor = UiPalette.PanelHeader;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiPalette.Text;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = UiPalette.PanelHeader;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = UiPalette.Text;
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

        grid.DefaultCellStyle.BackColor = Color.White;
        grid.DefaultCellStyle.ForeColor = UiPalette.Text;
        grid.DefaultCellStyle.SelectionBackColor = UiPalette.GridSelection;
        grid.DefaultCellStyle.SelectionForeColor = UiPalette.Text;
        grid.DefaultCellStyle.Padding = new Padding(3, 0, 3, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 251, 252);
        grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = UiPalette.GridSelection;
        grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = UiPalette.Text;

        ApplyColumnConventions(grid);

        if (AccentWired.Add(grid))
        {
            grid.RowPostPaint += DrawSelectedAccent;
            grid.DataBindingComplete += (_, _) => ApplyColumnConventions(grid);
            grid.ColumnAdded += (_, _) => ApplyColumnConventions(grid);
        }
    }

    public static void ApplyColumnConventions(DataGridView grid)
    {
        foreach (DataGridViewColumn column in grid.Columns)
        {
            string header = column.HeaderText;
            bool numeric = LooksNumeric(column.Name) || LooksNumeric(header);
            column.HeaderCell.Style.Alignment = numeric
                ? DataGridViewContentAlignment.MiddleRight
                : DataGridViewContentAlignment.MiddleLeft;
            column.DefaultCellStyle.Alignment = numeric
                ? DataGridViewContentAlignment.MiddleRight
                : DataGridViewContentAlignment.MiddleLeft;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }
    }

    public static bool IsStyled(DataGridView grid) =>
        grid.DefaultCellStyle.SelectionBackColor.ToArgb() == UiPalette.GridSelection.ToArgb() &&
        grid.DefaultCellStyle.SelectionForeColor.ToArgb() == UiPalette.Text.ToArgb() &&
        grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb() == UiPalette.PanelHeader.ToArgb();

    private static bool LooksNumeric(string text)
    {
        string t = text.Replace("_", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("/", "", StringComparison.OrdinalIgnoreCase)
            .ToLowerInvariant();
        return t.Contains("(m)") || t.Contains("(mm)") || t.Contains("(kg)") || t.Contains("(ms)") ||
               t.Contains("m3") || t.Contains("kgs") || t is "x" or "y" or "z" ||
               t.Contains("length") || t.Contains("depth") || t.Contains("diameter") ||
               t.Contains("charge") || t.Contains("delay") || t.Contains("holes") ||
               t.Contains("area") || t.Contains("volume") || t.Contains("ppv") ||
               t.Contains("burden") || t.Contains("spacing") || t.Contains("angle") ||
               t is "no" or "nos" || t.EndsWith("no.", StringComparison.Ordinal);
    }

    private static void DrawSelectedAccent(object? sender, DataGridViewRowPostPaintEventArgs e)
    {
        if (sender is not DataGridView grid || !grid.Rows[e.RowIndex].Selected) return;
        Rectangle bounds = e.RowBounds;
        bounds.Width = 3;
        bounds.X += 1;
        bounds.Y += 1;
        bounds.Height = Math.Max(1, bounds.Height - 2);
        using SolidBrush brush = new(UiPalette.Accent);
        e.Graphics.FillRectangle(brush, bounds);
    }
}
