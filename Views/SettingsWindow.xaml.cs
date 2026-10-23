using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TimeTrack.Models;
using TimeTrack.Services;
using Forms = System.Windows.Forms;

namespace TimeTrack.Views
{
    public partial class SettingsWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        static readonly (int Day, string Name)[] Days =
            { (1, "Mo"), (2, "Di"), (3, "Mi"), (4, "Do"), (5, "Fr"), (6, "Sa"), (0, "So") };

        // Farbvorschläge; null = Standardfarbe des Designs (Farbpunkt zeigt dann die helle Standardfarbe)
        static readonly (string? Hex, string Name)[] AccentPresets =
        {
            (null, "Standard (Petrol)"), ("#1D6FD6", "Blau"), ("#4F46E5", "Indigo"), ("#7C3AED", "Violett"),
            ("#C2185B", "Pink"), ("#C62828", "Rot"), ("#D9620B", "Orange"), ("#2E7D32", "Grün"), ("#546170", "Grau"),
        };
        static readonly (string? Hex, string Name)[] RunningPresets =
        {
            (null, "Standard (Grün)"), ("#0E8A7B", "Petrol"), ("#1D6FD6", "Blau"), ("#7C3AED", "Violett"),
            ("#D9620B", "Orange"), ("#C62828", "Rot"),
        };
        static readonly (string? Hex, string Name)[] WarningPresets =
        {
            (null, "Standard (Orange)"), ("#D4A20B", "Gelb"), ("#C62828", "Rot"), ("#C2185B", "Pink"),
            ("#1D6FD6", "Blau"), ("#7C3AED", "Violett"),
        };

        readonly ThemeMode _originalTheme;
        readonly AppColors _originalColors;
        /// <summary>Arbeitskopie der Farben – Vorschau sofort, übernommen erst mit „Speichern“.</summary>
        readonly AppColors _colors;
        /// <summary>Tätigkeiten mit Pflicht-Nummer im Kommentar (Arbeitskopie).</summary>
        readonly HashSet<string> _numberRequired;
        bool _saved;
        /// <summary>Arbeitskopie der Termine – wird erst mit „Speichern“ übernommen.</summary>
        readonly List<Meeting> _meetings;
        Meeting? _editing;
        bool _editingIsNew;

        public SettingsWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
            var s = App.Tracker.Settings;
            _originalTheme = s.Theme;
            _numberRequired = new HashSet<string>(s.NumberRequired);
            _originalColors = s.Colors.Clone();
            _colors = s.Colors.Clone();
            RefreshColors();

            NameText.Text = Tracker.UserName;
            NameHint.Text = $"Aus der Windows-Anmeldung ({Environment.UserName}) – nicht änderbar.";
            ThemeSystem.IsChecked = s.Theme == ThemeMode.System;
            ThemeLight.IsChecked = s.Theme == ThemeMode.Light;
            ThemeDark.IsChecked = s.Theme == ThemeMode.Dark;
            AutostartBox.IsChecked = s.Autostart;
            AlwaysOnTopBox.IsChecked = s.AlwaysOnTop;
            OpacitySlider.Value = Math.Round(s.FlyoutOpacity * 100);
            OpacityText.Text = $"{OpacitySlider.Value:0} %";

            ReminderBox.Text = s.ReminderMinutes.ToString();
            WorkStartBox.Text = s.WorkStart.ToString(@"hh\:mm");
            WorkEndBox.Text = s.WorkEnd.ToString(@"hh\:mm");
            foreach (var (day, name) in Days)
                DaysPanel.Children.Add(new CheckBox { Content = name, Tag = day, IsChecked = s.WorkDays.Contains(day), Margin = new Thickness(0, 0, 14, 4) });
            SoundBox.IsChecked = s.ReminderSound;
            BreaksBox.Text = string.Join(", ", s.Breaks.Select(b => b.ToString()));

            _meetings = s.Meetings.Select(m => m.Clone()).ToList();
            foreach (var (day, name) in Days)
                MeetingDaysPanel.Children.Add(new CheckBox { Content = name, Tag = day, Margin = new Thickness(0, 0, 14, 4) });
            RefreshMeetings();

            DailyBox.Text = s.DailyTargetHours.ToString("0.##", De);
            WeeklyBox.Text = s.WeeklyTargetHours.ToString("0.##", De);
            RoundBox.Text = s.RoundingHours.ToString("0.##", De);
            ActivitiesBox.Text = string.Join(Environment.NewLine, App.Tracker.Data.Activities);

            DataPath.Text = "Daten: " + Tracker.DataDir;
            // Abbrechen: Design- und Deckkraft-Vorschau zurücknehmen
            Closed += (_, _) =>
            {
                if (!_saved) ThemeManager.Apply(_originalTheme, _originalColors);
                App.Current.PreviewFlyoutOpacity(null);
            };
        }

        void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            OpacityText.Text = $"{e.NewValue:0} %";
            App.Current.PreviewFlyoutOpacity(e.NewValue / 100); // Vorschau am angehefteten Popup
        }

        ThemeMode SelectedTheme =>
            ThemeDark.IsChecked == true ? ThemeMode.Dark : ThemeLight.IsChecked == true ? ThemeMode.Light : ThemeMode.System;

        void Theme_Checked(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) ThemeManager.Apply(SelectedTheme); // Vorschau
        }

        // ---------- Farben ----------

        void RefreshColors()
        {
            Swatches(AccentPanel, AccentPresets, "#0E8A7B", _colors.Accent, v => _colors.Accent = v);
            Swatches(RunningPanel, RunningPresets, "#1FA35B", _colors.Running, v => _colors.Running = v);
            Swatches(WarningPanel, WarningPresets, "#B26A00", _colors.Warning, v => _colors.Warning = v);
        }

        void ColorChanged()
        {
            RefreshColors();
            ThemeManager.Apply(SelectedTheme, _colors); // Vorschau
        }

        /// <summary>Farbpunkte zum Anklicken plus „Eigene …“ (Windows-Farbauswahl).</summary>
        void Swatches(WrapPanel panel, (string? Hex, string Name)[] presets, string standard, string? current, Action<string?> set)
        {
            panel.Children.Clear();
            var items = presets.ToList();
            if (current != null && !items.Any(p => SameColor(p.Hex, current))) items.Add((current, $"Eigene Farbe ({current})"));
            foreach (var (hex, name) in items)
            {
                var dot = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2),
                    Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 4), Background = Brushes.Transparent,
                    Cursor = Cursors.Hand, ToolTip = name,
                    Child = new Ellipse { Fill = new SolidColorBrush(ThemeManager.Parse(hex ?? standard) ?? Colors.Gray) },
                };
                if (SameColor(hex, current)) dot.SetResourceReference(Border.BorderBrushProperty, "Tx");
                else dot.BorderBrush = Brushes.Transparent;
                dot.MouseLeftButtonUp += (_, _) => { set(hex); ColorChanged(); };
                panel.Children.Add(dot);
            }
            var custom = new Button { Content = "Eigene …", Margin = new Thickness(4, 0, 0, 4), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Beliebige Farbe wählen" };
            custom.Click += (_, _) =>
            {
                var c = ThemeManager.Parse(current ?? standard) ?? Colors.Gray;
                using var dlg = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B) };
                if (dlg.ShowDialog() != Forms.DialogResult.OK) return;
                set($"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}");
                ColorChanged();
            };
            panel.Children.Add(custom);
        }

        static bool SameColor(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        static bool TryNum(string s, out double v) =>
            double.TryParse(s.Trim().Replace('.', ','), NumberStyles.Float, De, out v);

        static bool TryTime(string s, out TimeSpan t) =>
            TimeSpan.TryParseExact(s.Trim(), new[] { @"h\:mm", @"hh\:mm" }, De, out t) && t < TimeSpan.FromDays(1);

        void Save_Click(object sender, RoutedEventArgs e)
        {
            Error.Text = "";
            if (!int.TryParse(ReminderBox.Text.Trim(), out var rem) || rem < 1 || rem > 240) { Error.Text = "Erinnerung: 1 bis 240 Minuten."; return; }
            if (!TryTime(WorkStartBox.Text, out var ws) || !TryTime(WorkEndBox.Text, out var we) || we <= ws)
            { Error.Text = "Arbeitszeit bitte als HH:MM, Ende nach Beginn."; return; }
            var breaks = new List<BreakWindow>();
            foreach (var part in BreaksBox.Text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = part.Split('-', StringSplitOptions.TrimEntries);
                if (p.Length != 2 || !TryTime(p[0], out var bs) || !TryTime(p[1], out var be) || be <= bs)
                { Error.Text = $"Pause „{part}“ bitte als HH:MM-HH:MM eingeben."; return; }
                breaks.Add(new BreakWindow { Start = bs, End = be });
            }
            if (!TryNum(DailyBox.Text, out var daily) || daily <= 0 || daily > 24) { Error.Text = "Tagesziel: Stunden zwischen 0 und 24."; return; }
            if (!TryNum(WeeklyBox.Text, out var weekly) || weekly <= 0 || weekly > 100) { Error.Text = "Wochenziel: Stunden zwischen 0 und 100."; return; }
            if (!TryNum(RoundBox.Text, out var round) || round < 0 || round > 4) { Error.Text = "Rundung: z. B. 0,25 oder 0,5 (0 = keine)."; return; }
            var activities = ParsedActivities();
            if (activities.Count == 0) { Error.Text = "Mindestens eine Tätigkeit wird benötigt."; return; }
            if (_editing != null && ApplyEditor() is { } meetingError) { Error.Text = meetingError; return; }
            if (_meetings.FirstOrDefault(m => !activities.Contains(m.Activity)) is { } orphan)
            { Error.Text = $"Termin „{orphan.Display}“: Die Tätigkeit „{orphan.Activity}“ gibt es nicht mehr."; return; }
            var numberRequired = activities.Where(_numberRequired.Contains).ToList();
            if (_meetings.FirstOrDefault(m => Tracker.CommentError(m.Comment, m.Activity, numberRequired) != null) is { } noNumber)
            { Error.Text = $"Termin „{noNumber.Display}“: Die Bezeichnung braucht eine Projekt- oder Mietvertragsnummer."; return; }

            var t = App.Tracker;
            var s = t.Settings;
            s.Theme = SelectedTheme;
            s.Colors = _colors.Clone();
            s.Autostart = AutostartBox.IsChecked == true;
            s.FlyoutOpacity = OpacitySlider.Value / 100;
            s.ReminderMinutes = rem;
            s.WorkStart = ws;
            s.WorkEnd = we;
            s.WorkDays = DaysPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (int)c.Tag).ToList();
            s.ReminderSound = SoundBox.IsChecked == true;
            s.Breaks = breaks.OrderBy(b => b.Start).ToList();
            s.DailyTargetHours = daily;
            s.WeeklyTargetHours = weekly;
            s.RoundingHours = round;
            t.Data.Activities = activities;
            s.Meetings = _meetings.OrderBy(m => m.Start).ToList();
            s.NumberRequired = numberRequired;
            t.SkipMeetingsInProgress(DateTime.Now);

            Autostart.Set(s.Autostart);
            ThemeManager.Apply(s.Theme, s.Colors);
            _saved = true;
            t.NotifyChanged();
            Close();
            App.Current.SetAlwaysOnTop(AlwaysOnTopBox.IsChecked == true);
        }

        void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        void Activities_TextChanged(object sender, TextChangedEventArgs e) => RefreshNumberRequired();

        /// <summary>Je Tätigkeit ein Häkchen „Nummer Pflicht“ – folgt der Tätigkeitenliste beim Tippen.</summary>
        void RefreshNumberRequired()
        {
            NumberRequiredPanel.Children.Clear();
            foreach (var a in ParsedActivities())
            {
                var cb = new CheckBox { Content = a, IsChecked = _numberRequired.Contains(a), Margin = new Thickness(0, 2, 0, 2) };
                cb.Click += (_, _) => { if (cb.IsChecked == true) _numberRequired.Add(a); else _numberRequired.Remove(a); };
                NumberRequiredPanel.Children.Add(cb);
            }
        }

        List<string> ParsedActivities() =>
            ActivitiesBox.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();

        // ---------- Regelmäßige Termine ----------

        static string DaysText(List<int> days)
        {
            if (days.Count == 7) return "täglich";
            if (days.Count == 5 && Enumerable.Range(1, 5).All(days.Contains)) return "Mo–Fr";
            return string.Join(" ", Days.Where(d => days.Contains(d.Day)).Select(d => d.Name));
        }

        void RefreshMeetings()
        {
            MeetingsPanel.Children.Clear();
            foreach (var m in _meetings.OrderBy(m => m.Start))
                MeetingsPanel.Children.Add(MeetingRow(m));
            MeetingsEmpty.Visibility = _meetings.Count == 0 && _editing == null ? Visibility.Visible : Visibility.Collapsed;
        }

        FrameworkElement MeetingRow(Meeting m)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var on = new CheckBox { IsChecked = m.Enabled, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Aktiv" };
            on.Click += (_, _) => m.Enabled = on.IsChecked == true;
            grid.Children.Add(on);

            var text = new StackPanel { Margin = new Thickness(10, 0, 8, 0), Opacity = m.Enabled ? 1 : 0.55 };
            on.Click += (_, _) => text.Opacity = m.Enabled ? 1 : 0.55;
            text.Children.Add(new TextBlock { Text = m.Display, Style = (Style)FindResource("Text") });
            text.Children.Add(new TextBlock
            {
                Text = $"{m.Start:hh\\:mm}–{m.End:hh\\:mm} · {DaysText(m.Days)} · {TaskItem.ShortActivity(m.Activity)}",
                Style = (Style)FindResource("Small"),
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var edit = IconButton("", "Bearbeiten");
            edit.Click += (_, _) => OpenEditor(m);
            Grid.SetColumn(edit, 2);
            grid.Children.Add(edit);

            var del = IconButton("", "Löschen");
            del.Click += (_, _) =>
            {
                _meetings.Remove(m);
                if (_editing == m) CloseEditor();
                RefreshMeetings();
            };
            Grid.SetColumn(del, 3);
            grid.Children.Add(del);
            return grid;
        }

        Button IconButton(string glyph, string tip) => new()
        {
            Style = (Style)FindResource("BtnGhost"),
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 12 },
        };

        void AddMeeting_Click(object sender, RoutedEventArgs e)
        {
            var activities = ParsedActivities();
            var workDays = DaysPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (int)c.Tag).ToList();
            OpenEditor(new Meeting
            {
                Activity = activities.FirstOrDefault(a => a.Contains("Besprechung")) ?? activities.FirstOrDefault() ?? "",
                Days = workDays,
            }, isNew: true);
        }

        void OpenEditor(Meeting m, bool isNew = false)
        {
            _editing = m;
            _editingIsNew = isNew;
            MeetingNameBox.Text = m.Comment;
            MeetingStartBox.Text = isNew ? "" : m.Start.ToString(@"hh\:mm");
            MeetingEndBox.Text = isNew ? "" : m.End.ToString(@"hh\:mm");
            var activities = ParsedActivities();
            if (m.Activity.Length > 0 && !activities.Contains(m.Activity)) activities.Add(m.Activity);
            MeetingActivityBox.ItemsSource = activities;
            MeetingActivityBox.SelectedItem = m.Activity;
            foreach (var c in MeetingDaysPanel.Children.OfType<CheckBox>()) c.IsChecked = m.Days.Contains((int)c.Tag);
            MeetingError.Text = "";
            MeetingEditor.Visibility = Visibility.Visible;
            AddMeetingButton.Visibility = Visibility.Collapsed;
            RefreshMeetings();
            MeetingNameBox.Focus();
            Dispatcher.BeginInvoke(() => MeetingEditor.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        void CloseEditor()
        {
            _editing = null;
            MeetingEditor.Visibility = Visibility.Collapsed;
            AddMeetingButton.Visibility = Visibility.Visible;
            RefreshMeetings();
        }

        /// <summary>Übernimmt den Editor in die Arbeitskopie; gibt bei ungültigen Eingaben die Fehlermeldung zurück.</summary>
        string? ApplyEditor()
        {
            if (_editing == null) return null;
            string? error = null;
            var days = MeetingDaysPanel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (int)c.Tag).ToList();
            if (!TryTime(MeetingStartBox.Text, out var start) || !TryTime(MeetingEndBox.Text, out var end) || end <= start)
                error = "Termin: Zeit bitte als HH:MM, Ende nach Beginn.";
            else if (MeetingActivityBox.SelectedItem is not string activity)
                error = "Termin: Bitte eine Tätigkeit wählen.";
            else if (days.Count == 0)
                error = "Termin: Mindestens einen Tag wählen.";
            else if (Tracker.CommentError(MeetingNameBox.Text, activity, _numberRequired) is { } numberError)
                error = "Termin: " + numberError;
            else
            {
                _editing.Comment = MeetingNameBox.Text.Trim();
                _editing.Activity = activity;
                _editing.Start = start;
                _editing.End = end;
                _editing.Days = days;
                if (_editingIsNew) _meetings.Add(_editing);
                CloseEditor();
                return null;
            }
            MeetingError.Text = error;
            return error;
        }

        void ApplyMeeting_Click(object sender, RoutedEventArgs e) => ApplyEditor();

        void CancelMeeting_Click(object sender, RoutedEventArgs e) => CloseEditor();
    }
}
