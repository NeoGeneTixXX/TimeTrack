using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using TimeTrack.Models;
using TimeTrack.Services;

namespace TimeTrack.Views
{
    /// <summary>Eintrag bearbeiten oder nachtragen – ohne Lücken (Nachbarn werden angepasst).</summary>
    public partial class EntryWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        readonly TimeEntry? _entry;

        public EntryWindow(TimeEntry? entry, DateTime day, DateTime? from = null, DateTime? to = null)
        {
            InitializeComponent();
            _entry = entry;
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);

            var t = App.Tracker;
            ActivityBox.ItemsSource = t.Data.Activities.ToList();

            if (entry != null)
            {
                Title = Heading.Text = "Eintrag bearbeiten";
                DateBox.Text = entry.Start.ToString("dd.MM.yyyy", De);
                DateBox.IsEnabled = false; // Verschieben auf einen anderen Tag würde eine Lücke reißen
                FromBox.Text = entry.Start.ToString("HH:mm");
                ToBox.Text = entry.End?.ToString("HH:mm") ?? "";
                CommentBox.Text = entry.Comment;
                if (!t.Data.Activities.Contains(entry.Activity))
                    ActivityBox.ItemsSource = t.Data.Activities.Append(entry.Activity).ToList();
                ActivityBox.SelectedItem = entry.Activity;
                Note.Text = "Angrenzende Einträge werden automatisch angepasst, damit keine Lücke entsteht.";
            }
            else
            {
                Title = Heading.Text = from.HasValue ? "Lücke füllen" : "Eintrag nachtragen";
                DateBox.Text = day.ToString("dd.MM.yyyy", De);
                if (from.HasValue) FromBox.Text = from.Value.ToString("HH:mm");
                if (to.HasValue) ToBox.Text = to.Value.ToString("HH:mm");
                var last = t.Data.LastTask;
                ActivityBox.SelectedItem = last != null && t.Data.Activities.Contains(last.Activity) ? last.Activity : t.Data.Activities.FirstOrDefault();
                Note.Text = "Überschneidet sich der Eintrag mit anderen, werden diese gekürzt.";
            }
            Loaded += (_, _) => { if (from.HasValue) CommentBox.Focus(); else FromBox.Focus(); };
        }

        static bool TryTime(string s, out TimeSpan ts)
        {
            s = s.Trim().Replace('.', ':').Replace(',', ':');
            if (s.Length is 3 or 4 && !s.Contains(':')) s = s.PadLeft(4, '0').Insert(2, ":"); // 830 -> 08:30
            if (!s.Contains(':') && int.TryParse(s, out var h) && h is >= 0 and < 24) s += ":00";       // 8 -> 08:00
            return TimeSpan.TryParseExact(s, new[] { @"h\:mm", @"hh\:mm" }, De, out ts) && ts < TimeSpan.FromDays(1);
        }

        void Fail(string msg)
        {
            Error.Text = msg;
            Error.Visibility = Visibility.Visible;
        }

        void Save_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Tracker;
            if (!DateTime.TryParseExact(DateBox.Text.Trim(), new[] { "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yy", "d.M.yy" }, De,
                    DateTimeStyles.None, out var date))
            { Fail("Datum bitte als TT.MM.JJJJ eingeben."); return; }
            if (!TryTime(FromBox.Text, out var from)) { Fail("Startzeit bitte als HH:MM eingeben."); return; }

            var start = date.Date + from;
            DateTime? end = null;
            if (string.IsNullOrWhiteSpace(ToBox.Text))
            {
                // leer = läuft – nur beim gerade laufenden Eintrag erlaubt
                if (_entry == null || !_entry.IsRunning) { Fail("Bitte eine Endzeit eingeben."); return; }
            }
            else
            {
                if (!TryTime(ToBox.Text, out var to)) { Fail("Endzeit bitte als HH:MM eingeben."); return; }
                end = date.Date + to;
                if (end <= start) end = end.Value.AddDays(1); // über Mitternacht
                if ((end.Value - start).TotalHours > 16) { Fail("Ein Eintrag kann höchstens 16 Stunden lang sein."); return; }
                if (end > DateTime.Now) { Fail("Das Ende darf nicht in der Zukunft liegen."); return; }
            }
            if (start > DateTime.Now) { Fail("Der Start darf nicht in der Zukunft liegen."); return; }

            if (ActivityBox.SelectedItem is not string activity || string.IsNullOrEmpty(activity))
            { Fail("Bitte eine Tätigkeit wählen."); return; }
            if (t.CommentError(CommentBox.Text, activity) is { } numberError) { Fail(numberError); return; }

            if (_entry == null && end.HasValue && t.ValidateNew(start, end.Value) is { } gapError)
            { Fail(gapError); return; }

            // Einträge, die komplett überschrieben würden, vorher bestätigen lassen
            var swallowed = t.Swallowed(_entry, start, end);
            if (swallowed.Count > 0)
            {
                var names = string.Join("\n", swallowed.Select(x =>
                    $"• {x.Start:HH:mm}–{(x.End.HasValue ? x.End.Value.ToString("HH:mm") : "läuft")}  {(string.IsNullOrWhiteSpace(x.Comment) ? TaskItem.ShortActivity(x.Activity) : x.Comment)}"));
                var res = MessageBox.Show(this,
                    $"Dieser Zeitraum überdeckt {swallowed.Count} Eintrag/Einträge komplett. Sie werden entfernt:\n\n{names}\n\nFortfahren?",
                    "Einträge überschreiben", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (res != MessageBoxResult.Yes) return;
            }

            t.Place(_entry ?? new TimeEntry(), start, end, CommentBox.Text, activity, isNew: _entry == null);
            DialogResult = true;
        }
    }
}
