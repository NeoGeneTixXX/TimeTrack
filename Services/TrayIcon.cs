using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTrack.Services
{
    public enum TrayState { Running, Idle, Off }

    /// <summary>Tray-Icon mit Statuspunkt (grün = läuft, orange = kein Timer in Arbeitszeit, grau = außerhalb).</summary>
    public sealed class TrayIcon : IDisposable
    {
        readonly NotifyIcon _icon;
        readonly Bitmap _base;
        TrayState? _state;
        Icon? _current;
        Color _runColor = Color.FromArgb(0x1F, 0xC4, 0x6A);
        Color _idleColor = Color.FromArgb(0xF2, 0xA0, 0x2A);

        public event Action? LeftClick;
        public ContextMenuStrip Menu { get; } = new();

        public TrayIcon()
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/TimeTrack.ico"));
            using (var ico = new Icon(res.Stream, 64, 64)) _base = ico.ToBitmap();

            _icon = new NotifyIcon { Visible = true, Text = "TimeTrack", ContextMenuStrip = Menu };
            _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) LeftClick?.Invoke(); };
            SetState(TrayState.Idle);
        }

        public void SetTooltip(string text) =>
            _icon.Text = text.Length > 120 ? text.Substring(0, 120) : text;

        /// <summary>Punktfarben ändern (eigene Farben aus den Einstellungen) und das Icon neu zeichnen.</summary>
        public void SetColors(Color running, Color idle)
        {
            if (running == _runColor && idle == _idleColor) return;
            _runColor = running;
            _idleColor = idle;
            if (_state is { } s) { _state = null; SetState(s); }
        }

        public void SetState(TrayState state)
        {
            if (_state == state) return;
            _state = state;
            var old = _current;
            _current = Render(state);
            _icon.Icon = _current;
            if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
        }

        Icon Render(TrayState state)
        {
            const int s = 64;
            using var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (state == TrayState.Off)
                {
                    // Graustufen
                    var cm = new ColorMatrix(new[]
                    {
                        new[] { .3f, .3f, .3f, 0f, 0f },
                        new[] { .59f, .59f, .59f, 0f, 0f },
                        new[] { .11f, .11f, .11f, 0f, 0f },
                        new[] { 0f, 0f, 0f, 1f, 0f },
                        new[] { 0f, 0f, 0f, 0f, 1f },
                    });
                    using var ia = new ImageAttributes();
                    ia.SetColorMatrix(cm);
                    g.DrawImage(_base, new Rectangle(0, 0, s, s), 0, 0, s, s, GraphicsUnit.Pixel, ia);
                }
                else
                {
                    g.DrawImage(_base, 0, 0, s, s);
                    var dot = state == TrayState.Running ? _runColor : _idleColor;
                    using var white = new SolidBrush(Color.White);
                    using var fill = new SolidBrush(dot);
                    g.FillEllipse(white, 34, 34, 30, 30);
                    g.FillEllipse(fill, 39, 39, 20, 20);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
            if (_current != null) { DestroyIcon(_current.Handle); _current.Dispose(); }
            _base.Dispose();
            Menu.Dispose();
        }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);
    }
}
