using HtmlAgilityPack;
using System.Text.Json;
using System.Text.RegularExpressions;
using TT_Website.Models;

namespace TT_Website.Services;

public record TeamImportData(
    string? League,
    string? Season,
    string TableDataJson,
    string ScheduleDataJson,
    string StatisticsDataJson,
    DateTime LastSyncedAt);

public record RankingImportData(
    List<List<string>> Rows,
    DateTime LastSyncedAt);

public class MyTischtennisImportService
{
    private readonly HttpClient _httpClient;
    private readonly RemoteDocumentCache? cache;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public MyTischtennisImportService(HttpClient httpClient, RemoteDocumentCache? cache = null)
    {
        _httpClient = httpClient;
        this.cache = cache;
    }

    public async Task ImportAsync(Team team)
    {
        if (string.IsNullOrWhiteSpace(team.MyTischtennisLeagueUrl))
            return;

        var url = CreateRequiredUri(team.MyTischtennisLeagueUrl, "myTischtennis-URL");
        var statisticsUrl = TryCreateOptionalUri(team.MyTischtennisStatisticsUrl);
        var scheduleUrl = TryCreateOptionalUri(team.MyTischtennisScheduleUrl, "myTischtennis-Spielplan-URL");
        var importData = await ImportFromUrisAsync(url, statisticsUrl, scheduleUrl);

        team.League = importData.League;
        team.Season = importData.Season;
        team.TableDataJson = importData.TableDataJson;
        team.ScheduleDataJson = importData.ScheduleDataJson;
        team.StatisticsDataJson = importData.StatisticsDataJson;
        team.LastSyncedAt = importData.LastSyncedAt;
    }

    public async Task<TeamImportData> ImportAsync(
        string myTischtennisLeagueUrl,
        string? myTischtennisStatisticsUrl = null,
        string? myTischtennisScheduleUrl = null)
    {
        var url = CreateRequiredUri(myTischtennisLeagueUrl, "myTischtennis-URL");
        var statisticsUrl = TryCreateOptionalUri(myTischtennisStatisticsUrl);
        var scheduleUrl = TryCreateOptionalUri(myTischtennisScheduleUrl, "myTischtennis-Spielplan-URL");

        return await ImportFromUrisAsync(url, statisticsUrl, scheduleUrl);
    }

    public async Task<RankingImportData> ImportRankingAsync(string rankingUrl)
    {
        var url = CreateRequiredUri(rankingUrl, "myTischtennis-Ranglisten-URL");
        var doc = await LoadDocumentAsync(url);
        var table = FindBestTable(doc, GetRankingTableScore);
        var rows = NormalizeRankingRows(ReadTableRows(table));

        return new RankingImportData(rows, DateTime.Now);
    }

    private async Task<TeamImportData> ImportFromUrisAsync(Uri url, Uri? statisticsUrl, Uri? scheduleUrl)
    {
        var statisticsSource = statisticsUrl ?? url;
        var scheduleSource = scheduleUrl ?? statisticsSource;
        var scheduleDoc = await LoadFirstDocumentAsync(CreateScheduleUrlCandidates(scheduleSource));
        var statisticsDoc = await LoadFirstDocumentAsync(CreateStatisticsUrlCandidates(statisticsSource));

        var scheduleText = CleanMultilineText(scheduleDoc.DocumentNode.InnerText);
        var statisticsText = CleanMultilineText(statisticsDoc.DocumentNode.InnerText);

        var league = ExtractLeague(scheduleText, scheduleDoc) ?? ExtractLeague(statisticsText, statisticsDoc);
        var season = ExtractSeason(scheduleText) ?? ExtractSeason(statisticsText);

        var scheduleTable = FindBestTable(scheduleDoc, GetScheduleTableScore);
        var standingsTable =
            FindBestTable(statisticsDoc, table => GetStandingsTableScore(table, null)) ??
            FindBestTable(scheduleDoc, table => GetStandingsTableScore(table, scheduleTable));
        var statisticsTable = FindBestTable(statisticsDoc, table => GetStatisticsTableScore(table, null, standingsTable));

        return new TeamImportData(
            league,
            season,
            SerializeRows(ReadTableRows(standingsTable)),
            SerializeRows(ReadScheduleRows(scheduleTable)),
            SerializeRows(ReadTableRows(statisticsTable)),
            DateTime.Now);
    }

    private async Task<HtmlDocument> LoadFirstDocumentAsync(IEnumerable<Uri> urls)
    {
        Exception? lastException = null;

        foreach (var url in urls.DistinctBy(uri => uri.AbsoluteUri))
        {
            try
            {
                return await LoadDocumentAsync(url);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.Forbidden)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                lastException = ex;
            }
            catch (TaskCanceledException ex)
            {
                lastException = ex;
            }
        }

        throw lastException ?? new InvalidOperationException("Keine passende myTischtennis-URL konnte geladen werden.");
    }

    private static Uri CreateRequiredUri(string value, string fieldName)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) ||
            !SafeUrls.IsMyTischtennis(url))
        {
            throw new InvalidOperationException($"Die hinterlegte {fieldName} ist ungültig.");
        }

        return url;
    }

    private static Uri? TryCreateOptionalUri(string? value, string fieldName = "myTischtennis-Statistik-URL")
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return CreateRequiredUri(value, fieldName);
    }

    private async Task<HtmlDocument> LoadDocumentAsync(Uri url)
    {
        var html = cache is null ? await FetchAsync(url) : await cache.GetAsync(url, () => FetchAsync(url));
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        return doc;
    }

    private async Task<string> FetchAsync(Uri url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("TT_Website/1.0");

        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync();
    }

    private static IEnumerable<Uri> CreateScheduleUrlCandidates(Uri source)
    {
        yield return ReplaceUrlPart(source, "spielerbilanzen", "spielplan");
        yield return ReplaceUrlPart(source, "spieler-bilanzen", "spielplan");
        yield return ReplaceUrlPart(source, "bilanzen", "spielplan");
        yield return ReplaceUrlPart(source, "tabelle", "spielplan");
        yield return ReplaceUrlPart(source, "tabelle", "begegnungen");
        yield return source;
    }

    private static IEnumerable<Uri> CreateStatisticsUrlCandidates(Uri source)
    {
        yield return ReplaceUrlPart(source, "spielplan", "spielerbilanzen");
        yield return ReplaceUrlPart(source, "spielplan", "spieler-bilanzen");
        yield return ReplaceUrlPart(source, "spielplan", "bilanzen");
        yield return ReplaceUrlPart(source, "tabelle", "spielerbilanzen");
        yield return ReplaceUrlPart(source, "tabelle", "spieler-bilanzen");
        yield return ReplaceUrlPart(source, "tabelle", "bilanzen");
        yield return ReplaceUrlPart(source, "tabelle", "mannschaftsbilanzen");
        yield return source;
    }

    private static Uri ReplaceUrlPart(Uri source, string oldValue, string newValue)
    {
        var url = source.AbsoluteUri;

        if (!url.Contains(oldValue, StringComparison.OrdinalIgnoreCase))
            return source;

        var replacedUrl = Regex.Replace(
            url,
            Regex.Escape(oldValue),
            newValue,
            RegexOptions.IgnoreCase);

        return new Uri(replacedUrl);
    }

    private static string? ExtractLeague(string text, HtmlDocument doc)
    {
        var heading = doc.DocumentNode
            .SelectNodes("//h1|//h2|//h3|//*[contains(@class,'headline') or contains(@class,'title')]")
            ?.Select(node => CleanInlineText(node.InnerText))
            .FirstOrDefault(IsLeagueLine);

        if (!string.IsNullOrWhiteSpace(heading))
            return heading;

        var detailedLeagueMatch = Regex.Match(
            text,
            @"(?:Erwachsene|Damen|Herren|Jugend|Jungen|Mädchen|Senioren)[^()\n]{0,160}(?:Liga|Klasse|Bezirks|Kreis|Verbandsliga|Landesliga|Oberliga)[^()\n]{0,160}\([^)]+\)");

        if (detailedLeagueMatch.Success)
            return CleanInlineText(detailedLeagueMatch.Value);

        return text
            .Split('\n')
            .Select(CleanInlineText)
            .Where(IsLeagueLine)
            .OrderBy(line => line.Length)
            .FirstOrDefault();
    }

    private static string? ExtractSeason(string text)
    {
        var seasonMatch = Regex.Match(text, @"\b20\d{2}\s*/\s*(?:20)?\d{2}\b");

        if (seasonMatch.Success)
            return seasonMatch.Value.Replace(" ", "");

        var shortSeasonMatch = Regex.Match(text, @"\b\d{2}\s*/\s*\d{2}\b");

        if (shortSeasonMatch.Success)
            return shortSeasonMatch.Value.Replace(" ", "");

        var yearMatch = Regex.Match(text, @"\b20\d{2}\b");

        return yearMatch.Success ? yearMatch.Value : null;
    }

    private static bool IsLeagueLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.Length > 220)
            return false;

        var leagueKeywords = new[]
        {
            "Liga",
            "Klasse",
            "Bezirks",
            "Kreis",
            "Verbandsliga",
            "Landesliga",
            "Oberliga"
        };

        return leagueKeywords.Any(keyword =>
            line.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static HtmlNode? FindBestTable(HtmlDocument doc, Func<HtmlNode, int> scoreSelector)
    {
        var tables = doc.DocumentNode.SelectNodes("//table");

        if (tables is null || tables.Count == 0)
            return null;

        return tables
            .Select(table => new
            {
                Table = table,
                Score = scoreSelector(table)
            })
            .Where(result => result.Score > 0)
            .OrderByDescending(result => result.Score)
            .Select(result => result.Table)
            .FirstOrDefault();
    }

    private static int GetScheduleTableScore(HtmlNode table)
    {
        var text = CleanInlineText(table.InnerText);
        var score = 0;

        foreach (var keyword in new[] { "Datum", "Zeit", "Heimmannschaft", "Gastmannschaft", "Spiele" })
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                score += 8;
        }

        if (score == 0)
            return 0;

        if (text.Contains("Bilanz", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Einsätze", StringComparison.OrdinalIgnoreCase))
        {
            score -= 20;
        }

        return score;
    }

    private static int GetStandingsTableScore(HtmlNode table, HtmlNode? scheduleTable)
    {
        if (scheduleTable is not null && ReferenceEquals(table, scheduleTable))
            return 0;

        var text = CleanInlineText(table.InnerText);

        if (text.Contains("Heimmannschaft", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Gastmannschaft", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Datum", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (!text.Contains("Mannschaft", StringComparison.OrdinalIgnoreCase))
            return 0;

        var score = 0;

        foreach (var keyword in new[] { "Begegnungen", "Punkte", "Spiele", "Sätze", "Platz", "Rang", "Tabellenplatz" })
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                score += 5;
        }

        if (score == 0)
            return 0;

        if (text.Contains("Spieler", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Bilanz", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Einsätze", StringComparison.OrdinalIgnoreCase))
        {
            score -= 20;
        }

        var rowCount = table.SelectNodes(".//tr")?.Count ?? 0;
        score += Math.Min(rowCount, 15);

        return score;
    }

    private static int GetStatisticsTableScore(HtmlNode table, HtmlNode? scheduleTable, HtmlNode? standingsTable)
    {
        if (scheduleTable is not null && ReferenceEquals(table, scheduleTable))
            return 0;

        if (standingsTable is not null && ReferenceEquals(table, standingsTable))
            return 0;

        var text = CleanInlineText(table.InnerText);
        var score = 0;

        foreach (var keyword in new[] { "Spieler", "Bilanz", "Einzel", "Doppel", "Einsätze", "Gesamt" })
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                score += 6;
        }

        if (score == 0)
            return 0;

        var rowCount = table.SelectNodes(".//tr")?.Count ?? 0;
        score += Math.Min(rowCount, 20);

        return score;
    }

    private static int GetRankingTableScore(HtmlNode table)
    {
        var text = CleanInlineText(table.InnerText);
        var score = 0;

        foreach (var keyword in new[] { "Position", "Rang", "Platz", "Nachname", "Vorname", "Spieler", "Name", "Punkte", "TTR" })
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                score += 6;
        }

        if (score == 0)
            return 0;

        if (text.Contains("Mannschaft", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Heimmannschaft", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Gastmannschaft", StringComparison.OrdinalIgnoreCase))
        {
            score -= 20;
        }

        var rowCount = table.SelectNodes(".//tr")?.Count ?? 0;
        score += Math.Min(rowCount, 40);

        return score;
    }

    private static List<List<string>> NormalizeRankingRows(List<List<string>> rows)
    {
        var result = new List<List<string>>
        {
            new() { "Position", "Nachname", "Vorname", "Punkte" }
        };

        if (rows.Count == 0)
            return [];

        var header = rows.FirstOrDefault(row => row.Any(cell => IsRankingHeaderCell(cell))) ?? [];
        var dataRows = ReferenceEquals(header, rows.FirstOrDefault()) || header.Count > 0
            ? rows.SkipWhile(row => !ReferenceEquals(row, header)).Skip(1)
            : rows;

        var positionIndex = FindHeaderIndex(header, "position", "rang", "platz");
        var lastNameIndex = FindHeaderIndex(header, "nachname");
        var firstNameIndex = FindHeaderIndex(header, "vorname");
        var nameIndex = FindHeaderIndex(header, "spieler", "name");
        var pointsIndex = FindHeaderIndex(header, "punkte", "ttr");
        var hasGenderColumn = header.Any(cell =>
            cell.Contains("geschlecht", StringComparison.OrdinalIgnoreCase) ||
            cell.Equals("m/w", StringComparison.OrdinalIgnoreCase) ||
            cell.Equals("mw", StringComparison.OrdinalIgnoreCase));

        foreach (var row in dataRows)
        {
            var normalizedRow = hasGenderColumn
                ? row
                : row.Where(cell => !IsGenderMarker(cell)).ToList();

            var position = GetIndexedCell(normalizedRow, positionIndex);
            var points = GetIndexedCell(normalizedRow, pointsIndex);
            var lastName = GetIndexedCell(normalizedRow, lastNameIndex);
            var firstName = GetIndexedCell(normalizedRow, firstNameIndex);

            if (string.IsNullOrWhiteSpace(position))
                position = normalizedRow.FirstOrDefault(cell => Regex.IsMatch(cell, @"^\d+\.?$")) ?? "";

            if (string.IsNullOrWhiteSpace(points))
                points = normalizedRow.LastOrDefault(cell => Regex.IsMatch(cell, @"\b\d{3,4}\b")) ?? "";

            if (string.IsNullOrWhiteSpace(lastName) && string.IsNullOrWhiteSpace(firstName))
            {
                var fullName = GetIndexedCell(normalizedRow, nameIndex);

                if (string.IsNullOrWhiteSpace(fullName))
                {
                    fullName = normalizedRow.FirstOrDefault(cell =>
                        cell.Any(char.IsLetter) &&
                        !cell.Contains("TSV", StringComparison.OrdinalIgnoreCase) &&
                        !IsRankingHeaderCell(cell)) ?? "";
                }

                (lastName, firstName) = SplitPlayerName(fullName);
            }

            firstName = RemoveGenderPrefix(firstName);
            lastName = RemoveGenderPrefix(lastName);
            position = position.TrimEnd('.');
            points = Regex.Match(points, @"\d{3,4}").Value;

            if (string.IsNullOrWhiteSpace(position) ||
                string.IsNullOrWhiteSpace(lastName) ||
                string.IsNullOrWhiteSpace(points))
            {
                continue;
            }

            result.Add(new List<string>
            {
                position,
                lastName,
                firstName,
                points
            });
        }

        return result.Count == 1 ? [] : result;
    }

    private static int FindHeaderIndex(List<string> header, params string[] names)
    {
        for (var index = 0; index < header.Count; index++)
        {
            if (names.Any(name => header[index].Contains(name, StringComparison.OrdinalIgnoreCase)))
                return index;
        }

        return -1;
    }

    private static string GetIndexedCell(List<string> row, int index)
    {
        return index >= 0 && index < row.Count ? row[index] : "";
    }

    private static bool IsRankingHeaderCell(string value)
    {
        return value.Contains("Position", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Rang", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Platz", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Nachname", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Vorname", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("Punkte", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("TTR", StringComparison.OrdinalIgnoreCase);
    }

    private static (string LastName, string FirstName) SplitPlayerName(string value)
    {
        var name = RemoveGenderPrefix(CleanInlineText(value));

        if (string.IsNullOrWhiteSpace(name))
            return ("", "");

        if (name.Contains(','))
        {
            var parts = name.Split(',', 2, StringSplitOptions.TrimEntries);
            return (parts[0], parts.Length > 1 ? parts[1] : "");
        }

        var nameParts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (nameParts.Length == 1)
            return (nameParts[0], "");

        return (nameParts[^1], string.Join(" ", nameParts.Take(nameParts.Length - 1)));
    }

    private static string RemoveGenderPrefix(string value)
    {
        var cleanedValue = value.Trim();
        cleanedValue = Regex.Replace(cleanedValue, @"^(?:m|w)\.?\s+", "", RegexOptions.IgnoreCase);
        cleanedValue = Regex.Replace(cleanedValue, @"^[mw]\.?(?=\p{Lu})", "");
        return IsGenderMarker(cleanedValue) ? "" : cleanedValue;
    }

    private static bool IsGenderMarker(string value)
    {
        return Regex.IsMatch(value.Trim(), @"^(?:m|w)\.?$", RegexOptions.IgnoreCase);
    }

    private static List<List<string>> ReadTableRows(HtmlNode? table)
    {
        if (table is null)
            return new List<List<string>>();

        var rows = table.SelectNodes(".//tr");

        if (rows is null || rows.Count == 0)
            return new List<List<string>>();

        var result = new List<List<string>>();

        foreach (var row in rows)
        {
            var cells = row.SelectNodes(".//th|.//td");

            if (cells is null)
                continue;

            var values = cells
                .Select(c => CleanInlineText(c.InnerText))
                .ToList();

            TrimTrailingEmptyCells(values);

            if (values.Any(value => !string.IsNullOrWhiteSpace(value)))
                result.Add(values);
        }

        return result;
    }

    private static List<List<string>> ReadScheduleRows(HtmlNode? table)
    {
        var rows = ReadTableRows(table);

        if (rows.Count == 0)
            return new List<List<string>>();

        var result = new List<List<string>>
        {
            new() { "Datum", "Zeit", "Heim", "Gast", "Ergebnis" }
        };

        foreach (var row in rows.Skip(1))
        {
            var date = GetValue(row, 0);
            var time = ExtractTime(GetValue(row, 1));
            var resultIndex = row.FindLastIndex(IsResult);

            if (resultIndex < 3)
                continue;

            var gameResult = row[resultIndex];
            var guestTeam = row[resultIndex - 1];
            var homeTeam = row[resultIndex - 2];

            if (string.IsNullOrWhiteSpace(date) ||
                string.IsNullOrWhiteSpace(homeTeam) ||
                string.IsNullOrWhiteSpace(guestTeam))
            {
                continue;
            }

            result.Add(new List<string> { date, time, homeTeam, guestTeam, gameResult });
        }

        return result.Count == 1 ? new List<List<string>>() : result;
    }

    private static string SerializeRows(List<List<string>> rows)
    {
        return JsonSerializer.Serialize(rows, JsonOptions);
    }

    private static string GetValue(List<string> values, int index)
    {
        return index < values.Count ? values[index] : "";
    }

    private static bool IsResult(string value)
    {
        return Regex.IsMatch(value, @"^\d+\s*:\s*\d+$");
    }

    private static string ExtractTime(string value)
    {
        var match = Regex.Match(value, @"\d{1,2}:\d{2}");

        return match.Success ? match.Value : CleanInlineText(value);
    }

    private static void TrimTrailingEmptyCells(List<string> values)
    {
        for (var index = values.Count - 1; index >= 0; index--)
        {
            if (!string.IsNullOrWhiteSpace(values[index]))
                break;

            values.RemoveAt(index);
        }
    }

    private static string CleanMultilineText(string text)
    {
        return string.Join(
            "\n",
            HtmlEntity.DeEntitize(text)
                .Split('\n')
                .Select(CleanInlineText)
                .Where(line => !string.IsNullOrWhiteSpace(line)));
    }

    private static string CleanInlineText(string text)
    {
        var decodedText = HtmlEntity.DeEntitize(text);

        return string.Join(
            " ",
            decodedText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
