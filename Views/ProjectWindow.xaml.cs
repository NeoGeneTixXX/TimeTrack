using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TimeTrack.Models;
using TimeTrack.Services;

namespace TimeTrack.Views
{
    public class ProjectRow
    {
        public string Number { get; init; } = "";
        public string Comments { get; init; } = "";
        public string Period { get; init; } = "";
        public string Week { get; init; } = "";
        public string Hours { get; init; } = "";
        public bool IsRunning { get; init; }
        public string SearchText { get; init; } = "";
    }

    /// <summary>Alle Stunden der Tätigkeiten mit Pflicht-Nummer (z. B. 01 Projektkonstruktion), je Projektnummer über den gesamten Zeitraum.</summary>
    public partial class ProjectWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        static Tracker T => App.Tracker;
        readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(30) };
        List<ProjectRow> _rows = new();

        public ProjectWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
            T.Changed += OnChanged;
            Closed += (_, _) => { T.Changed -= OnChanged; _refresh.Stop(); };
            _refresh.Tick += (_, _) => { if (T.Running != null) Refresh(); };
            _refresh.Start();
            Refresh();
        }

        void OnChanged() => Dispatcher.BeginInvoke(Refresh);

        static string H(double h) => h.ToString("0.00", De) + " h";

        void Refresh()
        {
            var projects = T.ProjectTotals();
            bool manyActivities = T.Settings.NumberRequired.Count > 1;
            var activities = string.Join(", ", T.Settings.NumberRequired.Select(TaskItem.ShortActivity));
            HeadSub.Text = T.Settings.NumberRequired.Count == 0
                ? "Keine Tätigkeit mit Pflicht-Nummer eingestellt (Einstellungen)."
                : $"{activities} · alle erfassten Zeiten · Pausen abgezogen, ungerundet";

            _rows = projects.Select(p =>
            {
                var period = p.First.Date == p.Last.Date
                    ? p.First.ToString("dd.MM.yyyy", De)
                    : $"{p.First:dd.MM.yyyy} – {p.Last:dd.MM.yyyy}";
                if (manyActivities) period += " · " + string.Join(", ", p.Activities.Select(TaskItem.ShortActivity));
                var comments = p.Comments.Count == 0 ? "(ohne Kommentar)" : string.Join(" · ", p.Comments);
                return new ProjectRow
                {
                    Number = p.Number.Length == 0 ? "(ohne Nummer)" : p.Number,
                    Comments = comments,
                    Period = period,
                    Week = p.WeekHours > 0.004 ? H(p.WeekHours) : "–",
                    Hours = H(p.Hours),
                    IsRunning = p.IsRunning,
                    SearchText = p.Number + " " + comments,
                };
            }).ToList();

            var total = projects.Sum(p => p.Hours);
            var week = projects.Sum(p => p.WeekHours);
            var count = projects.Count(p => p.Number.Length > 0);
            TotalText.Text = H(total);
            TotalSub.Text = $"{count} Projekt{(count == 1 ? "" : "e")} · diese Woche {H(week)}";
            ApplyFilter();
        }

        void ApplyFilter()
        {
            var q = SearchBox.Text.Trim();
            var shown = q.Length == 0
                ? _rows
                : _rows.Where(r => r.SearchText.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
            ProjectList.ItemsSource = shown;
            EmptyText.Text = _rows.Count == 0
                ? "Noch keine Stunden auf Projektkonstruktion erfasst."
                : $"Nichts gefunden für „{q}“.";
            EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    }
}
