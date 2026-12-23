using System.Text.RegularExpressions;

namespace TT_Website.Services;

public static class TeamScheduleRows
{
    /// <summary>Maps fixtures by their columns; a result is optional for upcoming matches.</summary>
    public static List<List<string>> Normalize(List<List<string>> rows)
    {
        if (rows.Count == 0) return [];
        var header = rows[0];
        var dateIndex = FindColumn(header, "Datum", "Termin");
        var timeIndex = FindColumn(header, "Zeit", "Uhrzeit");
        var homeIndex = FindColumn(header, "Heim", "Heimmannschaft");
        var guestIndex = FindColumn(header, "Gast", "Gastmannschaft");
        var resultIndex = FindColumn(header, "Ergebnis", "Spiele", "Resultat");
        var hasTeamColumns = homeIndex >= 0 && guestIndex >= 0;
        var result = new List<List<string>> { new() { "Datum", "Zeit", "Heim", "Gast", "Ergebnis" } };

        foreach (var row in rows.Skip(1))
        {
            // Older imports can have unnamed extra columns. Preserve their previous
            // result-based layout when necessary, but also accept fixtures without scores.
            var scoreIndex = row.FindLastIndex(value => Regex.IsMatch(value, @"^\d+\s*:\s*\d+$"));
            if (scoreIndex < 3) scoreIndex = -1;
            var home = Cell(row, hasTeamColumns ? homeIndex : scoreIndex >= 3 ? scoreIndex - 2 : 2);
            var guest = Cell(row, hasTeamColumns ? guestIndex : scoreIndex >= 3 ? scoreIndex - 1 : 3);
            if (string.IsNullOrWhiteSpace(home) || string.IsNullOrWhiteSpace(guest)) continue;

            var date = Cell(row, dateIndex >= 0 ? dateIndex : 0);
            var time = Cell(row, timeIndex >= 0 ? timeIndex : 1);
            var timeMatch = Regex.Match(time, @"\d{1,2}:\d{2}");
            var score = Cell(row, resultIndex >= 0 ? resultIndex : scoreIndex);
            result.Add([date, timeMatch.Success ? timeMatch.Value : time, home, guest,
                string.IsNullOrWhiteSpace(score) ? "Ausstehend" : score]);
        }

        return result.Count == 1 ? [] : result;
    }

    private static int FindColumn(List<string> header, params string[] labels) =>
        header.FindIndex(value => labels.Any(label => value.Trim().Equals(label, StringComparison.OrdinalIgnoreCase)));

    private static string Cell(List<string> row, int index) => index >= 0 && index < row.Count ? row[index] : "";
}
