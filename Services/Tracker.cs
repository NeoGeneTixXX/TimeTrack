using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using TimeTrack.Models;

namespace TimeTrack.Services
{
    /// <summary>Gesamtstunden einer Projekt-/Mietvertragsnummer ("" = Einträge ohne Nummer).</summary>
    public record ProjectSummary(string Number, List<string> Comments, List<string> Activities,
                                 double Hours, double WeekHours, DateTime First, DateTime Last, bool IsRunning);

    /// <summary>
    /// Hält alle Daten, speichert sie als JSON und steuert den (einzigen) laufenden Timer.
    /// Regel: Ab dem ersten Start am Tag läuft immer etwas, bis Feierabend gemacht wird – keine Lücken.
    /// </summary>
    public class Tracker
    {
        /// <summary>Testmodus: TIMETRACK_DATA zeigt auf einen eigenen Datenordner (echte Daten bleiben unberührt).</summary>
        public static string? TestDataDir { get; } = Environment.GetEnvironmentVariable("TIMETRACK_DATA");

        public static string DataDir { get; } = TestDataDir ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimeTrack");
        static string DataFile => Path.Combine(DataDir, "data.json");

        static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

        /// <summary>Einträge, deren Grenzen so dicht beieinander liegen, gelten als lückenlos.</summary>
        static readonly TimeSpan Touch = TimeSpan.FromSeconds(90);

        /// <summary>Der "Arbeitstag" wechselt um 4 Uhr – wer nach Mitternacht noch arbeitet, ist noch im Vortag.</summary>
        static readonly TimeSpan DayBoundary = TimeSpan.FromHours(4);

        public AppData Data { get; private set; } = new();
        public AppSettings Settings => Data.Settings;

        /// <summary>Name für die Kapa-Planung, fest aus der Windows-Anmeldung ("vorname.nachname" → "Nachname").</summary>
        public static string UserName { get; } = NameFromLogin(Environment.UserName);

        /// <summary>Wird nach jeder Änderung ausgelöst (Start/Feierabend/Bearbeiten/Einstellungen).</summary>
        public event Action? Changed;

        /// <summary>Seit wann kein Timer mehr läuft (für die Erinnerung).</summary>
        public DateTime IdleSince { get; set; } = DateTime.Now;

        public TimeEntry? Running => Data.Entries.LastOrDefault(e => e.IsRunning);

        public static string NameFromLogin(string login)
        {
            var part = login.Split('.', '_', ' ').LastOrDefault(p => p.Length > 0) ?? login;
            return part.Length == 0 ? login : char.ToUpper(part[0], CultureInfo.CurrentCulture) + part.Substring(1);
        }

        // ---------- Laden / Speichern ----------

        public void Load()
        {
            Directory.CreateDirectory(DataDir);
            if (File.Exists(DataFile))
            {
                try
                {
                    Data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(DataFile), JsonOpts) ?? new AppData();
                }
                catch (Exception)
                {
                    // Defekte Datei nicht überschreiben, sondern beiseitelegen
                    File.Copy(DataFile, DataFile + ".defekt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                    Data = new AppData();
                }
            }
            else
            {
                Data = new AppData
                {
                    Activities = AppData.DefaultActivities(),
                    Tasks = new List<TaskItem>
                    {
                        new() { Comment = "", Activity = "19 Entwicklung - Schraubcontainer", LastUsed = DateTime.Now.AddMinutes(-3) },
                        new() { Comment = "Daily / Weekly", Activity = "29 Intern - Besprechung", LastUsed = DateTime.Now.AddMinutes(-4) },
                    },
                };
            }
            if (Data.Activities.Count == 0) Data.Activities = AppData.DefaultActivities();
            Settings.Breaks ??= new List<BreakWindow>();
            Settings.Meetings ??= new List<Meeting>();
            Data.MeetingsDone ??= new Dictionary<Guid, DateTime>();

            // Mehrere laufende Einträge (sollte nie passieren) bereinigen
            var running = Data.Entries.Where(e => e.IsRunning).OrderBy(e => e.Start).ToList();
            foreach (var e in running.Take(running.Count - 1)) e.End = e.Start;
            SortEntries();
        }

        public void Save()
        {
            Directory.CreateDirectory(DataDir);
            var tmp = DataFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Data, JsonOpts));
            if (File.Exists(DataFile))
                File.Replace(tmp, DataFile, DataFile + ".bak", true);
            else
                File.Move(tmp, DataFile);
        }

        /// <summary>Regelmäßig aufgerufen; merkt sich, wann der PC zuletzt benutzt wurde.</summary>
        public void Heartbeat(bool userActive)
        {
            if (userActive) Data.LastActive = DateTime.Now;
            Save();
        }

        public void NotifyChanged()
        {
            SortEntries();
            Save();
            Changed?.Invoke();
        }

        void SortEntries() => Data.Entries.Sort((a, b) => a.Start.CompareTo(b.Start));

        // ---------- Arbeitstag ----------

        /// <summary>Beginn des Arbeitstags, zu dem der Zeitpunkt gehört (4 Uhr).</summary>
        public static DateTime DayStartOf(DateTime t) =>
            t.TimeOfDay >= DayBoundary ? t.Date + DayBoundary : t.Date.AddDays(-1) + DayBoundary;

        /// <summary>Timer läuft noch von einem früheren Tag – erst Feierabend für diesen Tag erfragen.</summary>
        public bool NeedsDayClose => Running is { } r && r.Start < DayStartOf(DateTime.Now);

        public bool IsDayClosed(DateTime now) =>
            Running == null && Data.DayClosedAt is { } c && c >= DayStartOf(now);

        public bool IsWorkTime(DateTime now)
        {
            if (!Settings.WorkDays.Contains((int)now.DayOfWeek)) return false;
            return now.TimeOfDay >= Settings.WorkStart && now.TimeOfDay < Settings.WorkEnd;
        }

        public BreakWindow? CurrentBreak(DateTime now) =>
            Settings.Breaks.FirstOrDefault(b => now.TimeOfDay >= b.Start && now.TimeOfDay < b.End);

        // ---------- Timer ----------

        /// <summary>Startet einen Auftrag; ein laufender wird nahtlos beendet.</summary>
        public void Start(string comment, string activity)
        {
            if (NeedsDayClose) return; // erst den Vortag abschließen
            comment = (comment ?? "").Trim();
            var now = DateTime.Now;
            var current = Running;
            if (current != null)
            {
                if (current.Comment == comment && current.Activity == activity) return;
                if (now - current.Start < TimeSpan.FromSeconds(30))
                {
                    // Verklickt: einfach umbenennen statt eine Mini-Buchung zu erzeugen
                    current.Comment = comment;
                    current.Activity = activity;
                    Remember(comment, activity, now);
                    NotifyChanged();
                    return;
                }
            }
            SwitchAt(comment, activity, now);
            NotifyChanged();
        }

        /// <summary>Beendet den laufenden Eintrag zum Zeitpunkt und startet nahtlos einen neuen.</summary>
        TimeEntry SwitchAt(string comment, string activity, DateTime at)
        {
            if (Running is { } current) current.End = at;
            var entry = new TimeEntry { Comment = comment, Activity = activity, Start = at };
            Data.Entries.Add(entry);
            Data.DayClosedAt = null;
            Remember(comment, activity, at);
            return entry;
        }

        public void Resume()
        {
            var t = Data.LastTask;
            if (t != null && !string.IsNullOrEmpty(t.Activity)) Start(t.Comment, t.Activity);
        }

        // ---------- Pflicht-Nummer ----------

        /// <summary>Projekt- (26-12345) oder Mietvertragsnummer (MV-012345): mindestens 4 Ziffern am Stück.</summary>
        static readonly Regex ProjectNumber = new(@"\d{4,}");

        /// <summary>Fehlermeldung, wenn die Tätigkeit eine Nummer im Kommentar verlangt und keine drinsteht; sonst null.</summary>
        public static string? CommentError(string? comment, string? activity, IEnumerable<string> numberRequired) =>
            activity != null && numberRequired.Contains(activity) && !ProjectNumber.IsMatch(comment ?? "")
                ? $"Bei „{TaskItem.ShortActivity(activity)}“ bitte die Projekt- oder Mietvertragsnummer in den Kommentar schreiben (z. B. 26-12345 oder MV-012345)."
                : null;

        public string? CommentError(string? comment, string? activity) => CommentError(comment, activity, Settings.NumberRequired);

        /// <summary>Feierabend: laufenden Timer zum angegebenen Zeitpunkt beenden.</summary>
        public void EndDay(DateTime? at = null)
        {
            var current = Running;
            if (current == null) return;
            var end = at ?? DateTime.Now;
            if (end < current.Start) end = current.Start;
            current.End = end;
            Data.LastTask = new TaskItem { Comment = current.Comment, Activity = current.Activity, LastUsed = end };
            if (current.Duration < TimeSpan.FromSeconds(30)) Data.Entries.Remove(current);
            Data.DayClosedAt = end;
            IdleSince = DateTime.Now;
            NotifyChanged();
        }

        /// <summary>Feierabend zurücknehmen: der letzte Eintrag läuft einfach weiter.</summary>
        public bool CanUndoEndDay =>
            Running == null && Data.DayClosedAt is { } c && c >= DayStartOf(DateTime.Now) &&
            Data.Entries.LastOrDefault() is { End: { } e } && Math.Abs((e - c).TotalSeconds) < 2;

        public void UndoEndDay()
        {
            if (!CanUndoEndDay) return;
            Data.Entries.Last().End = null;
            Data.DayClosedAt = null;
            NotifyChanged();
        }

        void Remember(string comment, string activity, DateTime when)
        {
            var t = Data.Tasks.FirstOrDefault(x => x.Matches(comment, activity));
            if (t == null) Data.Tasks.Add(t = new TaskItem { Comment = comment, Activity = activity });
            t.LastUsed = when;
            Data.LastTask = new TaskItem { Comment = comment, Activity = activity, LastUsed = when };
        }

        public void RememberTask(string comment, string activity)
        {
            if (!Data.Tasks.Any(x => x.Matches(comment, activity)))
                Data.Tasks.Add(new TaskItem { Comment = comment, Activity = activity, LastUsed = DateTime.Now.AddDays(-1) });
        }

        public void RemoveTask(TaskItem task)
        {
            Data.Tasks.RemoveAll(x => x.Matches(task.Comment, task.Activity));
            NotifyChanged();
        }

        public IEnumerable<TaskItem> RecentTasks(string? filter, int max)
        {
            IEnumerable<TaskItem> q = Data.Tasks.OrderByDescending(t => t.LastUsed);
            if (!string.IsNullOrWhiteSpace(filter))
            {
                var f = filter.Trim();
                q = q.Where(t => t.Comment.Contains(f, StringComparison.OrdinalIgnoreCase) ||
                                 t.Activity.Contains(f, StringComparison.OrdinalIgnoreCase));
            }
            return q.Take(max);
        }

        // ---------- Regelmäßige Termine ----------

        /// <summary>Der automatisch gestartete Termin, falls er noch läuft (nicht manuell gewechselt, kein Feierabend).</summary>
        public MeetingSwitch? CurrentMeeting =>
            Data.ActiveMeeting is { } am && Running is { } r && r.Id == am.EntryId && r.Comment == am.Comment && r.Activity == am.Activity
                ? am : null;

        /// <summary>Termin, der laut Plan gerade läuft und heute noch nicht behandelt wurde.</summary>
        Meeting? DueMeeting(DateTime now) =>
            Settings.Meetings.Where(m => m.Enabled && m.Days.Contains((int)now.DayOfWeek) &&
                                         now.TimeOfDay >= m.Start && now.TimeOfDay < m.End &&
                                         !(Data.MeetingsDone.TryGetValue(m.Id, out var d) && d == now.Date))
                             .OrderBy(m => m.Start).FirstOrDefault();

        /// <summary>
        /// Regelmäßig aufgerufen: wechselt zu Beginn eines Termins auf ihn (nur wenn schon ein Timer läuft) und am Ende zurück.
        /// Gebucht wird zu den geplanten Zeiten, auch rückwirkend nach Standby. Gibt den gerade gestarteten Termin zurück.
        /// </summary>
        public Meeting? CheckMeetings(DateTime now)
        {
            if (NeedsDayClose) return null;
            var due = DueMeeting(now);
            var dueAt = due == null ? DateTime.MaxValue : now.Date + due.Start;

            if (Data.ActiveMeeting is { } am)
            {
                if (CurrentMeeting == null)
                {
                    Data.ActiveMeeting = null; // manuell gewechselt oder Feierabend → nicht zurückwechseln
                    Save();
                }
                else if (am.Until <= now && am.Until < dueAt)
                {
                    Data.ActiveMeeting = null;
                    SwitchAt(am.ReturnComment, am.ReturnActivity, am.Until);
                    NotifyChanged();
                }
            }
            if (due == null) return null;

            Data.MeetingsDone[due.Id] = now.Date;
            var comment = due.Comment.Trim();
            var current = Running;
            // Kein Timer, schon auf dem Termin, oder seit Terminbeginn bewusst etwas anderes gestartet → nichts tun
            if (current == null || current.Start > dueAt || (current.Comment == comment && current.Activity == due.Activity))
            {
                Save();
                return null;
            }

            // Termine direkt hintereinander: zurück geht es zur Aufgabe vor dem ersten
            var back = CurrentMeeting;
            var entry = SwitchAt(comment, due.Activity, dueAt);
            Data.ActiveMeeting = new MeetingSwitch
            {
                EntryId = entry.Id,
                Comment = comment,
                Activity = due.Activity,
                Until = now.Date + due.End,
                ReturnComment = back?.ReturnComment ?? current.Comment,
                ReturnActivity = back?.ReturnActivity ?? current.Activity,
            };
            NotifyChanged();
            return due;
        }

        /// <summary>„Nicht teilnehmen“: der Termin wird zurückgenommen, die vorherige Aufgabe läuft lückenlos weiter.</summary>
        public void SkipMeeting()
        {
            var am = CurrentMeeting;
            Data.ActiveMeeting = null;
            if (am == null || Running is not { } entry) { NotifyChanged(); return; }
            var prev = Neighbors(entry).Prev;
            if (prev != null && prev.Comment == am.ReturnComment && prev.Activity == am.ReturnActivity)
            {
                Data.Entries.Remove(entry);
                prev.End = null;
            }
            else
            {
                entry.Comment = am.ReturnComment;
                entry.Activity = am.ReturnActivity;
            }
            Remember(am.ReturnComment, am.ReturnActivity, DateTime.Now);
            NotifyChanged();
        }

        /// <summary>Nach dem Speichern der Einstellungen: Termine, die gerade schon laufen, erst ab dem nächsten Mal auslösen.</summary>
        public void SkipMeetingsInProgress(DateTime now)
        {
            foreach (var m in Settings.Meetings.Where(m => now.TimeOfDay >= m.Start && now.TimeOfDay < m.End))
                Data.MeetingsDone[m.Id] = now.Date;
            foreach (var id in Data.MeetingsDone.Keys.Where(id => Settings.Meetings.All(m => m.Id != id)).ToList())
                Data.MeetingsDone.Remove(id);
        }

        // ---------- Lückenloses Bearbeiten ----------

        public (TimeEntry? Prev, TimeEntry? Next) Neighbors(TimeEntry t)
        {
            var prev = Data.Entries.Where(x => x != t && x.End is { } e && (e - t.Start).Duration() <= Touch)
                                   .OrderByDescending(x => x.End).FirstOrDefault();
            TimeEntry? next = null;
            if (t.End is { } te)
                next = Data.Entries.Where(x => x != t && (x.Start - te).Duration() <= Touch)
                                   .OrderBy(x => x.Start).FirstOrDefault();
            return (prev, next);
        }

        /// <summary>Einträge, die von [s, e] komplett überdeckt würden.</summary>
        public List<TimeEntry> Swallowed(TimeEntry? target, DateTime s, DateTime? e)
        {
            var end = e ?? DateTime.MaxValue;
            return Data.Entries.Where(o => o != target && o.Start >= s && (o.End ?? DateTime.Now) <= end).ToList();
        }

        /// <summary>
        /// Prüft, ob ein neuer Eintrag eine Lücke im Arbeitstag erzeugen würde (er muss an den Tag anschließen).
        /// </summary>
        public string? ValidateNew(DateTime s, DateTime e)
        {
            var dayStart = DayStartOf(s);
            var dayEntries = Data.Entries.Where(x => x.Start >= dayStart && x.Start < dayStart.AddDays(1)).ToList();
            if (dayEntries.Count == 0) return null;
            var chainStart = dayEntries.Min(x => x.Start);
            var chainEnd = dayEntries.Max(x => x.End ?? DateTime.Now);
            if (e < chainStart - Touch)
                return $"Zwischen {e:HH:mm} und {chainStart:HH:mm} entstünde eine Lücke. Trag bis {chainStart:HH:mm} ein " +
                       "oder verlängere stattdessen den ersten Eintrag des Tages.";
            if (s > chainEnd + Touch)
                return $"Zwischen {chainEnd:HH:mm} und {s:HH:mm} entstünde eine Lücke. Trag ab {chainEnd:HH:mm} ein " +
                       "oder verlängere stattdessen den letzten Eintrag des Tages.";
            return null;
        }

        /// <summary>
        /// Setzt einen Eintrag auf [s, e] (e = null: läuft). Überlappende Einträge werden gekürzt, geteilt oder entfernt;
        /// wird ein Eintrag verkürzt, übernimmt der Nachbar die frei gewordene Zeit.
        /// </summary>
        public void Place(TimeEntry target, DateTime s, DateTime? e, string comment, string activity, bool isNew)
        {
            var oldS = target.Start;
            var oldE = target.End;
            TimeEntry? prev = null, next = null;
            if (!isNew) (prev, next) = Neighbors(target);
            bool wasClosingEntry = !isNew && oldE is { } oe0 && Data.DayClosedAt is { } dc0 && (oe0 - dc0).Duration() < TimeSpan.FromSeconds(2);

            target.Start = s;
            target.End = e;
            target.Comment = comment.Trim();
            target.Activity = activity;
            if (isNew) Data.Entries.Add(target);

            var end = e ?? DateTime.MaxValue;
            foreach (var o in Data.Entries.Where(x => x != target).ToList())
            {
                var oEnd = o.End ?? DateTime.MaxValue;
                if (oEnd <= s || o.Start >= end) continue;              // keine Überlappung
                if (o.Start >= s && oEnd <= end)                          // komplett überdeckt
                {
                    Data.Entries.Remove(o);
                    if (o == prev) prev = null;
                    if (o == next) next = null;
                    continue;
                }
                if (o.Start < s && oEnd > end)                            // liegt drumherum → teilen
                {
                    Data.Entries.Add(new TimeEntry { Comment = o.Comment, Activity = o.Activity, Start = end, End = o.End });
                    o.End = s;
                    continue;
                }
                if (o.Start < s) o.End = s; else o.Start = end;
            }

            // Verkürzt? Dann bekommt der Nachbar die frei gewordene Zeit
            if (prev != null && s > oldS && prev.End is { } pe && pe < s) prev.End = s;
            if (next != null && e is { } ne && oldE is { } oe && ne < oe && next.Start > ne) next.Start = ne;

            // Feierabend verschoben, oder dem laufenden Eintrag ein Ende gegeben (= Feierabend)?
            if ((wasClosingEntry || (!isNew && oldE == null)) && e is { } newEnd) Data.DayClosedAt = newEnd;

            RememberTask(target.Comment, target.Activity);
            NotifyChanged();
        }

        /// <summary>Eintrag löschen; die Zeit geht an den angegebenen Nachbarn (oder entfällt am Tagesrand).</summary>
        public void Delete(TimeEntry t, TimeEntry? giveTo)
        {
            Data.Entries.Remove(t);
            if (giveTo != null)
            {
                if (giveTo.End is { } ge && (ge - t.Start).Duration() <= Touch)
                    giveTo.End = t.End;   // Vorgänger wird verlängert (läuft ggf. weiter)
                else
                    giveTo.Start = t.Start; // Nachfolger beginnt früher
            }
            else if (t.IsRunning)
            {
                IdleSince = DateTime.Now;
            }
            NotifyChanged();
        }

        /// <summary>Lücken innerhalb eines Tages (z. B. aus älteren Daten), ohne die festen Pausen.</summary>
        public List<(DateTime From, DateTime To)> Gaps(DateTime dayStart)
        {
            var list = new List<(DateTime, DateTime)>();
            var day = Data.Entries.Where(x => x.Start >= dayStart && x.Start < dayStart.AddDays(1)).OrderBy(x => x.Start).ToList();
            for (int i = 0; i + 1 < day.Count; i++)
            {
                if (day[i].End is not { } a) continue;
                var b = day[i + 1].Start;
                if (b - a <= Touch) continue;
                if (b - a - BreakOverlap(a, b) <= Touch) continue; // Lücke ist nur die feste Pause
                list.Add((a, b));
            }
            return list;
        }

        // ---------- Auswertung ----------

        /// <summary>Überschneidung eines Zeitraums mit den festen Pausen.</summary>
        public TimeSpan BreakOverlap(DateTime s, DateTime e)
        {
            var sum = TimeSpan.Zero;
            if (e <= s) return sum;
            for (var d = s.Date; d <= e.Date; d = d.AddDays(1))
                foreach (var b in Settings.Breaks)
                {
                    var bs = d + b.Start;
                    var be = d + b.End;
                    var from = s > bs ? s : bs;
                    var to = e < be ? e : be;
                    if (to > from) sum += to - from;
                }
            return sum;
        }

        /// <summary>Netto-Dauer eines Eintrags im Zeitraum (an den Grenzen abgeschnitten, Pausen abgezogen).</summary>
        public TimeSpan Net(TimeEntry x, DateTime from, DateTime to)
        {
            var s = x.Start < from ? from : x.Start;
            var e = x.End ?? DateTime.Now;
            if (e > to) e = to;
            if (e <= s) return TimeSpan.Zero;
            return e - s - BreakOverlap(s, e);
        }

        public TimeSpan Net(TimeEntry x) => Net(x, DateTime.MinValue, DateTime.MaxValue);

        public TimeSpan Total(DateTime from, DateTime to) =>
            Data.Entries.Aggregate(TimeSpan.Zero, (acc, e) => acc + Net(e, from, to));

        public TimeSpan TaskTotal(TaskItem t, DateTime from, DateTime to) =>
            Data.Entries.Where(e => e.Comment == t.Comment && e.Activity == t.Activity)
                        .Aggregate(TimeSpan.Zero, (acc, e) => acc + Net(e, from, to));

        // ---------- Projektstunden ----------

        /// <summary>Das Wort im Kommentar, das die Projekt-/Mietvertragsnummer enthält (z. B. „26-12345“, „MV-012345“); sonst null.</summary>
        public static string? ProjectKey(string? comment)
        {
            var m = ProjectToken.Match(comment ?? "");
            return m.Success ? m.Value.Trim(".,;:!?()[]{}\"'„“".ToCharArray()).ToUpperInvariant() : null;
        }

        static readonly Regex ProjectToken = new(@"\S*\d{4,}\S*");

        /// <summary>Alle Stunden der Tätigkeiten mit Pflicht-Nummer, über den gesamten Zeitraum je Projektnummer summiert.</summary>
        public List<ProjectSummary> ProjectTotals()
        {
            var (y, w) = IsoWeekOf(DateTime.Now);
            var weekFrom = WeekStart(y, w);
            var weekTo = weekFrom.AddDays(7);
            var required = new HashSet<string>(Settings.NumberRequired);
            return Data.Entries
                .Where(e => required.Contains(e.Activity))
                .GroupBy(e => ProjectKey(e.Comment) ?? "")
                .Select(g => new ProjectSummary(
                    g.Key,
                    g.Select(e => e.Comment.Trim()).Where(c => c.Length > 0)
                     .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList(),
                    g.Select(e => e.Activity).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToList(),
                    g.Sum(e => Net(e).TotalHours),
                    g.Sum(e => Net(e, weekFrom, weekTo).TotalHours),
                    g.Min(e => e.Start),
                    g.Max(e => e.End ?? DateTime.Now),
                    g.Any(e => e.IsRunning)))
                .OrderByDescending(p => p.IsRunning)
                .ThenByDescending(p => p.Last)
                .ToList();
        }

        public static DateTime WeekStart(int isoYear, int week) => ISOWeek.ToDateTime(isoYear, week, DayOfWeek.Monday);

        public static (int Year, int Week) IsoWeekOf(DateTime d) => (ISOWeek.GetYear(d), ISOWeek.GetWeekOfYear(d));
    }
}
