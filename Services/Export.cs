using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TimeTrack.Services
{
    public record SummaryLine(string Activity, string Comment, double Hours);

    /// <summary>Wochenzusammenfassung im Format der Kapa-Planung (Blatt "Planung").</summary>
    public static class Export
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

        public static List<SummaryLine> Summarize(Tracker t, int isoYear, int week)
        {
            var from = Tracker.WeekStart(isoYear, week);
            var to = from.AddDays(7);
            var step = t.Settings.RoundingHours > 0 ? t.Settings.RoundingHours : 0.01;
            return t.Data.Entries
                .Where(e => e.Start < to && (e.End ?? DateTime.Now) > from)
                .GroupBy(e => (e.Activity, Comment: e.Comment.Trim()))
                .Select(g =>
                {
                    var hours = g.Sum(e => t.Net(e, from, to).TotalHours);
                    var rounded = Math.Round(hours / step, MidpointRounding.AwayFromZero) * step;
                    return new SummaryLine(g.Key.Activity, g.Key.Comment, Math.Round(rounded, 2));
                })
                .Where(l => l.Hours > 0)
                .OrderBy(l => l.Activity, StringComparer.Ordinal)
                .ThenBy(l => l.Comment, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public static string FormatHours(double h) => h.ToString("0.##", De);

        /// <summary>Tabulator-getrennt ohne Kopfzeile – direkt in Excel einfügbar.</summary>
        public static string ToClipboardText(IEnumerable<SummaryLine> lines, string name, int isoYear, int week)
        {
            var sb = new StringBuilder();
            foreach (var l in lines)
                sb.Append(Clean(name)).Append('\t')
                  .Append(Clean(l.Activity)).Append('\t')
                  .Append(Clean(l.Comment)).Append('\t')
                  .Append(isoYear).Append('\t')
                  .Append(week).Append('\t')
                  .Append(FormatHours(l.Hours)).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// Dieselben Zeilen als HTML-Tabelle im Zwischenablage-Format CF_HTML (UTF-8-Bytes).
        /// Excel bevorzugt dieses Format beim Einfügen – damit landen die Werte unabhängig von den
        /// "Text in Spalten"-Einstellungen sicher in den richtigen Spalten.
        /// </summary>
        public static byte[] ToClipboardHtml(IEnumerable<SummaryLine> lines, string name, int isoYear, int week)
        {
            static string Txt(string s) => "<td style=\"mso-number-format:'\\@'\">" + System.Net.WebUtility.HtmlEncode(Clean(s)) + "</td>";
            static string Num(double v, string shown) =>
                $"<td x:num=\"{v.ToString(CultureInfo.InvariantCulture)}\">{shown}</td>";

            var rows = new StringBuilder();
            foreach (var l in lines)
                rows.Append("<tr>")
                    .Append(Txt(name)).Append(Txt(l.Activity)).Append(Txt(l.Comment))
                    .Append(Num(isoYear, isoYear.ToString())).Append(Num(week, week.ToString()))
                    .Append(Num(l.Hours, FormatHours(l.Hours)))
                    .Append("</tr>");

            const string fragStart = "<!--StartFragment-->";
            const string fragEnd = "<!--EndFragment-->";
            var html = "<html xmlns:x=\"urn:schemas-microsoft-com:office:excel\"><head><meta charset=\"utf-8\"></head><body>" +
                       fragStart + "<table>" + rows + "</table>" + fragEnd + "</body></html>";

            // Kopf mit Byte-Offsets (Platzhalter fester Länge, danach ersetzen)
            const string headerTpl = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
            var headerLen = Encoding.UTF8.GetByteCount(string.Format(headerTpl, 0, 0, 0, 0));
            var htmlBytes = Encoding.UTF8.GetBytes(html);
            int startFrag = headerLen + Encoding.UTF8.GetByteCount(html.Substring(0, html.IndexOf(fragStart, StringComparison.Ordinal) + fragStart.Length));
            int endFrag = headerLen + Encoding.UTF8.GetByteCount(html.Substring(0, html.IndexOf(fragEnd, StringComparison.Ordinal)));
            var header = string.Format(headerTpl, headerLen, headerLen + htmlBytes.Length, startFrag, endFrag);

            var result = new byte[headerLen + htmlBytes.Length + 1]; // + abschließendes 0-Byte
            Encoding.UTF8.GetBytes(header, 0, header.Length, result, 0);
            Buffer.BlockCopy(htmlBytes, 0, result, headerLen, htmlBytes.Length);
            return result;
        }

        public static string ToCsv(IEnumerable<SummaryLine> lines, string name, int isoYear, int week)
        {
            var sb = new StringBuilder();
            sb.Append("Name;Tätigkeit;Kommentar;Jahr;KW;Stunden\r\n");
            foreach (var l in lines)
                sb.Append(Csv(name)).Append(';')
                  .Append(Csv(l.Activity)).Append(';')
                  .Append(Csv(l.Comment)).Append(';')
                  .Append(isoYear).Append(';')
                  .Append(week).Append(';')
                  .Append(FormatHours(l.Hours)).Append("\r\n");
            return sb.ToString();
        }

        static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace("\r", " ").Replace("\n", " ").Trim();

        static string Csv(string s)
        {
            s = Clean(s);
            return s.IndexOfAny(new[] { ';', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
