namespace TT_Website.Models;

public sealed class PageTable
{
    public const int MaxColumns = 20;
    public const int MaxRows = 250;
    public const int MaxCellLength = 500;

    public string Name { get; set; } = "";
    public List<List<string>> Rows { get; set; } = [["", ""], ["", ""]];
    // Older CMS entries have no chart type and keep their original representation until edited.
    public ChartKind? ChartType { get; set; }
    public int LabelColumn { get; set; }
    public int ValueColumn { get; set; } = 1;

    public static List<List<string>> FromClipboard(string input)
    {
        var lines = input.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        var rows = lines.Select(line => line.Split('\t').Select(cell => cell.Trim()).ToList()).ToList();
        return PadRows(rows);
    }

    internal static List<List<string>> PadRows(List<List<string>> rows)
    {
        var columns = rows.Max(row => row.Count);
        ValidateSize(rows, columns);
        foreach (var row in rows)
            while (row.Count < columns) row.Add("");
        return rows;
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120)
            throw new InvalidDataException("Bitte einen Diagrammtitel mit maximal 120 Zeichen eingeben.");
        ValidateSize(Rows, Rows.FirstOrDefault()?.Count ?? 0);
        if (Rows[0].Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Bitte alle Spaltenüberschriften ausfüllen.");
        if (Rows.Any(row => row.Count != Rows[0].Count))
            throw new InvalidDataException("Bitte die Spaltenanzahl prüfen.");
        if (ChartType.HasValue) _ = ChartData.Create(this);
    }

    private static void ValidateSize(List<List<string>> rows, int columns)
    {
        if (rows.Count is < 2 or > MaxRows + 1 || columns is < 1 or > MaxColumns)
            throw new InvalidDataException($"Bitte eine Kopfzeile und 1 bis {MaxRows} Datenzeilen mit maximal {MaxColumns} Spalten angeben.");
        if (rows.Any(row => row.Any(cell => cell.Length > MaxCellLength)))
            throw new InvalidDataException($"Jede Zelle darf höchstens {MaxCellLength} Zeichen enthalten.");
    }
}
