using System.ComponentModel.DataAnnotations;

namespace TT_Website.Models;

public class CalendarEvent
{
    public int Id { get; set; }

    [Required, MaxLength(160)]
    public string Title { get; set; } = "";

    [Required, MaxLength(2000)]
    public string Description { get; set; } = "";

    public DateTime EventDate { get; set; }

    [MaxLength(80)]
    public string? CalendarName { get; set; }
    public string? ImportId { get; set; }
    public bool IsAllDay { get; set; }

    public string DisplayTitle => CalendarName is null ? Title : $"{CalendarName} · {Title}";
    public string DisplayTime => IsAllDay ? "Ganztägig" : EventDate.ToString("HH:mm") + " Uhr";

    [MaxLength(500)]
    public string? ImagePath { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
