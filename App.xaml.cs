using System;
using System.Diagnostics;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TimeTrack.Models;
using TimeTrack.Services;
using TimeTrack.Views;
using Forms = System.Windows.Forms;

namespace TimeTrack
{
    public partial class App : Application
    {
        const string MutexName = @"Local\TimeTrack-SingleInstance";
        const string ShowEventName = @"Local\TimeTrack-Show";

        public static Tracker Tracker { get; } = new();
        public static new App Current => (App)Application.Current;

        Mutex? _mutex;
        EventWaitHandle? _showEvent;
        TrayIcon? _tray;
        FlyoutWindow? _flyout;
        ReminderWindow? _reminder;
        WeekWindow? _week;
        ProjectWindow? _projects;
        SettingsWindow? _settings;
        DayCloseWindow? _dayClose;
        MeetingWindow? _meeting;

        readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
        DateTime _lastReminder = DateTime.MinValue;
        DateTime _snoozeUntil = DateTime.MinValue;
        DateTime _lastHeartbeat = DateTime.MinValue;
        bool _locked;
        Forms.ToolStripMenuItem? _endDayItem;
        Forms.ToolStripMenuItem? _onTopItem;
        Forms.ToolStripMenuItem? _resetPosItem;
        readonly Updater _updater = new();

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool test = Tracker.TestDataDir != null;
            var suffix = test ? "-Test" : "";
            _mutex = new Mutex(true, MutexName + suffix, out bool first);
            if (!first)
            {
                // Läuft schon: vorhandene Instanz bitten, das Flyout zu zeigen
                try { EventWaitHandle.OpenExisting(ShowEventName + suffix).Set(); } catch { }
                Shutdown();
                return;
            }
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName + suffix);
            var waiter = new Thread(() =>
            {
                while (_showEvent.WaitOne())
                    Dispatcher.BeginInvoke(() => ShowFlyout());
            }) { IsBackground = true };
            waiter.Start();

            DispatcherUnhandledException += (_, args) =>
            {
                MessageBox.Show(args.Exception.Message, "TimeTrack – Fehler", MessageBoxButton.OK, MessageBoxImage.Warning);
                args.Handled = true;
            };

            if (!test && !CloseOtherVersions()) { Shutdown(); return; }

            Tracker.Load();
            ThemeManager.Apply(Tracker.Settings.Theme, Tracker.Settings.Colors);
            if (!test) Autostart.Set(Tracker.Settings.Autostart);

            SetupTray();
            UpdateTrayColors();
            ThemeManager.ThemeChanged += UpdateTrayColors;
            Tracker.Changed += OnTrackerChanged;

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            Tracker.IdleSince = DateTime.Now;
            _tick.Tick += OnTick;
            _tick.Start();
            UpdateTray();

            // --tray: still starten (Autostart), --week / --settings: direkt das Fenster öffnen
            if (Tracker.NeedsDayClose) ShowDayClose();
            else if (e.Args.Contains("--week")) ShowWeek();
            else if (e.Args.Contains("--settings")) ShowSettings();
            else if (e.Args.Contains("--projects")) ShowProjects();
            else if (!e.Args.Contains("--tray") || Tracker.Settings.AlwaysOnTop) ShowFlyout();

            _updater.BeforeRestart += PrepareExit;
            _updater.Start();
        }

        /// <summary>
        /// Eine ältere Version (anderer Pfad/Instanzname, z. B. vor der Umstellung aufs Setup) läuft noch?
        /// Dann würden zwei Instanzen in dieselben Daten schreiben – also nachfragen und die andere beenden.
        /// </summary>
        static bool CloseOtherVersions()
        {
            using var self = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(self.ProcessName).Where(p => p.Id != self.Id))
            {
                string path;
                try { path = p.MainModule?.FileName ?? p.ProcessName; } catch { path = p.ProcessName; }
                var answer = MessageBox.Show(
                    $"Es läuft noch eine andere TimeTrack-Version:\n{path}\n\n" +
                    $"Diese beenden und mit Version {Updater.CurrentVersion} weitermachen? Ein laufender Timer läuft einfach weiter.",
                    "TimeTrack", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
                if (answer != MessageBoxResult.Yes) return false;
                try { p.Kill(); p.WaitForExit(5000); }
                catch (Exception ex) { UpdateLog.Write($"Andere Version ({path}) ließ sich nicht beenden", ex); return false; }
            }
            return true;
        }

        void SetupTray()
        {
            _tray = new TrayIcon();
            _tray.LeftClick += () => Dispatcher.BeginInvoke(() => ToggleFlyout());
            var m = _tray.Menu;
            m.Items.Add("Öffnen", null, (_, _) => ShowFlyout());
            m.Items.Add("Wochenübersicht", null, (_, _) => ShowWeek());
            m.Items.Add("Projektstunden", null, (_, _) => ShowProjects());
            _endDayItem = new Forms.ToolStripMenuItem("Feierabend", null, (_, _) => Tracker.EndDay());
            m.Items.Add(_endDayItem);
            m.Items.Add(new Forms.ToolStripSeparator());
            _onTopItem = new Forms.ToolStripMenuItem("Immer im Vordergrund", null, (_, _) => SetAlwaysOnTop(!Tracker.Settings.AlwaysOnTop));
            m.Items.Add(_onTopItem);
            _resetPosItem = new Forms.ToolStripMenuItem("Popup-Position zurücksetzen", null, (_, _) => ResetFlyoutPosition());
            m.Items.Add(_resetPosItem);
            m.Items.Add("Einstellungen", null, (_, _) => ShowSettings());
            m.Items.Add($"Nach Updates suchen (Version {Updater.CurrentVersion})", null, async (_, _) => await _updater.CheckAsync(manual: true));
            m.Items.Add("Beenden", null, (_, _) => ExitApp());
        }

        // ---------- Fenster ----------

        DateTime _flyoutHiddenAt;

        public void ToggleFlyout()
        {
            // Klick aufs Tray-Icon schließt das Flyout zuerst per Deactivated – nicht sofort wieder öffnen
            if (_flyout is { IsVisible: true })
            {
                // Angeheftet & eingeklappt → aufklappen; wurde es gerade erst durch diesen Klick eingeklappt → schließen
                if (_flyout.IsCompact && (DateTime.Now - _flyout.CompactSince).TotalMilliseconds > 300) ShowFlyout();
                else _flyout.Hide();
                return;
            }
            if ((DateTime.Now - _flyoutHiddenAt).TotalMilliseconds < 300) return;
            ShowFlyout();
        }

        public void ShowFlyout(bool focusSearch = false)
        {
            if (Tracker.NeedsDayClose) { ShowDayClose(); return; }
            if (_flyout == null)
            {
                _flyout = new FlyoutWindow();
                _flyout.Hidden += () => _flyoutHiddenAt = DateTime.Now;
            }
            _flyout.ShowAtTray(focusSearch);
        }

        /// <summary>„Immer im Vordergrund“ umschalten: an → Popup sofort zeigen, aus → Popup schließen.</summary>
        public void SetAlwaysOnTop(bool on)
        {
            if (Tracker.Settings.AlwaysOnTop != on)
            {
                Tracker.Settings.AlwaysOnTop = on;
                Tracker.Save();
            }
            if (_onTopItem != null) _onTopItem.Checked = on;
            if (on) ShowFlyout();
            else _flyout?.Hide();
        }

        /// <summary>Deckkraft-Vorschau aus den Einstellungen; null = gespeicherter Wert.</summary>
        public void PreviewFlyoutOpacity(double? opacity) => _flyout?.PreviewOpacity(opacity);

        /// <summary>Mit Strg verschobenes Popup wieder unten rechts am Tray anzeigen.</summary>
        void ResetFlyoutPosition()
        {
            Tracker.Settings.FlyoutLeft = Tracker.Settings.FlyoutBottom = null;
            Tracker.Save();
            if (_flyout is { IsVisible: true }) _flyout.Reposition();
        }

        /// <summary>Unterkante für Hinweisfenster unten rechts – über dem Popup, falls es dort offen ist.</summary>
        public double NoticeBottom =>
            _flyout is { IsVisible: true } f && Tracker.Settings.FlyoutLeft == null
                ? Math.Max(SystemParameters.WorkArea.Top, f.Top + 10)
                : SystemParameters.WorkArea.Bottom;

        /// <summary>Popup für ein anderes Fenster wegräumen – außer es soll im Vordergrund bleiben.</summary>
        void HideFlyout()
        {
            if (!Tracker.Settings.AlwaysOnTop) _flyout?.Hide();
        }

        /// <summary>Popup öffnen und für den Auftrag die fehlende Projekt-/Mietvertragsnummer erfragen.</summary>
        public void AskForNumber(TaskItem task)
        {
            ShowFlyout();
            if (_flyout is { IsVisible: true }) _flyout.AskForNumber(task);
        }

        public void ShowWeek()
        {
            HideFlyout();
            if (_week == null)
            {
                _week = new WeekWindow();
                _week.Closed += (_, _) => _week = null;
                _week.Show();
            }
            BringToFront(_week);
        }

        public void ShowProjects()
        {
            HideFlyout();
            if (_projects == null)
            {
                _projects = new ProjectWindow();
                _projects.Closed += (_, _) => _projects = null;
                _projects.Show();
            }
            BringToFront(_projects);
        }

        public void ShowSettings()
        {
            HideFlyout();
            if (_settings == null)
            {
                _settings = new SettingsWindow();
                _settings.Closed += (_, _) => _settings = null;
                _settings.Show();
            }
            BringToFront(_settings);
        }

        static void BringToFront(Window w)
        {
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
            w.Topmost = true;
            w.Topmost = false;
            w.Focus();
        }

        /// <summary>Timer lief über Nacht → Feierabend des Vortags erfragen.</summary>
        void ShowDayClose()
        {
            var r = Tracker.Running;
            if (r == null || !Tracker.NeedsDayClose) return;
            _flyout?.Hide();
            _reminder?.Close();
            if (_dayClose != null) { _dayClose.Activate(); return; }
            _dayClose = new DayCloseWindow(r);
            _dayClose.Closed += (_, _) =>
            {
                _dayClose = null;
                if (Tracker.Settings.AlwaysOnTop && !Tracker.NeedsDayClose) ShowFlyout();
            };
            _dayClose.Show();
            _dayClose.Activate();
        }

        public void Snooze(TimeSpan span)
        {
            _snoozeUntil = DateTime.Now + span;
            _reminder?.Close();
        }

        public void ExitApp()
        {
            PrepareExit();
            Shutdown();
        }

        /// <summary>Vor dem Beenden (auch fürs Update): letzten Stand sichern, Tray-Icon entfernen.</summary>
        void PrepareExit()
        {
            // Ein laufender Timer läuft einfach weiter (die Zeit zählt ab Start) – beim nächsten Start geht es nahtlos weiter
            try { Tracker.Heartbeat(UserIdle.Get() < TimeSpan.FromMinutes(2)); } catch { }
            _tray?.Dispose();
            _tray = null;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _tray?.Dispose();
            base.OnExit(e);
        }

        // ---------- Zyklus ----------

        void OnTick(object? sender, EventArgs e)
        {
            var now = DateTime.Now;
            UpdateTray();

            var idle = UserIdle.Get();
            bool active = !_locked && idle < TimeSpan.FromMinutes(2);

            if ((now - _lastHeartbeat).TotalSeconds >= 60)
            {
                _lastHeartbeat = now;
                // Vor der Feierabend-Abfrage den alten "zuletzt aktiv"-Wert nicht überschreiben
                try { Tracker.Heartbeat(active && !Tracker.NeedsDayClose); } catch { }
            }

            // Neuer Tag und der Timer läuft noch von gestern → sobald jemand am PC ist, nachfragen
            if (Tracker.NeedsDayClose)
            {
                if (_dayClose == null && !_locked && idle < TimeSpan.FromMinutes(1)) ShowDayClose();
                return;
            }
            CheckMeetings(now);
            CheckReminder(now);
        }

        /// <summary>Regelmäßige Termine: automatisch hin- und zurückwechseln, beim Start kurz Bescheid geben.</summary>
        void CheckMeetings(DateTime now)
        {
            if (Tracker.CheckMeetings(now) is { } m && Tracker.CurrentMeeting is { } sw && sw.Until > now)
            {
                _meeting?.Close();
                _meeting = new MeetingWindow(m, sw);
                _meeting.Closed += (_, _) => _meeting = null;
                _meeting.Show();
                if (Tracker.Settings.ReminderSound) SystemSounds.Asterisk.Play();
            }
            else if (Tracker.CurrentMeeting == null)
            {
                _meeting?.Close(); // zurückgewechselt oder manuell gewechselt
            }
        }

        void CheckReminder(DateTime now)
        {
            var s = Tracker.Settings;
            if (Tracker.Running != null || _locked || _dayClose != null) return;
            if (Tracker.IsDayClosed(now)) return;                         // Feierabend gemacht
            if (!Tracker.IsWorkTime(now) || Tracker.CurrentBreak(now) != null) return;
            if (now < _snoozeUntil || _reminder != null) return;

            var since = Tracker.IdleSince > _lastReminder ? Tracker.IdleSince : _lastReminder;
            if (since < _snoozeUntil) since = _snoozeUntil;
            if (now - since < TimeSpan.FromMinutes(Math.Max(1, s.ReminderMinutes))) return;

            _lastReminder = now;
            _reminder = new ReminderWindow(now - Tracker.IdleSince);
            _reminder.Closed += (_, _) => { _reminder = null; _lastReminder = DateTime.Now; };
            _reminder.Show();
            if (s.ReminderSound) SystemSounds.Asterisk.Play();
        }

        void OnTrackerChanged()
        {
            if (Tracker.Running != null) _reminder?.Close();
            UpdateTray();
        }

        void UpdateTrayColors()
        {
            static System.Drawing.Color D(System.Windows.Media.Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B);
            _tray?.SetColors(D(ThemeManager.TrayRunning), D(ThemeManager.TrayIdle));
        }

        void UpdateTray()
        {
            if (_tray == null) return;
            var now = DateTime.Now;
            var r = Tracker.Running;
            if (r != null)
            {
                _tray.SetState(TrayState.Running);
                var d = Tracker.Net(r);
                var pause = Tracker.CurrentBreak(now) is { } b ? $" (Pause bis {b.End:hh\\:mm})" : "";
                var meeting = Tracker.CurrentMeeting is { } mt ? $" (Termin bis {mt.Until:HH:mm})" : "";
                _tray.SetTooltip($"TimeTrack – läuft {(int)d.TotalHours}:{d.Minutes:00}{pause}{meeting}\n{TaskItem.ShortActivity(r.Activity)}\n{r.Comment}".TrimEnd());
            }
            else if (Tracker.IsDayClosed(now))
            {
                _tray.SetState(TrayState.Off);
                _tray.SetTooltip($"TimeTrack – Feierabend seit {Tracker.Data.DayClosedAt:HH:mm}");
            }
            else
            {
                _tray.SetState(Tracker.IsWorkTime(now) ? TrayState.Idle : TrayState.Off);
                _tray.SetTooltip("TimeTrack – noch nicht gestartet");
            }
            if (_endDayItem != null) _endDayItem.Enabled = r != null && !Tracker.NeedsDayClose;
            if (_onTopItem != null) _onTopItem.Checked = Tracker.Settings.AlwaysOnTop;
            if (_resetPosItem != null) _resetPosItem.Enabled = Tracker.Settings.FlyoutLeft != null;
        }

        // ---------- Sperren / Standby: Zeit läuft einfach weiter ----------

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
                    GoAway();
                else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
                    ComeBack();
            });
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (e.Mode == PowerModes.Suspend) GoAway();
                else if (e.Mode == PowerModes.Resume) ComeBack();
            });
        }

        void GoAway()
        {
            if (_locked) return;
            _locked = true;
            _reminder?.Close();
            // Zeitpunkt der Sperre = zuletzt aktiv (Vorschlag für den Feierabend)
            try { Tracker.Heartbeat(!Tracker.NeedsDayClose); } catch { }
        }

        void ComeBack()
        {
            if (!_locked) return;
            _locked = false;
            if (Tracker.Running == null) Tracker.IdleSince = DateTime.Now;
            // Feierabend-Abfrage (falls nötig) übernimmt der nächste Tick
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (Tracker.Settings.Theme == ThemeMode.System &&
                    ThemeManager.SystemUsesDarkTheme() != ThemeManager.IsDark)
                    ThemeManager.Apply(ThemeMode.System);
            });
        }
    }
}
