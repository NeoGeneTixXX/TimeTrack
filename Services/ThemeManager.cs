using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using TimeTrack.Models;

namespace TimeTrack.Services
{
    /// <summary>Schaltet zwischen hellem und dunklem Design um (System, Hell, Dunkel) und setzt eigene Farben.</summary>
    public static class ThemeManager
    {
        static ResourceDictionary? _current;
        static AppColors _colors = new();
        public static bool IsDark { get; private set; }
        public static event Action? ThemeChanged;

        /// <summary>Punktfarben fürs Tray-Icon (läuft / noch nicht gestartet).</summary>
        public static Color TrayRunning => Parse(_colors.Running) ?? Color.FromRgb(0x1F, 0xC4, 0x6A);
        public static Color TrayIdle => Parse(_colors.Warning) ?? Color.FromRgb(0xF2, 0xA0, 0x2A);

        /// <param name="colors">Eigene Farben; null = die zuletzt gesetzten behalten.</param>
        public static void Apply(ThemeMode mode, AppColors? colors = null)
        {
            if (colors != null) _colors = colors.Clone();
            bool dark = mode switch
            {
                ThemeMode.Dark => true,
                ThemeMode.Light => false,
                _ => SystemUsesDarkTheme(),
            };
            IsDark = dark;
            var dict = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml")
            };
            ApplyColors(dict, dark);
            var merged = Application.Current.Resources.MergedDictionaries;
            _current ??= FindThemeDictionary(merged);
            if (_current != null) merged.Remove(_current);
            merged.Insert(0, dict);
            _current = dict;

            foreach (Window w in Application.Current.Windows) ApplyTitleBar(w);
            ThemeChanged?.Invoke();
        }

        // ---------- Eigene Farben ----------

        static readonly Color White = Colors.White, Black = Colors.Black;
        static readonly Color DarkCard = Color.FromRgb(0x1F, 0x22, 0x28);

        /// <summary>Überschreibt die Design-Pinsel; Hover-, Hintergrund- und Texttöne werden passend zu Hell/Dunkel abgeleitet.</summary>
        static void ApplyColors(ResourceDictionary d, bool dark)
        {
            if (Parse(_colors.Accent) is { } ac)
            {
                var main = dark ? Mix(ac, White, 0.25) : ac;
                d["Ac"] = Brush(main);
                d["AcHover"] = Brush(dark ? Mix(main, White, 0.15) : Mix(ac, Black, 0.12));
                d["AcBg"] = Brush(dark ? Mix(ac, DarkCard, 0.75) : Mix(ac, White, 0.88));
                d["AcTx"] = Brush(dark ? Mix(ac, White, 0.55) : Mix(ac, Black, 0.35));
                // Schrift auf Akzent-Buttons: die lesbarere von Weiß und Dunkel
                var onDark = Mix(ac, Black, 0.85);
                d["OnAc"] = Brush(Contrast(main, White) >= Contrast(main, onDark) ? White : onDark);
            }
            if (Parse(_colors.Warning) is { } wn)
            {
                d["Wn"] = Brush(dark ? Mix(wn, White, 0.25) : wn);
                d["WnBg"] = Brush(dark ? Mix(wn, DarkCard, 0.75) : Mix(wn, White, 0.88));
                d["WnTx"] = Brush(dark ? Mix(wn, White, 0.55) : Mix(wn, Black, 0.35));
            }
            if (Parse(_colors.Running) is { } rn)
                d["Run"] = Brush(dark ? Mix(rn, White, 0.25) : rn);
        }

        public static Color? Parse(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return null; }
        }

        static SolidColorBrush Brush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));

        static double Luminance(Color c)
        {
            static double Lin(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        }

        static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        static ResourceDictionary? FindThemeDictionary(System.Collections.ObjectModel.Collection<ResourceDictionary> merged)
        {
            foreach (var d in merged)
            {
                var src = d.Source?.OriginalString ?? "";
                if (src.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                    src.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            return null;
        }

        public static bool SystemUsesDarkTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return false; }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Dunkle Titelleiste für normale Fenster (Windows 10 20H1+ / 11).</summary>
        public static void ApplyTitleBar(Window w)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            int on = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
        }
    }
}
