using System.Windows;
using TimeTrack.Models;

namespace TimeTrack.Views
{
    /// <summary>Löschen ohne Lücke: Die Zeit geht an einen Nachbarn oder einen anderen Auftrag.</summary>
    public partial class DeleteWindow : Window
    {
        readonly TimeEntry? _prev, _next;

        /// <summary>Wer die Zeit bekommt (null = entfällt, nur am Tagesrand).</summary>
        public TimeEntry? GiveTo { get; private set; }
        /// <summary>Statt zu löschen den Eintrag umbenennen.</summary>
        public bool EditInstead { get; private set; }

        static string Label(TimeEntry e) =>
            string.IsNullOrWhiteSpace(e.Comment) ? TaskItem.ShortActivity(e.Activity) : $"{e.Comment} ({TaskItem.ShortActivity(e.Activity)})";

        public DeleteWindow(TimeEntry entry, string range, TimeEntry? prev, TimeEntry? next)
        {
            InitializeComponent();
            SourceInitialized += (_, _) => Services.ThemeManager.ApplyTitleBar(this);
            _prev = prev;
            _next = next;

            EntryTitle.Text = string.IsNullOrWhiteSpace(entry.Comment) ? "(ohne Kommentar)" : entry.Comment;
            EntrySub.Text = $"{range} · {entry.Activity}";
            Question.Text = prev != null && next != null
                ? "Damit keine Lücke entsteht: Wem gehört diese Zeit stattdessen?"
                : "Wem gehört diese Zeit stattdessen?";

            if (prev != null) PrevText.Text = $"Vorherigem Eintrag geben: {Label(prev)}";
            else PrevButton.Visibility = Visibility.Collapsed;
            if (next != null) NextText.Text = $"Nächstem Eintrag geben: {Label(next)}";
            else NextButton.Visibility = Visibility.Collapsed;

            // Weglassen geht nur am Rand des Tages – dort entsteht keine Lücke
            if (prev == null && next == null)
                DropText.Text = entry.IsRunning ? "Löschen (Tag ist dann noch nicht gestartet)" : "Löschen";
            else if (prev == null)
                DropText.Text = $"Löschen – Tag beginnt dann erst um {next!.Start:HH:mm}";
            else if (next == null && !entry.IsRunning)
                DropText.Text = $"Löschen – Feierabend ist dann schon um {prev.End:HH:mm}";
            else
                DropButton.Visibility = Visibility.Collapsed;
        }

        void Prev_Click(object sender, RoutedEventArgs e) { GiveTo = _prev; DialogResult = true; }
        void Next_Click(object sender, RoutedEventArgs e) { GiveTo = _next; DialogResult = true; }
        void Other_Click(object sender, RoutedEventArgs e) { EditInstead = true; DialogResult = true; }
        void Drop_Click(object sender, RoutedEventArgs e) { GiveTo = null; DialogResult = true; }
    }
}
