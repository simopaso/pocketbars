// Keeps the history on this PC, so the graphs survive a restart, and groups it into days, weeks and months.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Pocketbars
{
    /// <summary>The four periods a graph can show, each cut into equal parts.</summary>
    static class Period
    {
        public static double[][] Read(string period, History minutes, History hours, DateTime utc)
        {
            if (period == "hour") return minutes.Last(utc, 60);
            if (period == "day") return hours.Last(utc, 24);
            double[][] days = new double[period == "week" ? 7 : 30][];
            DateTime today = utc.ToLocalTime().Date;
            foreach (KeyValuePair<DateTime, double[]> x in hours.All())
            {
                int i = days.Length - 1 - (int)Math.Round((today - x.Key.ToLocalTime().Date).TotalDays);
                if (i < 0 || i >= days.Length) continue;
                if (days[i] == null) days[i] = new double[2];
                days[i][0] += x.Value[0];
                days[i][1] += x.Value[1];
            }
            return days;
        }

        /// <summary>Name of one part, for example "14:05", "14:00" or "Thu 24 Dec".</summary>
        public static string Name(string period, int part, int parts)
        {
            int back = parts - 1 - part;
            if (period == "hour") return DateTime.Now.AddMinutes(-back).ToString("t");
            if (period == "day") return DateTime.Now.AddHours(-back).ToString("HH") + ":00";
            return DateTime.Now.AddDays(-back).ToString("ddd d MMM", CultureInfo.InvariantCulture);
        }

        /// <summary>Captions for the left end, the middle and the right end.</summary>
        public static string[] Axis(string period)
        {
            if (period == "hour") return new[] { "60 min ago", "30 min ago", "Now" };
            if (period == "day") return new[] { "24 hours ago", "12 hours ago", "Now" };
            return new[] { Name(period, 0, period == "week" ? 7 : 30), "", "Today" };
        }

        /// <summary>Average use for each hour of the day, from the last 30 days. Null for hours never seen.</summary>
        public static double[][] TypicalDay(History hours, DateTime utc)
        {
            double[][] day = new double[24][];
            foreach (IGrouping<int, KeyValuePair<DateTime, double[]>> g in hours.All().Where(x => (utc - x.Key).TotalDays <= 30).GroupBy(x => x.Key.ToLocalTime().Hour))
                day[g.Key] = new[] { g.Average(x => x.Value[0]), g.Average(x => x.Value[1]) };
            return day;
        }
    }

    partial class Shell
    {
        static string HistoryFile { get { return Path.Combine(AppSettings.Folder, "history.txt"); } }
        /// <summary>The file normally stays well below 1 MB. This is a hard stop in case something unforeseen makes it grow.</summary>
        const long MaxHistoryBytes = 25 * 1024 * 1024;
        /// <summary>Everything is kept in memory and written twice an hour and on exit, to go easy on the disk.</summary>
        const int SaveEveryMinutes = 30, MaxKnown = 2000;
        DateTime historySaved = DateTime.UtcNow;

        /// <summary>One line per value: kind, time, two numbers. Holds MAC addresses of devices, so it stays in the user's own folder.</summary>
        void SaveHistory()
        {
            historySaved = DateTime.UtcNow;
            List<string> lines = new List<string>();
            Action<string, History> add = (kind, h) => lines.AddRange(h.All().Select(x => Line(kind, x.Key, x.Value)));
            // Most important first: if the size limit is ever reached, the rest is left out.
            lines.AddRange(known.Skip(Math.Max(0, known.Count - MaxKnown)).Select(mac => Line("known " + mac, DateTime.MinValue, new double[2])));
            foreach (KeyValuePair<DateTime, double[]> c in counters.Days) lines.Add(Line("counter", c.Key, c.Value));
            if (dataWarned != DateTime.MinValue) lines.Add(Line("warned", dataWarned, new double[2]));
            add("usage-hours", usage.Hours); add("usage", usage); add("signal-hours", signal.Hours); add("signal", signal); add("own", ownUsage); add("watched", watched);
            foreach (KeyValuePair<string, PresenceHistory> d in devices) add("device " + d.Key, d.Value);
            lines = Limit(lines, MaxHistoryBytes);
            try
            {
                Directory.CreateDirectory(AppSettings.Folder);
                // Written beside the old file first, so a crash cannot leave half a history.
                File.WriteAllLines(HistoryFile + ".new", lines);
                if (File.Exists(HistoryFile)) File.Replace(HistoryFile + ".new", HistoryFile, null);
                else File.Move(HistoryFile + ".new", HistoryFile);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Keeps lines from the start for as long as they fit.</summary>
        public static List<string> Limit(List<string> lines, long bytes)
        {
            return lines.TakeWhile(l => (bytes -= System.Text.Encoding.UTF8.GetByteCount(l) + 2) >= 0).ToList();
        }

        static string Line(string kind, DateTime at, double[] v)
        {
            return string.Join("\t", kind, at.Ticks.ToString(CultureInfo.InvariantCulture), v[0].ToString("R", CultureInfo.InvariantCulture), v[1].ToString("R", CultureInfo.InvariantCulture));
        }

        void LoadHistory()
        {
            string[] lines;
            try
            {
                FileInfo f = new FileInfo(HistoryFile);
                if (!f.Exists || f.Length > MaxHistoryBytes) return; // not something this app wrote; replaced at the next save
                lines = File.ReadAllLines(HistoryFile);
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            foreach (string line in lines)
            {
                string[] p = line.Split('\t');
                long ticks;
                if (p.Length != 4 || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) || ticks > DateTime.MaxValue.Ticks) continue; // a damaged line costs only itself
                DateTime at = new DateTime(ticks);
                double[] v = { Format.Number(p[2]), Format.Number(p[3]) };
                string[] kind = p[0].Split(' ');
                switch (kind[0])
                {
                    case "usage": usage.Load(at, v); break;
                    case "usage-hours": usage.Hours.Load(at, v); break;
                    case "own": ownUsage.Load(at, v); break;
                    case "signal": signal.Load(at, v); break;
                    case "signal-hours": signal.Hours.Load(at, v); break;
                    case "watched": watched.Load(at, v); break;
                    case "counter": counters.Days[at] = v; break;
                    case "warned": dataWarned = at; break;
                    case "known": if (kind.Length == 2) known.Add(kind[1]); break;
                    case "device":
                        if (kind.Length != 2) break;
                        if (!devices.ContainsKey(kind[1])) devices[kind[1]] = new PresenceHistory();
                        devices[kind[1]].Load(at, v);
                        break;
                }
            }
        }
    }
}
