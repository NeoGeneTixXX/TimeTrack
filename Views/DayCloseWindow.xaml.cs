using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using TimeTrack.Models;
using TimeTrack.Services;

namespace TimeTrack.Views
{
    /// <summary>Timer lief über Nacht: Feierabend des Vortags erfragen und rückwirkend eintragen.</summary>
    public partial class DayCloseWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        readonly TimeEntry _entry;

        public DayCloseWindow(TimeEntry running)
        {
            InitializeComponent();
            _entry = running;
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);

            var t = App.Tracker;
            var day = running.Start.Date;
            var dayText = day == DateTime.Today.AddDays(-1)
                ? $"Gestern ({day.ToString("ddd dd.MM.", De)})"
                : $"Am {day.ToString("dddd, dd.MM.", De)}";
            Message.Text = $"{dayText} wurde kein Feierabend gemacht – der Timer läuft seit {running.Start:HH:mm} Uhr:";
            TaskTitle.Text = string.IsNullOrWhiteSpace(running.Comment) ? TaskItem.ShortActivity(running.Activity) : running.Comment;
            TaskActivity.Text = running.Activity;
            Question.Text = $"Wann hast du {(day == DateTime.Today.AddDays(-1) ? "gestern" : "an dem Tag")} Feierabend gemacht?";

            // Vorschlag: zuletzt am PC aktiv (Sperre / letzte Eingabe), sonst Ende der Arbeitszeit
            var la = t.Data.LastActive;
            DateTime suggestion;
            if (la > running.Start && la < Tracker.DayStartOf(DateTime.Now))
            {
                suggestion = la;
                Hint.Text = $"Vorschlag: zuletzt am PC aktiv um {la:HH:mm}";
            }
            else
            {
                suggestion = day + t.Settings.WorkEnd;
                if (suggestion < running.Start) suggestion = running.Start;
                Hint.Text = "Vorschlag: Ende der Arbeitszeit";
            }
            TimeBox.Text = suggestion.ToString("HH:mm");
            Loaded += (_, _) => { TimeBox.Focus(); TimeBox.SelectAll(); };
        }

        void TimeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; Save(); }
        }

        void Save_Click(object sender, RoutedEventArgs e) => Save();

        void Save()
        {
            var s = TimeBox.Text.Trim().Replace('.', ':').Replace(',', ':');
            if (s.Length is 3 or 4 && !s.Contains(':')) s = s.PadLeft(4, '0').Insert(2, ":");
            if (!TimeSpan.TryParseExact(s, new[] { @"h\:mm", @"hh\:mm" }, De, out var time) || time >= TimeSpan.FromDays(1))
            {
                Fail("Bitte die Uhrzeit als HH:MM eingeben, z. B. 16:45.");
                return;
            }
            var end = _entry.Start.Date + time;
            if (end < _entry.Start) end = end.AddDays(1); // nach Mitternacht
            if (end < _entry.Start || end > DateTime.Now || end >= Tracker.DayStartOf(DateTime.Now))
            {
                Fail($"Der Feierabend muss nach dem Start ({_entry.Start:HH:mm}) und vor heute Morgen liegen.");
                return;
            }
            App.Tracker.EndDay(end);
            Close();
            App.Current.ShowFlyout(focusSearch: true);
        }

        void Fail(string msg)
        {
            Error.Text = msg;
            Error.Visibility = Visibility.Visible;
        }
    }
}
