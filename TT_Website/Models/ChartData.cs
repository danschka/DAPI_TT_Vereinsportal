using System.Globalization;
using Microsoft.VisualBasic.FileIO;

namespace TT_Website.Models;

public enum ChartKind { Bar, Pie }

public sealed record ChartPoint(string Label, decimal Value);

public sealed record ChartData(ChartKind Type, string Measure, IReadOnlyList<ChartPoint> Points)
{
    public static ChartData Create(PageTable source)
    {
        if (source.ChartType is not (ChartKind.Bar or ChartKind.Pie))
            throw new InvalidDataException("Bitte einen Diagrammtyp wählen.");
        int label = source.LabelColumn, value = source.ValueColumn;
        if (source.Rows.Count < 2 || label == value || label < 0 || value < 0 ||
            source.Rows.Any(row => row.Count <= Math.Max(label, value)))
            throw new InvalidDataException("Bitte zwei verschiedene Spalten für Beschriftung und Wert wählen.");

        var points = new List<ChartPoint>();
        for (var index = 1; index < source.Rows.Count; index++)
        {
            var row = source.Rows[index];
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            if (string.IsNullOrWhiteSpace(row[label]))
                throw new InvalidDataException($"In Zeile {index} fehlt die Beschriftung.");
            if (!TryNumber(row[value], out var number))
                throw new InvalidDataException($"Bitte in Zeile {index} einen Zahlenwert eingeben.");
            if (source.ChartType == ChartKind.Pie && number < 0)
                throw new InvalidDataException("Ein Kreisdiagramm kann keine negativen Werte darstellen. Bitte wähle das Balkendiagramm.");
            points.Add(new(row[label].Trim(), number));
        }
        if (points.Count == 0) throw new InvalidDataException("Gib eine Beschriftung und einen Wert ein, um die Vorschau zu sehen.");
        if (source.ChartType == ChartKind.Pie && points.All(p => p.Value == 0))
            throw new InvalidDataException("Für das Kreisdiagramm muss mindestens ein Wert größer als null sein.");
        return new(source.ChartType.Value, source.Rows[0][value].Trim(), points);
    }

    private static bool TryNumber(string input, out decimal number)
    {
        var text = input.Trim();
        if (text.Contains(','))
        {
            if (text.Contains('.') && System.Text.RegularExpressions.Regex.IsMatch(text, @"^[+-]?\d{1,3}(\.\d{3})+,\d+$"))
                text = text.Replace(".", "");
            text = text.Replace(',', '.');
        }
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out number);
    }

    public static List<List<string>> FromClipboard(string input)
    {
        var lines = input.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        if (lines.Length == 0) throw new InvalidDataException("Bitte zuerst Daten einfügen.");
        var separator = lines.Any(l => l.Contains('\t')) ? '\t' : lines.Any(l => l.Contains(';')) ? ';' : ',';
        using var parser = new TextFieldParser(new StringReader(input));
        parser.SetDelimiters(separator.ToString());
        var rows = new List<List<string>>();
        try
        {
            while (!parser.EndOfData)
            {
                if (parser.ReadFields() is { } fields) rows.Add(fields.ToList());
            }
        }
        catch (MalformedLineException)
        {
            throw new InvalidDataException("Bitte prüfe die Anführungszeichen in den eingefügten Daten.");
        }
        if (rows.Count == 0) throw new InvalidDataException("Bitte zuerst Daten einfügen.");
        var columns = rows.Max(row => row.Count);
        if (columns < 2) throw new InvalidDataException("Bitte mindestens zwei Spalten einfügen, z. B. Mannschaft und Punkte.");
        if (rows[0].Skip(1).Any(cell => TryNumber(cell, out _)))
            rows.Insert(0, Enumerable.Range(1, columns).Select(i => i == 1 ? "Kategorie" : i == 2 ? "Wert" : $"Spalte {i}").ToList());
        return PageTable.PadRows(rows);
    }
}
