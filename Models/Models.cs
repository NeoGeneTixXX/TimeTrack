using System;
using System.Collections.Generic;

namespace TimeTrack.Models
{
    public enum ThemeMode { System, Light, Dark }

    /// <summary>Feste Pause, die automatisch von der erfassten Zeit abgezogen wird.</summary>
    public class BreakWindow
    {
        public TimeSpan Start { get; set; }
        public TimeSpan End { get; set; }

        public override string ToString() => $"{Start:hh\\:mm}-{End:hh\\:mm}";
    }

    /// <summary>Regelmäßiger Termin: zu Beginn wird automatisch darauf gewechselt, am Ende zurück.</summary>
    public class Meeting
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public bool Enabled { get; set; } = true;
        public string Comment { get; set; } = "";
        public string Activity { get; set; } = "";
        public TimeSpan Start { get; set; }
        public TimeSpan End { get; set; }
        /// <summary>DayOfWeek-Werte (0 = Sonntag).</summary>
        public List<int> Days { get; set; } = new() { 1, 2, 3, 4, 5 };

        public string Display => string.IsNullOrWhiteSpace(Comment) ? TaskItem.ShortActivity(Activity) : Comment;

        public Meeting Clone()
        {
            var c = (Meeting)MemberwiseClone();
            c.Days = new List<int>(Days);
            return c;
        }
    }

    /// <summary>Laufender automatischer Wechsel auf einen Termin – merkt sich, wohin es danach zurückgeht.</summary>
    public class MeetingSwitch
    {
        public Guid EntryId { get; set; }
        public string Comment { get; set; } = "";
        public string Activity { get; set; } = "";
        public DateTime Until { get; set; }
        public string ReturnComment { get; set; } = "";
        public string ReturnActivity { get; set; } = "";

        public string ReturnDisplay => string.IsNullOrWhiteSpace(ReturnComment) ? TaskItem.ShortActivity(ReturnActivity) : ReturnComment;
    }

    public class AppSettings
    {
        public int ReminderMinutes { get; set; } = 15;
        public bool ReminderSound { get; set; } = true;
        public TimeSpan WorkStart { get; set; } = new TimeSpan(7, 0, 0);
        public TimeSpan WorkEnd { get; set; } = new TimeSpan(17, 0, 0);
        /// <summary>Arbeitstage, DayOfWeek-Werte (0 = Sonntag).</summary>
        public List<int> WorkDays { get; set; } = new() { 1, 2, 3, 4, 5 };
        public double DailyTargetHours { get; set; } = 8;
        public double WeeklyTargetHours { get; set; } = 40;
        /// <summary>Rundung der Wochenstunden beim Export (h).</summary>
        public double RoundingHours { get; set; } = 0.25;
        /// <summary>Pausen, die jeden Tag automatisch abgezogen werden.</summary>
        public List<BreakWindow> Breaks { get; set; } = new()
        {
            new() { Start = new TimeSpan(9, 0, 0), End = new TimeSpan(9, 15, 0) },
            new() { Start = new TimeSpan(12, 0, 0), End = new TimeSpan(12, 30, 0) },
        };
        /// <summary>Regelmäßige Termine mit automatischem Hin- und Zurückwechseln.</summary>
        public List<Meeting> Meetings { get; set; } = new();
        public ThemeMode Theme { get; set; } = ThemeMode.System;
        public bool Autostart { get; set; } = true;
        /// <summary>Popup bleibt offen und im Vordergrund (schließt nicht bei Fokusverlust).</summary>
        public bool AlwaysOnTop { get; set; }
        /// <summary>Deckkraft des angehefteten Popups ohne Fokus (0,4–1); mit Maus darüber wieder voll sichtbar.</summary>
        public double FlyoutOpacity { get; set; } = 1;
        /// <summary>Mit Strg verschobenes Popup: linke Kante und Unterkante (DIP); null = unten rechts am Tray.</summary>
        public double? FlyoutLeft { get; set; }
        public double? FlyoutBottom { get; set; }
        public AppColors Colors { get; set; } = new();
        /// <summary>Tätigkeiten, bei denen der Kommentar eine Projekt- oder Mietvertragsnummer enthalten muss.</summary>
        public List<string> NumberRequired { get; set; } = new() { "01 Tagesgeschäft - Projektkonstruktion" };
    }

    /// <summary>Eigene Farben als #RRGGBB; null = Standardfarbe des Designs.</summary>
    public class AppColors
    {
        /// <summary>Buttons, Timer-Karte, Fortschritt.</summary>
        public string? Accent { get; set; }
        /// <summary>Statuspunkt „läuft“ (auch im Tray).</summary>
        public string? Running { get; set; }
        /// <summary>„Noch nicht gestartet“-Karte und oranger Tray-Punkt.</summary>
        public string? Warning { get; set; }

        public AppColors Clone() => (AppColors)MemberwiseClone();
    }

    /// <summary>Ein Auftrag / eine Aufgabe = Kommentar + Tätigkeit (wie eine Zeile in der Kapa-Planung).</summary>
    public class TaskItem
    {
        public string Comment { get; set; } = "";
        public string Activity { get; set; } = "";
        public DateTime LastUsed { get; set; }

        public bool Matches(string comment, string activity) =>
            string.Equals(Comment.Trim(), comment.Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Activity, activity, StringComparison.Ordinal);

        public string Display => string.IsNullOrWhiteSpace(Comment) ? ShortActivity(Activity) : Comment;

        public static string ShortActivity(string activity)
        {
            // "01 Tagesgeschäft - Projektkonstruktion" -> "01 Projektkonstruktion"
            if (string.IsNullOrWhiteSpace(activity)) return "";
            var dash = activity.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0 && activity.Length > 3 && char.IsDigit(activity[0]))
                return activity.Substring(0, 2) + " " + activity.Substring(dash + 3);
            return activity;
        }
    }

    public class TimeEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Comment { get; set; } = "";
        public string Activity { get; set; } = "";
        public DateTime Start { get; set; }
        /// <summary>null = Timer läuft.</summary>
        public DateTime? End { get; set; }

        public bool IsRunning => End == null;
        public TimeSpan Duration => (End ?? DateTime.Now) - Start;
    }

    public class AppData
    {
        public int Version { get; set; } = 1;
        public AppSettings Settings { get; set; } = new();
        public List<string> Activities { get; set; } = new();
        public List<TaskItem> Tasks { get; set; } = new();
        public List<TimeEntry> Entries { get; set; } = new();
        /// <summary>Wann der PC zuletzt benutzt wurde (Vorschlag für den Feierabend, wenn der Timer über Nacht lief).</summary>
        public DateTime LastActive { get; set; }
        /// <summary>Zeitpunkt des letzten Feierabends (danach keine Erinnerungen mehr an diesem Tag).</summary>
        public DateTime? DayClosedAt { get; set; }
        /// <summary>Zuletzt gelaufene Aufgabe (für "Fortsetzen").</summary>
        public TaskItem? LastTask { get; set; }
        /// <summary>Automatisch gestarteter Termin, der gerade läuft (für das Zurückwechseln).</summary>
        public MeetingSwitch? ActiveMeeting { get; set; }
        /// <summary>An welchem Tag ein Termin zuletzt behandelt wurde (pro Tag nur einmal).</summary>
        public Dictionary<Guid, DateTime> MeetingsDone { get; set; } = new();

        public static List<string> DefaultActivities() => new()
        {
            "01 Tagesgeschäft - Projektkonstruktion",
            "02 Tagesgeschäft - Produktionsunterstützung",
            "07 Unterstützung - technisches Büro",
            "08 Unterstützung - Vertrieb",
            "09 Unterstützung - Mietwerke",
            "11 Unterstützung - Fertigungsprozesse",
            "17 Entwicklung - Betriebsmittel",
            "18 Entwicklung - neue Containertypen",
            "19 Entwicklung - Schraubcontainer",
            "23 PDM / CAD / ERP - System / Projekt",
            "26 Systemausfall - PDM / CAD / ERP",
            "27 Schulung",
            "28 Einarbeitung / Ausbildung / Praktikum",
            "29 Intern - Besprechung",
            "30 allgemeine Büro- / Verwaltungstätigkeit",
        };
    }
}
