using System;
using TimeTrack.Services;
using Velopack;

namespace TimeTrack
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            // Muss als Erstes laufen: Velopack erledigt hier Install-/Update-/Deinstallations-Schritte
            VelopackApp.Build()
                .SetLogger(UpdateLog.Instance)
                .OnBeforeUninstallFastCallback(_ => Autostart.Remove())
                .Run();

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
