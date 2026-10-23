using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace TimeTrack.Services
{
    /// <summary>
    /// Auto-Update über GitHub Releases (Velopack): kurz nach dem Start und danach alle 4 Stunden im Hintergrund.
    /// Nur die über das Setup installierte Version aktualisiert sich – Debug-/Testbuilds laufen ohne Updates.
    /// </summary>
    public sealed class Updater
    {
        public const string RepoUrl = "https://github.com/NeoGeneTixXX/TimeTrack";
        static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(20);
        static readonly TimeSpan Interval = TimeSpan.FromHours(4);

        static readonly Lazy<UpdateManager?> Manager = new(() =>
        {
            try { return new UpdateManager(new GithubSource(RepoUrl, null, false)); }
            catch (Exception ex) { UpdateLog.Write("UpdateManager konnte nicht erstellt werden", ex); return null; }
        });

        /// <summary>true = über das Velopack-Setup installiert (nur dann gibt es Updates und Autostart).</summary>
        public static bool IsInstalled => Tracker.TestDataDir == null && Manager.Value?.IsInstalled == true;

        public static string CurrentVersion =>
            (IsInstalled ? Manager.Value!.CurrentVersion?.ToString() : null)
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

        readonly DispatcherTimer _timer = new() { Interval = FirstCheck };
        bool _busy;
        /// <summary>Bei der automatischen Prüfung pro Version nur einmal fragen.</summary>
        string? _declined;

        /// <summary>Wird vor dem Neustart fürs Update aufgerufen (Tray-Icon weg, letzter Stand gespeichert).</summary>
        public event Action? BeforeRestart;

        public void Start()
        {
            // Nicht über das Setup installiert (Debug-/Testbuild): keine Prüfung – und nichts ins Installationsverzeichnis schreiben
            if (!IsInstalled) return;
            _timer.Tick += async (_, _) =>
            {
                _timer.Interval = Interval;
                await CheckAsync(manual: false);
            };
            _timer.Start();
        }

        /// <param name="manual">Über das Tray-Menü ausgelöst: dann auch „kein Update“ / Fehler kurz melden.</param>
        public async Task CheckAsync(bool manual)
        {
            if (_busy) return;
            var mgr = Manager.Value;
            if (!IsInstalled || mgr == null)
            {
                if (manual)
                    MessageBox.Show($"Diese Version ({CurrentVersion}) wurde nicht über das Setup installiert und kann sich nicht selbst aktualisieren.",
                        "TimeTrack – Update", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _busy = true;
            try
            {
                var info = await Task.Run(() => mgr.CheckForUpdatesAsync());
                if (info == null)
                {
                    UpdateLog.Write($"Kein Update – {CurrentVersion} ist aktuell.");
                    if (manual)
                        MessageBox.Show($"TimeTrack ist aktuell (Version {CurrentVersion}).", "TimeTrack – Update",
                            MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var newVersion = info.TargetFullRelease.Version.ToString();
                UpdateLog.Write($"Update verfügbar: {CurrentVersion} → {newVersion}");
                if (!manual && newVersion == _declined) return;

                var answer = MessageBox.Show(
                    $"Eine neue Version von TimeTrack ist verfügbar.\n\nInstalliert:  {CurrentVersion}\nNeu:  {newVersion}\n\n" +
                    "Jetzt herunterladen und installieren? TimeTrack startet danach neu – ein laufender Timer läuft einfach weiter.",
                    "TimeTrack – Update", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes);
                if (answer != MessageBoxResult.Yes)
                {
                    _declined = newVersion;
                    UpdateLog.Write($"Update auf {newVersion} abgelehnt.");
                    return;
                }

                await Task.Run(() => mgr.DownloadUpdatesAsync(info));
                UpdateLog.Write($"Update {newVersion} geladen – Neustart.");
                BeforeRestart?.Invoke();
                mgr.ApplyUpdatesAndRestart(info.TargetFullRelease, new[] { "--tray" });
            }
            catch (Exception ex)
            {
                // Kein Internet, GitHub nicht erreichbar … – nur ins Log
                UpdateLog.Write("Update-Prüfung fehlgeschlagen", ex);
                if (manual)
                    MessageBox.Show("Die Update-Prüfung hat nicht geklappt (keine Verbindung zu GitHub?). Details stehen im Update-Log.",
                        "TimeTrack – Update", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
