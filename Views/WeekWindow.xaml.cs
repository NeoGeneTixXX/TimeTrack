using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TimeTrack.Models;
using TimeTrack.Services;

namespace TimeTrack.Views
{
    public class EntryRow
    {
        public TimeEntry? Entry { get; init; }
        public string Range { get; init; } = "";
        public string Duration { get; init; } = "";
        public string BreakNote { get; init; } = "";
        public string Title { get; init; } = "";
        public string Activity { get; init; } = "";
        public bool IsRunning { get; init; }
        public bool IsGap { get; init; }
        public DateTime GapFrom { get; init; }
        public DateTime GapTo { get; init; }
    }

    public class DayGroup
    {
        public string Title { get; init; } = "";
        public string Total { get; init; } = "";
        public List<EntryRow> Entries { get; init; } = new();
    }

    public class SummaryRow
    {
        public string Title { get; init; } = "";
        public string Activity { get; init; } = "";
        public string Hours { get; init; } = "";
    }

    public partial class WeekWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        static Tracker T => App.Tracker;
        int _year, _week;
        readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(30) };

        public WeekWindow()
        {
            InitializeComponent();
            (_year, _week) = Tracker.IsoWeekOf(DateTime.Now);
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
            T.Changed += OnChanged;
            Closed += (_, _) => { T.Changed -= OnChanged; _refresh.Stop(); };
            _refresh.Tick += (_, _) => { if (T.Running != null) Refresh(); };
            _refresh.Start();
            Refresh();
        }

        void OnChanged() => Dispatcher.BeginInvoke(Refresh);

        static string Fmt(TimeSpan d) => $"{(int)d.TotalHours}:{d.Minutes:00}";

        void Refresh()
        {
            var from = Tracker.WeekStart(_year, _week);
            var to = from.AddDays(7);
            WeekTitle.Text = $"KW {_week} / {_year}";
            WeekRange.Text = $"{from:dd.MM.} – {to.AddDays(-1):dd.MM.yyyy}";

            var total = T.Total(from, to);
            TotalText.Text = $"{total.TotalHours.ToString("0.0", De)} h";
            TotalSub.Text = $"von {T.Settings.WeeklyTargetHours.ToString("0.##", De)} h · {Tracker.UserName} · Pausen abgezogen";

            // Einträge nach Tagen, Lücken dazwischen markieren
            var days = new List<DayGroup>();
            for (var day = from; day < to; day = day.AddDays(1))
            {
                var next = day.AddDays(1);
                var entries = T.Data.Entries.Where(e => e.Start >= day && e.Start < next).OrderBy(e => e.Start).ToList();
                if (entries.Count == 0) continue;
                var gaps = T.Gaps(day);
                var rows = new List<EntryRow>();
                foreach (var e in entries)
                {
                    foreach (var g in gaps.Where(g => g.To <= e.Start && !rows.Any(r => r.IsGap && r.GapFrom == g.From)))
                        rows.Add(GapRow(g.From, g.To));
                    var now = DateTime.Now;
                    var end = e.End ?? now;
                    var brk = T.BreakOverlap(e.Start, end);
                    var net = end - e.Start - brk;
                    rows.Add(new EntryRow
                    {
                        Entry = e,
                        Range = $"{e.Start:HH:mm} – {(e.End.HasValue ? e.End.Value.ToString("HH:mm") : "läuft")}",
                        Duration = Fmt(net),
                        BreakNote = brk.TotalMinutes >= 1 ? $"−{Fmt(brk)} Pause" : "",
                        Title = string.IsNullOrWhiteSpace(e.Comment) ? "(ohne Kommentar)" : e.Comment,
                        Activity = e.Activity,
                        IsRunning = e.IsRunning,
                    });
                }
                days.Add(new DayGroup
                {
                    Title = day.ToString("dddd, dd.MM.", De) + (gaps.Count > 0 ? $"  ·  {gaps.Count} Lücke{(gaps.Count > 1 ? "n" : "")}" : ""),
                    Total = Fmt(T.Total(day, next)) + " h",
                    Entries = rows,
                });
            }
            DayList.ItemsSource = days;
            EmptyText.Visibility = days.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // Zusammenfassung
            var lines = Export.Summarize(T, _year, _week);
            SummaryList.ItemsSource = lines.Select(l => new SummaryRow
            {
                Title = string.IsNullOrWhiteSpace(l.Comment) ? "(ohne Kommentar)" : l.Comment,
                Activity = l.Activity,
                Hours = Export.FormatHours(l.Hours) + " h",
            }).ToList();
            var sum = lines.Sum(l => l.Hours);
            SummarySub.Text = lines.Count == 0
                ? "Noch nichts zu exportieren."
                : $"{lines.Count} Zeilen · {Export.FormatHours(sum)} h, gerundet auf {Export.FormatHours(T.Settings.RoundingHours)} h";
        }

        EntryRow GapRow(DateTime a, DateTime b)
        {
            var net = b - a - T.BreakOverlap(a, b);
            return new EntryRow
            {
                IsGap = true,
                GapFrom = a,
                GapTo = b,
                Range = $"{a:HH:mm} – {b:HH:mm}",
                Duration = Fmt(net),
                Title = "Lücke",
                Activity = "Bitte mit einem Auftrag füllen",
            };
        }

        void Prev_Click(object sender, RoutedEventArgs e) => Move(-7);
        void Next_Click(object sender, RoutedEventArgs e) => Move(7);

        void ThisWeek_Click(object sender, RoutedEventArgs e)
        {
            (_year, _week) = Tracker.IsoWeekOf(DateTime.Now);
            Refresh();
        }

        void Projects_Click(object sender, RoutedEventArgs e) => App.Current.ShowProjects();

        void Move(int days)
        {
            (_year, _week) = Tracker.IsoWeekOf(Tracker.WeekStart(_year, _week).AddDays(days));
            Refresh();
        }

        void Add_Click(object sender, RoutedEventArgs e)
        {
            var from = Tracker.WeekStart(_year, _week);
            var day = DateTime.Today >= from && DateTime.Today < from.AddDays(7) ? DateTime.Today : from;
            new EntryWindow(null, day) { Owner = this }.ShowDialog();
        }

        void Fill_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is EntryRow { IsGap: true } row)
                new EntryWindow(null, row.GapFrom.Date, row.GapFrom, row.GapTo) { Owner = this }.ShowDialog();
        }

        void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is EntryRow { Entry: { } entry })
                new EntryWindow(entry, entry.Start.Date) { Owner = this }.ShowDialog();
        }

        void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not EntryRow { Entry: { } entry } row) return;
            var (prev, next) = T.Neighbors(entry);
            var dlg = new DeleteWindow(entry, row.Range, prev, next) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            if (dlg.EditInstead)
            {
                new EntryWindow(entry, entry.Start.Date) { Owner = this }.ShowDialog();
                return;
            }
            T.Delete(entry, dlg.GiveTo);
        }

        void Copy_Click(object sender, RoutedEventArgs e)
        {
            var lines = Export.Summarize(T, _year, _week);
            if (lines.Count == 0) { Hint.Text = "In dieser Woche gibt es nichts zu kopieren."; return; }

            // Text (Tab-getrennt) + HTML-Tabelle: Excel nimmt die Tabelle und verteilt sicher auf die Spalten
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, Export.ToClipboardText(lines, Tracker.UserName, _year, _week));
            data.SetData(DataFormats.Html, new MemoryStream(Export.ToClipboardHtml(lines, Tracker.UserName, _year, _week)));

            Exception? error = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try { Clipboard.SetDataObject(data, true); error = null; break; }
                catch (Exception ex) { error = ex; System.Threading.Thread.Sleep(120); } // Zwischenablage kurz von anderem Programm belegt
            }
            if (error != null)
            {
                Hint.Text = "Die Zwischenablage ist gerade von einem anderen Programm belegt – bitte nochmal klicken.";
                return;
            }

            CopyText.Text = $"{lines.Count} Zeilen kopiert ✓";
            Hint.Text = "Jetzt in der Kapa-Planung im Blatt „Planung“ die erste freie Zelle in Spalte A anklicken und Strg+V drücken. " +
                        "Falls ein Filter aktiv ist, diesen vorher aufheben.";
            var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            reset.Tick += (_, _) => { CopyText.Text = "Für Excel kopieren"; reset.Stop(); };
            reset.Start();
        }

        void Csv_Click(object sender, RoutedEventArgs e)
        {
            var lines = Export.Summarize(T, _year, _week);
            var dlg = new SaveFileDialog
            {
                Filter = "CSV (Semikolon)|*.csv",
                FileName = $"Kapa_{Tracker.UserName}_{_year}_KW{_week:00}.csv",
            };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, Export.ToCsv(lines, Tracker.UserName, _year, _week), new UTF8Encoding(true));
            Hint.Text = $"Gespeichert: {Path.GetFileName(dlg.FileName)}";
        }
    }
}
