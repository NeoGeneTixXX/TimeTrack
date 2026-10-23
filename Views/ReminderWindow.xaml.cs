using System;
using System.Windows;

namespace TimeTrack.Views
{
    public partial class ReminderWindow : Window
    {
        public ReminderWindow(TimeSpan idle)
        {
            InitializeComponent();
            var min = (int)Math.Round(idle.TotalMinutes);
            Message.Text = min >= 60
                ? $"Seit {min / 60}:{min % 60:00} h läuft nichts. Woran arbeitest du gerade?"
                : $"Seit {min} {(min == 1 ? "Minute" : "Minuten")} läuft nichts. Woran arbeitest du gerade?";

            var last = App.Tracker.Data.LastTask;
            if (last != null && !string.IsNullOrEmpty(last.Activity))
                ResumeText.Text = $"{last.Display} fortsetzen";
            else
                ResumeButton.Visibility = Visibility.Collapsed;

            Loaded += (_, _) =>
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - ActualWidth;
                Top = Math.Max(wa.Top, App.Current.NoticeBottom - ActualHeight);
            };
        }

        void Resume_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Tracker;
            if (t.Data.LastTask is { } last && t.CommentError(last.Comment, last.Activity) != null)
            {
                // Pflicht-Nummer fehlt → im Popup nachfragen
                Close();
                App.Current.AskForNumber(last);
                return;
            }
            t.Resume();
            Close();
        }

        void Pick_Click(object sender, RoutedEventArgs e)
        {
            Close();
            App.Current.ShowFlyout(focusSearch: true);
        }

        void Snooze_Click(object sender, RoutedEventArgs e) => App.Current.Snooze(TimeSpan.FromMinutes(30));

        void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
