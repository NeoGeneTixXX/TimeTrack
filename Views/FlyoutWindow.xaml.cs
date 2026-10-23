using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using TimeTrack.Models;
using TimeTrack.Services;

namespace TimeTrack.Views
{
    public class TaskRow
    {
        public TaskItem Task { get; init; } = new();
        public string Title { get; init; } = "";
        public string Sub { get; init; } = "";
        public string Today { get; init; } = "";
        public bool IsRunning { get; init; }
    }

    public partial class FlyoutWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
        static Tracker T => App.Tracker;
        bool _wasActive;

        public event Action? Hidden;

        /// <summary>„Immer im Vordergrund“: bleibt offen, auch nach Aktionen und bei Fokusverlust.</summary>
        static bool Pinned => T.Settings.AlwaysOnTop;

        /// <summary>Hochgezählt bei jedem Öffnen/Schließen – bricht ein verzögertes Ausblenden ab.</summary>
        int _hideSeq;

        /// <summary>Nach einer Aktion schließen – erst nach dem Wechsel-Effekt, dann weich ausblenden.</summary>
        async void Done()
        {
            if (Pinned) return;
            var seq = ++_hideSeq;
            await Task.Delay(650);
            if (seq != _hideSeq || !IsVisible) return;
            Animate(Root, OpacityProperty, null, 0, 160, (_, _) => { if (seq == _hideSeq) Hide(); });
            Animate(RootShift, TranslateTransform.YProperty, null, 8, 160);
        }

        public bool IsCompact { get; private set; }
        public DateTime CompactSince { get; private set; }

        /// <summary>Angeheftet ohne Fokus: nur Timer und laufender Auftrag – ein Klick klappt den Rest wieder aus.</summary>
        void SetCompact(bool on)
        {
            on &= Pinned;
            if (IsCompact == on) return;
            IsCompact = on;
            if (on) CompactSince = DateTime.Now;
            var v = on ? Visibility.Collapsed : Visibility.Visible;
            HeaderRow.Visibility = NewPanel.Visibility = ListHeader.Visibility = ListScroll.Visibility =
                Footer.Visibility = RunningButtons.Visibility = v;
            RunningCard.Margin = IdleCard.Margin = on ? new Thickness(10) : new Thickness(12, 0, 12, 10);
            RunningCard.ToolTip = IdleCard.ToolTip = on ? "Klicken zum Aufklappen" : null;
            if (IsVisible) PlayCompact(on);
            UpdateOpacity();
        }

        public FlyoutWindow()
        {
            InitializeComponent();
            _clock.Tick += (_, _) => UpdateLive();
            // Nur schließen, wenn das Flyout wirklich aktiv war (beim Autostart bekommt es evtl. keinen Fokus)
            // Strg gedrückt = verschieben: dabei nicht aufklappen
            Activated += (_, _) => { _wasActive = true; if (!CtrlDown) SetCompact(false); };
            Deactivated += (_, _) =>
            {
                if (Pinned) SetCompact(true);
                else if (_wasActive) Hide();
            };
            PreviewMouseDown += (_, _) => { if (!CtrlDown) SetCompact(false); };
            PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (!CtrlDown) return;
                e.Handled = true; // kein Klick auf Buttons/Felder darunter
                Mouse.OverrideCursor = Cursors.SizeAll;
                try { DragMove(); }
                finally { Mouse.OverrideCursor = null; }
                T.Settings.FlyoutLeft = Left;
                T.Settings.FlyoutBottom = Top + ActualHeight;
                T.Save();
            };
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible) _clock.Start();
                else { _clock.Stop(); _wasActive = false; _hideSeq++; Hidden?.Invoke(); }
            };
            MouseEnter += (_, _) => UpdateOpacity();
            MouseLeave += (_, _) => UpdateOpacity();
            SizeChanged += (_, _) => { if (IsVisible) Reposition(); };
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
            T.Changed += () => { if (IsVisible) Refresh(); };
        }

        public void ShowAtTray(bool focusSearch)
        {
            _hideSeq++; // verzögertes Ausblenden abbrechen
            bool opening = !IsVisible || Root.Opacity < 1;
            SearchBox.Text = "";
            Refresh();
            if (!IsVisible) Show();
            UpdateLayout();
            Reposition();
            if (opening) PlayOpen();
            Activate();
            SetCompact(!IsActive); // z. B. beim Autostart ohne Fokus
            if (focusSearch) SearchBox.Focus();
        }

        // ---------- Transparenz ----------

        /// <summary>Vorschau aus den Einstellungen; null = gespeicherter Wert.</summary>
        double? _previewOpacity;
        double _opacityTarget = 1;

        public void PreviewOpacity(double? opacity)
        {
            _previewOpacity = opacity;
            UpdateOpacity();
        }

        /// <summary>Angeheftet ohne Fokus: eingestellte Deckkraft; Maus darüber oder aufgeklappt: voll sichtbar.</summary>
        void UpdateOpacity()
        {
            var faded = Math.Clamp(_previewOpacity ?? T.Settings.FlyoutOpacity, 0.4, 1);
            var target = IsCompact && !IsMouseOver ? faded : 1;
            if (Math.Abs(target - _opacityTarget) < 0.001) return;
            _opacityTarget = target;
            Animate(this, OpacityProperty, null, target, 250);
        }

        // ---------- Effekte ----------

        static readonly IEasingFunction Ease = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

        static IEasingFunction Frozen(CubicEase e) { e.Freeze(); return e; }

        static void Animate(IAnimatable target, DependencyProperty property, double? from, double to, int ms, EventHandler? completed = null)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease };
            if (from != null) a.From = from;
            if (completed != null) a.Completed += completed;
            target.BeginAnimation(property, a);
        }

        /// <summary>Öffnen: weich einblenden und leicht nach oben gleiten.</summary>
        void PlayOpen()
        {
            Animate(Root, OpacityProperty, 0, 1, 220);
            Animate(RootShift, TranslateTransform.YProperty, 14, 0, 300);
        }

        /// <summary>Aufklappen: die übrigen Bereiche blenden ein; Einklappen: die Karte blendet kurz auf.</summary>
        void PlayCompact(bool on)
        {
            if (on)
            {
                Animate(RunningCard.IsVisible ? RunningCard : IdleCard, OpacityProperty, 0.3, 1, 260);
                return;
            }
            foreach (var el in new UIElement[] { HeaderRow, NewPanel, ListHeader, ListScroll, Footer, RunningButtons })
                Animate(el, OpacityProperty, 0, 1, 280);
        }

        /// <summary>Auftragswechsel: neuer Titel gleitet von unten herein, der alte nach oben hinaus, Uhr pulsiert, Karte leuchtet auf.</summary>
        void PlaySwitch(bool ghost)
        {
            Animate(TitlePanel, OpacityProperty, 0, 1, 260);
            Animate(TitleShift, TranslateTransform.YProperty, 18, 0, 340);
            if (ghost)
            {
                Animate(GhostPanel, OpacityProperty, 1, 0, 220);
                Animate(GhostShift, TranslateTransform.YProperty, 0, -18, 260);
            }

            var pulse = new DoubleAnimation(1, 1.08, TimeSpan.FromMilliseconds(150)) { AutoReverse = true, EasingFunction = Ease };
            ClockScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            ClockScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);

            var flash = new DoubleAnimationUsingKeyFrames();
            flash.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            flash.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(650)), Ease));
            Flash.BeginAnimation(OpacityProperty, flash);
        }

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        /// <summary>Echter Tastenzustand – auch wenn das Fenster (noch) nicht aktiv ist.</summary>
        static bool CtrlDown => (GetAsyncKeyState(0x11) & 0x8000) != 0;

        public void Reposition()
        {
            var s = T.Settings;
            if (s.FlyoutLeft is { } left && s.FlyoutBottom is { } bottom)
            {
                // Verschoben: Unterkante bleibt stehen (Aufklappen wächst nach oben), aber nie aus dem Bildschirm heraus
                double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
                Left = Math.Max(vl, Math.Min(left, vl + SystemParameters.VirtualScreenWidth - ActualWidth));
                Top = Math.Max(vt, Math.Min(bottom, vt + SystemParameters.VirtualScreenHeight) - ActualHeight);
                return;
            }
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth;
            Top = wa.Bottom - ActualHeight;
        }

        void Refresh()
        {
            var now = DateTime.Now;
            var (y, w) = Tracker.IsoWeekOf(now);
            DateText.Text = $"KW {w} · {now.ToString("ddd dd.MM.", De)}";

            // Tätigkeiten
            var selected = ActivityBox.SelectedItem as string;
            ActivityBox.ItemsSource = T.Data.Activities.ToList();
            var preferred = selected ?? T.Running?.Activity ?? T.Data.LastTask?.Activity;
            ActivityBox.SelectedItem = T.Data.Activities.Contains(preferred ?? "") ? preferred : T.Data.Activities.FirstOrDefault();

            var r = T.Running;
            RunningCard.Visibility = r != null ? Visibility.Visible : Visibility.Collapsed;
            IdleCard.Visibility = r == null ? Visibility.Visible : Visibility.Collapsed;
            if (r != null)
            {
                // Anderer Auftrag, während das Popup offen ist → Wechsel-Effekt (alter Titel als Ghost)
                var key = r.Comment + "\n" + r.Activity;
                bool switched = IsVisible && key != _shownKey;
                bool ghost = switched && _shownKey != null;
                GhostTitle.Text = ghost ? RunningTitle.Text : "";
                GhostActivity.Text = ghost ? RunningActivity.Text : "";
                _shownKey = key;
                RunningTitle.Text = string.IsNullOrWhiteSpace(r.Comment) ? TaskItem.ShortActivity(r.Activity) : r.Comment;
                RunningActivity.Text = r.Activity;
                SearchBox.Tag = "Wechseln zu … (Auftrag suchen oder neu)";
                if (switched) PlaySwitch(ghost);
            }
            else
            {
                _shownKey = null;
                SearchBox.Tag = "Auftrag / Kommentar suchen oder neu, z. B. MV-012345";
                bool closed = T.IsDayClosed(now);
                var last = T.Data.LastTask;
                if (closed)
                {
                    // Feierabend: neutral, mit "rückgängig"
                    IdleCard.SetResourceReference(Border.BackgroundProperty, "Sub");
                    IdleIcon.Text = "";
                    IdleIcon.SetResourceReference(TextBlock.ForegroundProperty, "Tx2");
                    IdleTitle.SetResourceReference(TextBlock.ForegroundProperty, "Tx");
                    IdleText.SetResourceReference(TextBlock.ForegroundProperty, "Tx2");
                    IdleTitle.Text = $"Feierabend seit {T.Data.DayClosedAt:HH:mm}";
                    ResumeButton.Visibility = Visibility.Collapsed;
                    UndoButton.Visibility = T.CanUndoEndDay ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    IdleCard.SetResourceReference(Border.BackgroundProperty, "WnBg");
                    IdleIcon.Text = "";
                    IdleIcon.SetResourceReference(TextBlock.ForegroundProperty, "Wn");
                    IdleTitle.SetResourceReference(TextBlock.ForegroundProperty, "WnTx");
                    IdleText.SetResourceReference(TextBlock.ForegroundProperty, "WnTx");
                    IdleTitle.Text = now.TimeOfDay < TimeSpan.FromHours(11) ? "Guten Morgen" : "Noch nicht gestartet";
                    ResumeButton.Visibility = last != null && !string.IsNullOrEmpty(last.Activity) ? Visibility.Visible : Visibility.Collapsed;
                    if (last != null) ResumeText.Text = $"Mit {last.Display} starten";
                    UndoButton.Visibility = Visibility.Collapsed;
                }
            }

            RefreshList();
            UpdateLive();
            UpdateOpacity(); // Einstellungen können sich geändert haben
        }

        /// <summary>Zuletzt angezeigter laufender Auftrag (Kommentar + Tätigkeit); null = kein Timer.</summary>
        string? _shownKey;

        void RefreshList()
        {
            var today = DateTime.Today;
            var filter = SearchBox.Text;
            var r = T.Running;
            var rows = new List<TaskRow>();
            foreach (var t in T.RecentTasks(filter, 30))
            {
                var d = T.TaskTotal(t, today, today.AddDays(1));
                rows.Add(new TaskRow
                {
                    Task = t,
                    Title = t.Display,
                    Sub = string.IsNullOrWhiteSpace(t.Comment) ? t.Activity : TaskItem.ShortActivity(t.Activity),
                    Today = d.TotalMinutes >= 1 ? $"{(int)d.TotalHours}:{d.Minutes:00}" : "",
                    IsRunning = r != null && r.Comment == t.Comment && r.Activity == t.Activity,
                });
            }
            TaskList.ItemsSource = rows;
            ListHeader.Text = string.IsNullOrWhiteSpace(filter)
                ? (rows.Count > 0 ? "Zuletzt" : "Noch keine Aufträge – oben eingeben und Start")
                : (rows.Count > 0 ? "Treffer" : "Kein Treffer – mit Enter als neuen Auftrag starten");
        }

        void UpdateLive()
        {
            var now = DateTime.Now;
            var r = T.Running;
            if (r != null)
            {
                // Netto: feste Pausen werden abgezogen, die Uhr steht während der Pause
                var d = T.Net(r);
                RunningClock.Text = $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";
                var brk = T.CurrentBreak(now);
                RunningSince.Text = brk != null
                    ? $"Pause bis {brk.End:hh\\:mm} – wird nicht gezählt"
                    : T.CurrentMeeting is { } mt
                        ? $"Termin bis {mt.Until:HH:mm}, dann zurück zu {mt.ReturnDisplay}"
                        : (r.Start.Date == now.Date ? $"Läuft seit {r.Start:HH:mm}" : $"Läuft seit {r.Start:dd.MM. HH:mm}");
                RunningDot.SetResourceReference(Shape.FillProperty, brk != null ? "Tx3" : "Run");
            }
            else if (T.IsDayClosed(now))
            {
                var today0 = T.Total(Tracker.DayStartOf(now), now);
                IdleText.Text = $"Heute {Fmt(today0)} h erfasst. Keine Erinnerungen mehr bis morgen.";
            }
            else
            {
                IdleText.Text = T.IsWorkTime(now)
                    ? "Womit startest du? Ab dem ersten Start läuft der Tag lückenlos bis zum Feierabend."
                    : "Außerhalb der Arbeitszeit – keine Erinnerungen.";
            }

            var today = T.Total(DateTime.Today, DateTime.Today.AddDays(1));
            var target = T.Settings.DailyTargetHours;
            TodayText.Text = $"{Fmt(today)} / {target.ToString("0.##", De)} h";
            var ratio = target > 0 ? Math.Min(1, today.TotalHours / target) : 0;
            ProgressBar.Width = Math.Max(0, ProgressTrack.ActualWidth * ratio);

            var (y, w) = Tracker.IsoWeekOf(now);
            var ws = Tracker.WeekStart(y, w);
            var week = T.Total(ws, ws.AddDays(7));
            WeekText.Text = $"Woche {week.TotalHours.ToString("0.0", De)} / {T.Settings.WeeklyTargetHours.ToString("0.##", De)} h";
        }

        static string Fmt(TimeSpan d) => $"{(int)d.TotalHours}:{d.Minutes:00}";

        // ---------- Aktionen ----------

        void StartTyped()
        {
            var activity = ActivityBox.SelectedItem as string;
            if (string.IsNullOrEmpty(activity)) { ActivityBox.IsDropDownOpen = true; return; }
            if (T.CommentError(SearchBox.Text, activity) != null)
            {
                _numberError = true;
                UpdateNumberHint();
                SearchBox.Focus();
                return;
            }
            T.Start(SearchBox.Text.Trim(), activity);
            SearchBox.Text = "";
            Done();
        }

        // ---------- Pflicht-Nummer (z. B. 01 Projektkonstruktion) ----------

        /// <summary>true = Start wurde ohne Nummer versucht → Hinweis rot, bis die Nummer drinsteht.</summary>
        bool _numberError;

        void UpdateNumberHint()
        {
            var msg = T.CommentError(SearchBox.Text, ActivityBox.SelectedItem as string);
            if (msg == null) _numberError = false;
            // Neutraler Hinweis erst beim Tippen, rot nach einem Startversuch
            bool show = msg != null && (_numberError || SearchBox.Text.Trim().Length > 0);
            NumberHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            NumberHint.Text = _numberError ? msg : "Projekt- oder Mietvertragsnummer angeben, z. B. 26-12345 oder MV-012345";
            NumberHint.SetResourceReference(TextBlock.ForegroundProperty, _numberError ? "Danger" : "Tx2");
        }

        /// <summary>Auftrag ohne Nummer soll starten: Kommentar und Tätigkeit vorbelegen und die Nummer erfragen.</summary>
        public void AskForNumber(TaskItem task)
        {
            SearchBox.Text = task.Comment;
            if (T.Data.Activities.Contains(task.Activity)) ActivityBox.SelectedItem = task.Activity;
            _numberError = true;
            UpdateNumberHint();
            SearchBox.Focus();
            SearchBox.CaretIndex = SearchBox.Text.Length;
        }

        /// <summary>Startet einen gemerkten Auftrag – fehlt die Pflicht-Nummer, wird sie erst erfragt.</summary>
        void StartTask(TaskItem task)
        {
            if (T.CommentError(task.Comment, task.Activity) != null) { AskForNumber(task); return; }
            T.Start(task.Comment, task.Activity);
            SearchBox.Text = "";
            Done();
        }

        void ActivityBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateNumberHint();

        void StartNew_Click(object sender, RoutedEventArgs e) => StartTyped();

        void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            // Genau ein Treffer und Text ist kein neuer Name? -> diesen starten
            if (TaskList.ItemsSource is List<TaskRow> rows && rows.Count == 1 &&
                string.Equals(rows[0].Task.Comment, SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                StartTask(rows[0].Task);
                return;
            }
            StartTyped();
        }

        void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshList();
            UpdateNumberHint();
        }

        void Play_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is TaskRow row) StartTask(row.Task);
        }

        void Remove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is TaskRow row) T.RemoveTask(row.Task);
        }

        void Switch_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }

        void EndDay_Click(object sender, RoutedEventArgs e) => T.EndDay();

        void Undo_Click(object sender, RoutedEventArgs e) => T.UndoEndDay();

        void Resume_Click(object sender, RoutedEventArgs e)
        {
            if (T.Data.LastTask is { } last) StartTask(last);
        }

        void Week_Click(object sender, RoutedEventArgs e) => App.Current.ShowWeek();

        void Settings_Click(object sender, RoutedEventArgs e) => App.Current.ShowSettings();
    }
}
