using Ical.Net;
using Ical.Net.DataTypes;
using System.Text.RegularExpressions;
using CalendarEvent = TT_Website.Models.CalendarEvent;

namespace TT_Website.Services;

public static class CalendarImport
{
    public const int MaxFileSize = 2 * 1024 * 1024;
    private static readonly TimeZoneInfo ClubZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClubZone);

    public static List<CalendarEvent> Parse(string name, string text)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80)
            throw new InvalidDataException("Bitte einen Kalendernamen mit höchstens 80 Zeichen eingeben.");
        if (!text.TrimStart().StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)
            || !text.TrimEnd().EndsWith("END:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Die Datei enthält keinen vollständigen ICS-Kalender.");

        try
        {
            var calendar = Calendar.Load(text) ?? throw new InvalidDataException("Kalender konnte nicht gelesen werden.");
            var items = new Dictionary<string, CalendarEvent>();
            var cutoff = Now.Date.AddYears(2);
            var options = new Ical.Net.Evaluation.EvaluationOptions { MaxUnmatchedIncrementsLimit = 2000 };
            // Ical.Net generates random identifiers for exports with missing UIDs.
            var sourceIds = Regex.Matches(text, @"^UID(?:;[^:\r\n]*)?:(.+)", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Select(match => match.Groups[1].Value.Trim()).ToHashSet();
            var overrides = calendar.Events.Where(x => x.RecurrenceIdentifier != null)
                .Select(x => (x.Uid, LocalTime(x.RecurrenceIdentifier!.StartTime))).ToHashSet();
            foreach (var entry in calendar.Events)
            {
                if (string.Equals(entry.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.DtStart is null || string.IsNullOrWhiteSpace(entry.Summary))
                    throw new InvalidDataException("Bei einem Termin fehlt der Beginn oder die Überschrift.");

                var description = string.Join("\n", new[] { entry.Location, entry.Description }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));
                var title = entry.Summary.Trim();
                if (title.Length > 160 || description.Length > 2000)
                    throw new InvalidDataException("Eine Überschrift hat mehr als 160 Zeichen oder eine Beschreibung mehr als 2.000 Zeichen.");

                var recurring = entry.RecurrenceRule is not null || entry.RecurrenceDates.GetAllPeriods().Any();
                foreach (var occurrence in entry.GetOccurrences(null, options))
                {
                    var start = occurrence.Period.StartTime;
                    var date = LocalTime(start);
                    if (recurring && date >= cutoff) break;
                    if (items.Count >= 2000)
                        throw new InvalidDataException("Bitte höchstens 2.000 Termine auf einmal importieren.");
                    if (recurring && overrides.Contains((entry.Uid, date))) continue;
                    var id = entry.Uid is not null && sourceIds.Contains(entry.Uid) ? entry.Uid : $"{title}/{date:O}";
                    if (entry.RecurrenceIdentifier?.StartTime is { } original) id += $"/{LocalTime(original):O}";
                    else if (recurring) id += $"/{date:O}";
                    items[id] = new CalendarEvent
                    {
                        CalendarName = name,
                        ImportId = id,
                        Title = title,
                        Description = description,
                        EventDate = date,
                        IsAllDay = !start.HasTime
                    };
                }
            }
            if (items.Count == 0) throw new InvalidDataException("Die Datei enthält keine importierbaren Termine.");
            return items.Values.ToList();
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("Die ICS-Datei konnte nicht gelesen werden. Bitte Termine und Zeitzonen prüfen.", ex);
        }
    }

    private static DateTime LocalTime(CalDateTime date) =>
        date.IsFloating || !date.HasTime ? date.Value : TimeZoneInfo.ConvertTimeFromUtc(date.AsUtc, ClubZone);
}
