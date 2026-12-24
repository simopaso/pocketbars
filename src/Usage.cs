// Data use, signal and connected devices over time, and the graphs that show them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Pocketbars
{
    /// <summary>A pair of numbers for each minute (or hour) of the recent past. The router keeps no history, so this fills up while the app runs.</summary>
    class History
    {
        public const int Minutes = 60;
        readonly long slot;
        readonly int keep;
        readonly Dictionary<long, double[]> values = new Dictionary<long, double[]>();
        protected DateTime LastTime = DateTime.MinValue;

        public History(int minutesPerSlot = 1, int slotsToKeep = Minutes) { slot = minutesPerSlot * TimeSpan.TicksPerMinute; keep = slotsToKeep; }

        public void Record(DateTime utc, double a, double b)
        {
            long now = utc.Ticks / slot;
            double[] m;
            if (!values.TryGetValue(now, out m))
            {
                values[now] = m = new double[2];
                foreach (long old in values.Keys.Where(k => k <= now - keep || k > now).ToList()) values.Remove(old);
            }
            m[0] += a;
            m[1] += b;
        }

        public void Load(DateTime utc, double[] value) { values[utc.Ticks / slot] = value; }

        /// <summary>Everything that is kept, by start time (UTC).</summary>
        public IEnumerable<KeyValuePair<DateTime, double[]>> All() { return values.OrderBy(v => v.Key).Select(v => new KeyValuePair<DateTime, double[]>(new DateTime(v.Key * slot, DateTimeKind.Utc), v.Value)); }

        /// <summary>The last values, oldest first. Null where the app was not watching.</summary>
        public double[][] Last(DateTime utc, int count)
        {
            long now = utc.Ticks / slot;
            double[] m;
            return Enumerable.Range(0, count).Select(i => values.TryGetValue(now - count + 1 + i, out m) ? m : null).ToArray();
        }

        public double[][] LastHour(DateTime utc) { return Last(utc, Minutes); }
    }

    /// <summary>Bytes down and up per minute.</summary>
    class UsageHistory : History
    {
        double lastDown, lastUp;
        /// <summary>The same per hour, for two months.</summary>
        public readonly History Hours = new History(60, 24 * 62);

        /// <summary>Takes the router's running totals and records how much they grew.</summary>
        public void AddTotals(DateTime utc, double down, double up)
        {
            double seconds = (utc - LastTime).TotalSeconds, d = down - lastDown, u = up - lastUp;
            LastTime = utc; lastDown = down; lastUp = up;
            // Skip long gaps, a new month, and counters that were set by hand (faster than any mobile network).
            if (seconds > 0 && seconds <= 60 && d >= 0 && u >= 0 && d + u <= seconds * 1e9) { Record(utc, d, u); Hours.Record(utc, d, u); }
        }

        /// <summary>The next reading starts afresh, for example because the counters are being changed.</summary>
        public void Break() { LastTime = DateTime.MinValue; }
    }

    /// <summary>Signal strength in dBm, stored as sum and count.</summary>
    class SignalHistory : History
    {
        public readonly History Hours = new History(60, 24 * 62);
        public void Add(DateTime utc, double dbm) { if (dbm < 0) { Record(utc, dbm, 1); Hours.Record(utc, dbm, 1); } }
    }

    /// <summary>How often a device was connected when the app looked, stored as hits and looks.</summary>
    class PresenceHistory : History
    {
        public void Add(DateTime utc, bool connected) { Record(utc, connected ? 1 : 0, 1); }
    }

    /// <summary>Equal parts of a period side by side, usually sixty minutes; tells which one is under the mouse.</summary>
    abstract class HourGraph : FrameworkElement
    {
        protected double[][] Hour = new double[History.Minutes][];
        protected int Hover = -1;
        /// <summary>Room at the left edge for labels.</summary>
        public double Gutter;
        /// <summary>Called with the minute under the mouse (0 = oldest), or -1.</summary>
        public Action<int> Hovered;

        protected HourGraph()
        {
            MouseMove += (s, e) => Point(Math.Min(Hour.Length - 1, Math.Max(0, (int)((e.GetPosition(this).X - Gutter) / Math.Max(1, ActualWidth - Gutter) * Hour.Length))));
            MouseLeave += delegate { Point(-1); };
        }

        public double[][] Data { set { Hour = value; if (Hover >= Hour.Length) Hover = -1; InvalidateVisual(); } }

        void Point(int i)
        {
            if (i == Hover) return;
            Hover = i;
            InvalidateVisual();
            if (Hovered != null) Hovered(i);
        }

        protected static Brush Brush(string name) { return (Brush)Application.Current.Resources[name]; }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }
    }

    /// <summary>One bar per minute: downloads rise above the line, uploads hang below it, both on the same scale.</summary>
    class UsageGraph : HourGraph
    {
        double topDown, topUp;

        /// <summary>The busiest minute the scale must hold. Graphs shown together share it, so they can be compared.</summary>
        public void Scale(double down, double up) { topDown = down; topUp = up; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            const double gap = 2;
            double w = ActualWidth, h = ActualHeight, step = w / Hour.Length, bar = Math.Min(28, Math.Max(2, step - 3)), room = Math.Min(14, h / 4);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // so the mouse is noticed between bars
            double down = Math.Max(1, topDown), up = Math.Max(1, topUp);
            // A quiet direction still gets a little room.
            double line = Math.Round(Math.Min(h - room, Math.Max(room, h * down / (down + up)))), scale = Math.Min((line - gap) / down, (h - line - gap) / up);
            Brush rest = Brush("OutlineVariant"), primary = Brush("Primary"), tertiary = Brush("Tertiary");
            for (int i = 0; i < Hour.Length; i++)
            {
                double x = i * step + (step - bar) / 2, r = bar / 2;
                if (Hover >= 0) dc.PushOpacity(i == Hover ? 1 : 0.4);
                if (Hour[i] == null) dc.DrawRoundedRectangle(rest, null, new Rect(x, line - 1, bar, 2), 1, 1);
                else
                {
                    double a = Math.Max(2, Hour[i][0] * scale), b = Math.Max(2, Hour[i][1] * scale);
                    dc.DrawRoundedRectangle(primary, null, new Rect(x, line - gap / 2 - a, bar, a), Math.Min(r, a / 2), Math.Min(r, a / 2));
                    dc.DrawRoundedRectangle(tertiary, null, new Rect(x, line + gap / 2, bar, b), Math.Min(r, b / 2), Math.Min(r, b / 2));
                }
                if (Hover >= 0) dc.Pop();
            }
        }
    }

    /// <summary>Signal strength as a line on a fixed scale, broken where the app was not watching.</summary>
    class SignalGraph : HourGraph
    {
        const double Top = -70, Bottom = -125;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, step = (w - Gutter) / Hour.Length;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            Func<double, double> y = dbm => Math.Round(4 + (h - 8) * (Top - Math.Min(Top, Math.Max(Bottom, dbm))) / (Top - Bottom), 1);
            Pen grid = new Pen(Brush("OutlineVariant"), 1);
            foreach (KeyValuePair<double, string> mark in new Dictionary<double, string> { { -90, "Good" }, { -110, "Weak" } })
            {
                double at = Math.Round(y(mark.Key)) + 0.5;
                dc.DrawLine(grid, new Point(Gutter, at), new Point(w, at));
                FormattedText t = new FormattedText(mark.Value, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.Resources["TextFont"], FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Brush("OnSurfaceVariant"), 1);
                dc.DrawText(t, new Point(0, at - t.Height / 2));
            }
            Brush primary = Brush("Primary");
            Pen pen = new Pen(primary, 2.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            Func<int, Point> at2 = i => new Point(Gutter + (i + 0.5) * step, y(Hour[i][0] / Hour[i][1]));
            for (int i = 0; i < Hour.Length; i++)
            {
                if (Hour[i] == null) continue;
                int from = i;
                while (i + 1 < Hour.Length && Hour[i + 1] != null) i++;
                StreamGeometry curve = new StreamGeometry(), area = new StreamGeometry();
                using (StreamGeometryContext c = curve.Open()) { c.BeginFigure(at2(from), false, false); for (int k = from; k <= i; k++) c.LineTo(at2(k), true, true); }
                using (StreamGeometryContext c = area.Open()) { c.BeginFigure(new Point(at2(from).X, h), true, true); for (int k = from; k <= i; k++) c.LineTo(at2(k), false, false); c.LineTo(new Point(at2(i).X, h), false, false); }
                dc.PushOpacity(0.12);
                dc.DrawGeometry(primary, null, area);
                dc.Pop();
                dc.DrawGeometry(null, pen, curve);
                if (from == i) dc.DrawEllipse(primary, null, at2(i), 2.5, 2.5);
            }
            if (Hover < 0 || Hour[Hover] == null) return;
            dc.DrawLine(new Pen(Brush("Outline"), 1), new Point(at2(Hover).X, 0), new Point(at2(Hover).X, h));
            dc.DrawEllipse(primary, new Pen(Brush("SurfaceContainer"), 2), at2(Hover), 5, 5);
        }
    }

    /// <summary>A thick stretch while a device was connected, a thin line while it was away, dashes where the app was not watching.</summary>
    class PresenceGraph : HourGraph
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, step = w / Hour.Length, mid = h / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            Brush rest = Brush("OutlineVariant"), primary = Brush("Primary");
            Func<int, int> kind = k => Hour[k] == null ? 0 : Hour[k][0] == 0 ? 1 : 2;
            for (int i = 0; i < Hour.Length; i++)
            {
                int from = i, is_ = kind(i);
                while (is_ != 0 && i + 1 < Hour.Length && kind(i + 1) == is_) i++;
                double thick = is_ == 2 ? 10 : 2;
                dc.DrawRoundedRectangle(is_ == 2 ? primary : rest, null, new Rect(from * step + 1.5, mid - thick / 2, (i - from + 1) * step - 3, thick), thick / 2, thick / 2);
            }
            if (Hover >= 0) dc.DrawRoundedRectangle(Brush("OnSurface"), null, new Rect((Hover + 0.5) * step - 1, 0, 2, h), 1, 1);
        }
    }
}