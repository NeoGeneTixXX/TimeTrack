using System;
using System.Windows;
using TimeTrack.Models;

namespace TimeTrack.Views
{
    /// <summary>Hinweis nach dem automatischen Wechsel auf einen regelmäßigen Termin.</summary>
    public partial class MeetingWindow : Window
    {
        public MeetingWindow(Meeting meeting, MeetingSwitch sw)
        {
            InitializeComponent();
            Header.Text = $"Termin: {meeting.Display}";
            Message.Text = $"Seit {meeting.Start:hh\\:mm} läuft {TaskItem.ShortActivity(meeting.Activity)}. " +
                           $"Um {sw.Until:HH:mm} geht es automatisch mit {sw.ReturnDisplay} weiter.";

            Loaded += (_, _) =>
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - ActualWidth;
                Top = Math.Max(wa.Top, App.Current.NoticeBottom - ActualHeight);
            };
        }

        void Skip_Click(object sender, RoutedEventArgs e)
        {
            App.Tracker.SkipMeeting();
            Close();
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
