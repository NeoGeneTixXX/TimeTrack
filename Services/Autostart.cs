using System;
using Microsoft.Win32;

namespace TimeTrack.Services
{
    /// <summary>
    /// Autostart über HKCU\...\Run (keine Adminrechte nötig). Nur die installierte Version setzt ihn –
    /// ein Test- oder Entwicklerbuild verbiegt ihn so nie auf seinen eigenen Pfad.
    /// </summary>
    public static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "TimeTrack";

        public static void Set(bool enabled)
        {
            if (Tracker.TestDataDir != null) return; // Testinstanz: echten Autostart nie anfassen
            if (!Updater.IsInstalled) return;
            Write(enabled);
        }

        /// <summary>Bei der Deinstallation: Eintrag entfernen.</summary>
        public static void Remove()
        {
            if (Tracker.TestDataDir == null) Write(false);
        }

        static void Write(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (key == null) return;
                if (enabled)
                {
                    var exe = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exe)) key.SetValue(Name, $"\"{exe}\" --tray");
                }
                else if (key.GetValue(Name) != null)
                {
                    key.DeleteValue(Name);
                }
            }
            catch
            {
                // z. B. durch Gruppenrichtlinie gesperrt – App läuft trotzdem
            }
        }
    }
}
