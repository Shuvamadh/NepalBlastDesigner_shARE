using System.Globalization;
using System.Text;

namespace NepalBlastDesigner.Export;

/// <summary>
/// EXP-3: outcome of a CSV import. <see cref="Rows"/> holds the rows that were read completely;
/// <see cref="Errors"/> lists, in file order, every row that was skipped and why. A file that lacks a
/// required column is refused as a whole: <see cref="Refused"/> is true, <see cref="Rows"/> is empty
/// and <see cref="Errors"/> holds the one message that names the column(s).
/// </summary>
public sealed class CsvImportResult<T>
{
    public List<T> Rows { get; } = [];
    public List<string> Errors { get; } = [];
    public bool Refused { get; internal set; }

    /// <summary>DAT-8: all or nothing. A file is importable only when it was not refused, no row has an error and it
    /// holds at least one row. Rows is still filled with the readable rows so the preview can show them.</summary>
    public bool CanImport => !Refused && Errors.Count == 0 && Rows.Count > 0;

    /// <summary>DAT-8: adds every row to <paramref name="target"/> when <see cref="CanImport"/>; otherwise changes nothing
    /// and returns false.</summary>
    public bool TryCommit(ICollection<T> target)
    {
        if (!CanImport) return false;
        foreach (T row in Rows) target.Add(row);
        return true;
    }

    /// <summary>DAT-8: the row-by-row report, one line per problem row ("Line N: ..."), headed by what would happen.</summary>
    public string Report()
    {
        string head = Refused ? "File refused. Nothing was imported."
            : Errors.Count > 0 ? $"{Errors.Count} row(s) have errors; {Rows.Count} row(s) are fine. Nothing was imported - fix the file and import again."
            : $"{Rows.Count} row(s) are ready to import.";
        return Errors.Count == 0 ? head : head + Environment.NewLine + string.Join(Environment.NewLine, Errors);
    }

    /// <summary>Errors as one text block for a message box (first <paramref name="max"/> lines, then a count).</summary>
    public string ErrorSummary(int max = 15)
    {
        if (Errors.Count == 0) return "";
        List<string> lines = [.. Errors.Take(max)];
        if (Errors.Count > max) lines.Add($"... and {Errors.Count - max} more.");
        return string.Join(Environment.NewLine, lines);
    }
}

internal readonly record struct CsvColumn(string Name, string? OldName = null);

internal readonly record struct CsvRecord(int Line, List<string> Cells);

/// <summary>One shared RFC 4180 reader: quoted cells, doubled quotes, commas and CR / LF / CRLF inside quotes.</summary>
internal static class CsvReader
{
    /// <summary>Splits the whole text in one pass. Blank lines are skipped. Returns null and sets
    /// <paramref name="error"/> when a quoted cell is never closed.</summary>
    public static List<CsvRecord>? Parse(string text, out string? error)
    {
        error = null;
        List<CsvRecord> records = [];
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];

        List<string> cells = [];
        StringBuilder cell = new();
        bool inQuotes = false, wasQuoted = false;
        int line = 1, recordLine = 1, quoteLine = 1;

        void EndCell()
        {
            cells.Add(cell.ToString());
            cell.Clear();
            wasQuoted = false;
        }
        void EndRecord()
        {
            bool blank = cells.Count == 0 && cell.Length == 0 && !wasQuoted;
            if (!blank)
            {
                EndCell();
                records.Add(new CsvRecord(recordLine, cells));
                cells = [];
            }
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else
                {
                    if (c == '\n' || (c == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n'))) line++;
                    cell.Append(c);
                }
            }
            else if (c == '"' && cell.Length == 0 && !wasQuoted)
            {
                inQuotes = true;
                wasQuoted = true;
                quoteLine = line;
            }
            else if (c == ',') EndCell();
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRecord();
                line++;
                recordLine = line;
            }
            else cell.Append(c);
        }

        if (inQuotes)
        {
            error = $"A quoted cell that starts on line {quoteLine} is never closed.";
            return null;
        }
        EndRecord();
        return records;
    }
}

/// <summary>One data row with typed, culture-independent cell access. A bad cell adds a problem; the row is then skipped.</summary>
internal sealed class CsvRow
{
    private readonly List<string> _cells;
    private readonly Dictionary<string, int> _index;
    private readonly HashSet<string> _required;
    private readonly List<string> _problems = [];

    internal CsvRow(List<string> cells, Dictionary<string, int> index, HashSet<string> required)
    {
        _cells = cells;
        _index = index;
        _required = required;
    }

    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Raw cell (not trimmed); null when the column is absent from the file.</summary>
    private string? Cell(string name) =>
        _index.TryGetValue(name, out int i) ? (i < _cells.Count ? _cells[i] : "") : null;

    internal void AddProblem(string name, string why) => Fail(name, why);

    private void Fail(string name, string why) => _problems.Add($"{name}: {why}");

    /// <summary>True when the cell has a usable text; false (and a problem for required columns) when absent or blank.</summary>
    private bool TryGet(string name, out string text)
    {
        text = Cell(name)?.Trim() ?? "";
        if (text.Length > 0) return true;
        if (_required.Contains(name)) Fail(name, "required value is empty");
        return false;
    }

    /// <summary>Text cell, kept exactly as written (formula-defusing apostrophe removed). Blank or absent gives the fallback.</summary>
    public string Text(string name, string fallback = "")
    {
        string? raw = Cell(name);
        if (raw is null) return fallback;
        if (raw.Trim().Length == 0)
        {
            if (_required.Contains(name)) Fail(name, "required value is empty");
            return fallback;
        }
        return CsvCell.Unescape(raw);
    }

    public double Double(string name, double fallback)
    {
        if (!TryGet(name, out string text)) return fallback;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value)
            || (double.IsNaN(value) && _required.Contains(name)))
        {
            Fail(name, $"'{text}' is not a number");
            return fallback;
        }
        return value;
    }

    public int Int(string name, int fallback)
    {
        if (!TryGet(name, out string text)) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            Fail(name, $"'{text}' is not a whole number");
            return fallback;
        }
        return value;
    }

    /// <summary>true/false, yes/no, y/n, 1/0 (any case). A blank optional cell is false; anything else is an error.</summary>
    public bool Bool(string name)
    {
        if (!TryGet(name, out string text)) return false;
        switch (text.ToLowerInvariant())
        {
            case "true": case "yes": case "y": case "1": return true;
            case "false": case "no": case "n": case "0": return false;
            default:
                Fail(name, $"'{text}' is not true/false");
                return false;
        }
    }

    public DateTime Date(string name, DateTime fallback)
    {
        if (!TryGet(name, out string text)) return fallback;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value))
        {
            Fail(name, $"'{text}' is not a date (use yyyy-MM-dd)");
            return fallback;
        }
        return value;
    }

    public DateTime? NullableDate(string name)
    {
        if (!TryGet(name, out string text)) return null;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value))
        {
            Fail(name, $"'{text}' is not a date (use yyyy-MM-dd)");
            return null;
        }
        return value;
    }

    public T Enum<T>(string name, T fallback) where T : struct, Enum
    {
        if (!TryGet(name, out string text)) return fallback;
        if (!System.Enum.TryParse(text, true, out T value) || !System.Enum.IsDefined(value))
        {
            Fail(name, $"'{text}' is not a valid {typeof(T).Name}");
            return fallback;
        }
        return value;
    }
}

internal static class CsvImporter
{
    /// <summary>Reads <paramref name="csv"/> with the shared reader. <paramref name="build"/> receives each data row and the
    /// 1-based number the row gets if it is kept.</summary>
    public static CsvImportResult<T> Run<T>(string csv, CsvColumn[] columns, string[] required, Func<CsvRow, int, T> build)
    {
        CsvImportResult<T> result = new();
        List<CsvRecord>? records = CsvReader.Parse(csv, out string? error);
        if (records is null)
        {
            result.Refused = true;
            result.Errors.Add($"File refused: {error}");
            return result;
        }
        if (records.Count == 0) return result;

        Dictionary<string, int> header = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < records[0].Cells.Count; i++)
        {
            string name = records[0].Cells[i].Trim();
            if (name.Length > 0) header.TryAdd(name, i);
        }

        Dictionary<string, int> index = new(StringComparer.OrdinalIgnoreCase);
        foreach (CsvColumn column in columns)
        {
            if (header.TryGetValue(column.Name, out int i) || (column.OldName is not null && header.TryGetValue(column.OldName, out i)))
                index[column.Name] = i;
        }

        List<string> missing = [];
        foreach (string name in required)
        {
            if (index.ContainsKey(name)) continue;
            string? old = columns.First(c => c.Name == name).OldName;
            missing.Add(old is null ? name : $"{name} (older files: {old})");
        }
        if (missing.Count > 0)
        {
            result.Refused = true;
            result.Errors.Add($"File refused: required column(s) missing: {string.Join(", ", missing)}.");
            return result;
        }

        HashSet<string> requiredSet = new(required, StringComparer.OrdinalIgnoreCase);
        for (int r = 1; r < records.Count; r++)
        {
            // EXP-6: the status and disclaimer lines our own exports write after the table (one cell, starts with '#').
            if (records[r].Cells is [['#', ..]]) continue;
            CsvRow row = new(records[r].Cells, index, requiredSet);
            T item = build(row, result.Rows.Count + 1);
            if (row.Problems.Count == 0) result.Rows.Add(item);
            else result.Errors.Add($"Line {records[r].Line}: row rejected - {string.Join("; ", row.Problems)}.");
        }
        return result;
    }

    /// <summary>Compatibility for callers that want only the rows: a refused file throws, skipped rows are dropped.</summary>
    public static List<T> RowsOrThrow<T>(CsvImportResult<T> result)
    {
        if (result.Refused) throw new InvalidDataException(result.Errors[0]);
        if (result.Errors.Count > 0) throw new InvalidDataException(result.Report()); // DAT-8: all or nothing
        return result.Rows;
    }
}
