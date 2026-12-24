// Decides when something deserves a notification: low battery, lost connection, new devices, and data running out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Pocketbars
{
    class Watch
    {
        bool batterySaid, wasOn;
        DateTime offSince = DateTime.MinValue;

        /// <summary>True once when the battery falls to 20%, and again only after it has been charged.</summary>
        public bool BatteryLow(double percent, bool charging)
        {
            if (charging || percent > 25) batterySaid = false;
            if (charging || percent <= 0 || percent > 20 || batterySaid) return false;
            return batterySaid = true;
        }

        /// <summary>True once when the internet has been gone for 15 seconds without anyone asking for it.</summary>
        public bool Dropped(DateTime utc, bool on, bool expected)
        {
            if (on || expected) { wasOn = on; offSince = DateTime.MinValue; return false; }
            if (!wasOn) return false;
            if (offSince == DateTime.MinValue) offSince = utc;
            if ((utc - offSince).TotalSeconds < 15) return false;
            wasOn = false;
            return true;
        }

        /// <summary>The router is out of reach, so nothing is known about its connection.</summary>
        public void Lost() { wasOn = false; offSince = DateTime.MinValue; }
    }

    /// <summary>The router's monthly counter at the start of each day. It also counts while the app is closed, so the pace is right even then.</summary>
    class Counters
    {
        /// <summary>By local date: time of the reading (UTC ticks) and bytes.</summary>
        public readonly SortedDictionary<DateTime, double[]> Days = new SortedDictionary<DateTime, double[]>();

        public void Add(DateTime utc, double bytes)
        {
            if (Days.Values.Any(v => v[1] > bytes)) Days.Clear(); // a new month, or reset by hand
            DateTime day = DateTime.SpecifyKind(utc.ToLocalTime().Date, DateTimeKind.Unspecified);
            if (!Days.ContainsKey(day)) Days[day] = new[] { utc.Ticks, bytes };
            foreach (DateTime old in Days.Keys.Where(d => (day - d).TotalDays > 7 || d > day).ToList()) Days.Remove(old);
        }

        /// <summary>Bytes per day over the last week at most, or -1 before a full day has been seen.</summary>
        public double Pace(DateTime utc, double bytes)
        {
            foreach (double[] v in Days.Values)
            {
                double days = (utc.Ticks - v[0]) / TimeSpan.TicksPerDay;
                if (days >= 1 && bytes >= v[1]) return (bytes - v[1]) / days;
            }
            return -1;
        }

        /// <summary>The next date on which the month starts, for a start day from 1 to 31.</summary>
        public static DateTime NextStart(DateTime today, int day)
        {
            Func<DateTime, DateTime> on = m => new DateTime(m.Year, m.Month, Math.Min(Math.Max(1, day), DateTime.DaysInMonth(m.Year, m.Month)));
            return on(today) > today.Date ? on(today) : on(new DateTime(today.Year, today.Month, 1).AddMonths(1));
        }
    }

    partial class Shell
    {
        readonly Watch watch = new Watch();
        readonly Counters counters = new Counters();
        readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime dataWarned = DateTime.MinValue;
        bool offByUser;
        string lastWarning;

        void Warn(string kind, string title, string text)
        {
            if (settings.Quiet.Contains(kind)) return;
            lastWarning = title + ": " + text;
            tray.Notify(title, text);
        }

        void CheckWarnings(Dictionary<string, string> s)
        {
            DateTime now = DateTime.UtcNow;
            double percent = Format.Number(V(s, "battery_vol_percent")), used = MonthBytes(s), limit = LimitBytes(s);
            if (watch.BatteryLow(percent, V(s, "battery_charging") == "1")) Warn("battery", "Router battery is low", percent + "% left. Connect the charger soon.");
            if (connected) offByUser = false;
            if (watch.Dropped(now, connected, busy || offByUser)) Warn("drop", "No internet", "The router has lost its mobile connection.");
            if (busy || V(s, "flux_monthly_rx_bytes") == "") return;
            counters.Add(now, used);
            double pace = counters.Pace(now, used);
            DateTime end = MonthEnd(s);
            if (limit <= 0 || used >= limit || pace <= 0 || dataWarned == end || DateTime.Now.AddDays(Math.Min(9999, (limit - used) / pace)) >= end) return;
            dataWarned = end; // once a month is enough
            Warn("data", "Data may run out", PaceText(s));
        }

        /// <summary>Tells about devices never seen before. The first ones are taken as known.</summary>
        void CheckDevices(Dictionary<string, string> present)
        {
            bool first = known.Count == 0;
            List<string> added = present.Keys.Where(mac => known.Add(mac)).ToList();
            if (added.Count == 0) return;
            if (!first) Warn("device", "New device connected", string.Join(", ", added.Select(mac => present[mac] == "" ? "Unknown device" : present[mac])) + " joined your router for the first time.");
            // Remember them soon, but never write more than once a minute.
            if ((DateTime.UtcNow - historySaved).TotalMinutes >= 1) SaveHistory();
        }

        static double MonthBytes(Dictionary<string, string> s) { return Format.Number(V(s, "flux_monthly_rx_bytes")) + Format.Number(V(s, "flux_monthly_tx_bytes")); }
        static DateTime MonthEnd(Dictionary<string, string> s) { return Counters.NextStart(DateTime.Now, (int)Format.Number(V(s, "flux_clear_date"))); }
        static string Day(DateTime d) { return d.ToString("dddd d MMMM", CultureInfo.InvariantCulture); }

        /// <summary>What the last days say about the rest of the month.</summary>
        string PaceText(Dictionary<string, string> s)
        {
            double used = MonthBytes(s), limit = LimitBytes(s), pace = counters.Pace(DateTime.UtcNow, used);
            DateTime end = MonthEnd(s);
            if (pace < 0) return "Known after a day of use";
            double days = pace > 0 ? Math.Min(9999, (limit - used) / pace) : 9999;
            if (limit > 0 && used >= limit) return "The limit is reached";
            if (limit > 0 && DateTime.Now.AddDays(days) < end) return "Runs out on " + Day(DateTime.Now.AddDays(days)) + ", before the new month on " + Day(end);
            return "About " + Format.Size(used + pace * (end - DateTime.Now).TotalDays) + " by " + Day(end);
        }
    }
}
