using System;
using System.IO;
using Velopack.Logging;

namespace TimeTrack.Services
{
    /// <summary>
    /// Log für Updates unter %LOCALAPPDATA%\TimeTrack\logs\update.log (Testmodus: im Testordner).
    /// Fehler landen nur hier – nie als Meldung beim Start.
    /// </summary>
    public sealed class UpdateLog : IVelopackLogger
    {
        public static UpdateLog Instance { get; } = new();

        static readonly object Gate = new();
        static readonly string InstallRoot =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeTrack");
        static string Dir => Tracker.TestDataDir != null ? Path.Combine(Tracker.TestDataDir, "logs") : Path.Combine(InstallRoot, "logs");
        static string File => Path.Combine(Dir, "update.log");

        /// <summary>Nur in eine echte Velopack-Installation schreiben – ein Debug-Start legt dort nichts an, bevor das Setup lief.</summary>
        static bool CanWrite => Tracker.TestDataDir != null || System.IO.File.Exists(Path.Combine(InstallRoot, "Update.exe"));

        public static void Write(string message, Exception? ex = null)
        {
            if (!CanWrite) return;
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    // Klein halten: ab 1 MB wird neu begonnen (alte Datei als .old)
                    var info = new FileInfo(File);
                    if (info.Exists && info.Length > 1_000_000)
                    {
                        System.IO.File.Copy(File, File + ".old", true);
                        System.IO.File.Delete(File);
                    }
                    System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{(ex != null ? "  " + ex : "")}{Environment.NewLine}");
                }
            }
            catch
            {
                // Logging darf die App nie stören
            }
        }

        public void Log(VelopackLogLevel level, string? message, Exception? exception)
        {
            if (level < VelopackLogLevel.Information) return;
            Write($"[Velopack {level}] {message}", exception);
        }
    }
}
