// Look and building blocks: palette, custom-drawn controls and small layout helpers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace Pocketbars
{
    static class Palette
    {
        static readonly string[] Names = { "Surface", "SurfaceLow", "SurfaceContainer", "SurfaceHigh", "SurfaceHighest", "OnSurface", "OnSurfaceVariant", "Outline", "OutlineVariant",
            "Primary", "OnPrimary", "PrimaryContainer", "OnPrimaryContainer", "SecondaryContainer", "OnSecondaryContainer",
            "Tertiary", "TertiaryContainer", "OnTertiaryContainer", "Error", "ErrorContainer", "OnErrorContainer" };
        const string Light = "F5FBF6 EFF5F0 E9EFEA E3EAE5 DBE2DD 171D1A 3F4945 6F7975 BFC9C3 006B55 FFFFFF 80F8D2 002018 CDE9DC 072019 8F4C38 FFDBD1 3A0B01 BA1A1A FFDAD6 410002";
        const string Dark = "0F1512 171D1A 1B211E 252B28 303633 DEE4DF BFC9C3 89938E 3F4945 63DBB7 00382B 005140 80F8D2 344C42 CDE9DC FFB5A0 723523 FFDBD1 FFB4AB 93000A FFDAD6";

        public static bool IsDark { get; private set; }

        /// <summary>mode: "light", "dark" or anything else to follow Windows.</summary>
        public static void Apply(ResourceDictionary target, string mode)
        {
            IsDark = mode == "dark" || mode != "light" && ReadTheme("AppsUseLightTheme") == 0;
            string[] colours = (IsDark ? Dark : Light).Split(' ');
            for (int i = 0; i < Names.Length; i++)
            {
                SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colours[i]));
                b.Freeze();
                target[Names[i]] = b;
            }
        }

        public static int ReadTheme(string value)
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", value, 1);
            return v is int ? (int)v : 1;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void ColourTitleBar(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            int dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(h, 20, ref dark, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
            Color c = ((SolidColorBrush)Application.Current.Resources["SurfaceContainer"]).Color;
            int bgr = c.R | c.G << 8 | c.B << 16;
            DwmSetWindowAttribute(h, 35, ref bgr, 4); // DWMWA_CAPTION_COLOR, ignored before Windows 11
        }
    }

    /// <summary>A border whose corner radius can be animated.</summary>
    public class MorphBorder : Border
    {
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register("Radius", typeof(double), typeof(MorphBorder),
            new PropertyMetadata(0.0, (d, e) => ((Border)d).CornerRadius = new CornerRadius(Math.Max(0, (double)e.NewValue))));
        public double Radius { get { return (double)GetValue(RadiusProperty); } set { SetValue(RadiusProperty, value); } }
    }

    /// <summary>An endless animation that really ends. WPF lets one that is only taken off its property run on unseen until memory is cleaned up.</summary>
    class Loop
    {
        AnimationClock clock;

        public void Start(Action<AnimationClock> apply, double from, double to, double seconds)
        {
            Stop(apply);
            DoubleAnimation a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(a, 30); // half the usual rate looks the same here
            apply(clock = a.CreateClock());
        }

        public void Stop(Action<AnimationClock> apply)
        {
            if (clock == null) return;
            clock.Controller.Remove();
            apply(clock = null);
        }
    }

    /// <summary>The scalloped "cookie" shape behind the network name.</summary>
    public class Cookie : FrameworkElement
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(Cookie),
            new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Fill { get { return (Brush)GetValue(FillProperty); } set { SetValue(FillProperty, value); } }

        /// <summary>Follows the window: true while the user is working in it.</summary>
        public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register("Active", typeof(bool), typeof(Cookie),
            new PropertyMetadata(false, (d, e) => ((Cookie)d).Turn()));

        readonly RotateTransform turn = new RotateTransform();
        readonly Loop loop = new Loop();
        bool spinning;

        public Cookie()
        {
            RenderTransform = turn;
            RenderTransformOrigin = new Point(0.5, 0.5);
            SetBinding(ActiveProperty, new System.Windows.Data.Binding("IsActive") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Window), 1), FallbackValue = false });
            IsVisibleChanged += delegate { Turn(); };
        }

        /// <summary>Turns only while it is seen in the active window. Otherwise it would redraw all day, even with the window closed.</summary>
        public bool Turning { get; private set; }

        void Turn()
        {
            bool go = spinning && IsVisible && (bool)GetValue(ActiveProperty) && SystemParameters.ClientAreaAnimation;
            if (go == Turning) return;
            Turning = go;
            double at = turn.Angle % 360;
            turn.Angle = at; // where it stands still, and where it goes on
            Action<AnimationClock> apply = c => turn.ApplyAnimationClock(RotateTransform.AngleProperty, c);
            if (go) loop.Start(apply, at, at + 360, 9); else loop.Stop(apply);
        }

        public bool Spinning
        {
            set { spinning = value; Turn(); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            const int lobes = 9, steps = 240;
            double r = Math.Min(ActualWidth, ActualHeight) / 2, cx = ActualWidth / 2, cy = ActualHeight / 2;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                for (int i = 0; i < steps; i++)
                {
                    double a = i * 2 * Math.PI / steps, q = r * (0.94 + 0.06 * Math.Cos(lobes * a));
                    Point p = new Point(cx + q * Math.Sin(a), cy - q * Math.Cos(a));
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, false, true);
                }
            }
            dc.DrawGeometry(Fill, null, g);
        }
    }

    /// <summary>Wavy progress line. A negative value means "busy, length unknown".</summary>
    public class WavyProgress : FrameworkElement
    {
        static readonly DependencyProperty PhaseProperty = DependencyProperty.Register("Phase", typeof(double), typeof(WavyProgress),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(WavyProgress),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }

        public WavyProgress()
        {
            Height = 14;
            // Animate only while visible so an idle window costs nothing.
            Loop loop = new Loop();
            Action<AnimationClock> apply = c => ApplyAnimationClock(PhaseProperty, c);
            IsVisibleChanged += delegate { if (IsVisible && SystemParameters.ClientAreaAnimation) loop.Start(apply, 0, 1, 1.6); else loop.Stop(apply); };
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, mid = ActualHeight / 2, phase = (double)GetValue(PhaseProperty);
            if (w < 12) return;
            Pen active = Line("Primary"), rest = Line("OutlineVariant");
            double from = 3, to;
            if (Value < 0) { double span = w * 0.4; from = Math.Max(3, (w + span) * phase - span); to = Math.Min(w - 3, (w + span) * phase); }
            else to = 3 + (w - 6) * Math.Min(1, Value);
            if (from > 12) dc.DrawLine(rest, new Point(3, mid), new Point(from - 9, mid));
            if (to < w - 12) dc.DrawLine(rest, new Point(to + 9, mid), new Point(w - 3, mid));
            if (to <= from) return;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                bool first = true;
                for (double x = from; x <= to; x += 1.5)
                {
                    Point p = new Point(x, mid + 3 * Math.Sin((x / 26 - phase) * 2 * Math.PI));
                    if (first) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                    first = false;
                }
            }
            dc.DrawGeometry(null, active, g);
        }

        static Pen Line(string brush)
        {
            return new Pen((Brush)Application.Current.Resources[brush], 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        }
    }

    /// <summary>Five rising bars.</summary>
    public class SignalBars : FrameworkElement
    {
        int level = -1;
        public int Level { set { if (value != level) { level = value; InvalidateVisual(); } } }

        protected override void OnRender(DrawingContext dc)
        {
            double gap = 4, bw = (ActualWidth - gap * 4) / 5;
            for (int i = 0; i < 5; i++)
            {
                double h = ActualHeight * (0.32 + 0.17 * i);
                dc.DrawRoundedRectangle((Brush)Application.Current.Resources[i < level ? "Primary" : "OutlineVariant"], null, new Rect(i * (bw + gap), ActualHeight - h, bw, h), bw / 2.2, bw / 2.2);
            }
        }
    }

    class Choice
    {
        public readonly string Name, Value;
        public Choice(string name, string value) { Name = name; Value = value; }
        public override string ToString() { return Name; }
    }

    /// <summary>One choice out of a few, shown as a connected button group.</summary>
    class Segments : WrapPanel
    {
        static int groups;
        public Action<string> Picked;
        string shown;

        public Segments(string name, params Choice[] choices)
        {
            AutomationProperties.SetName(this, name);
            string group = "seg" + groups++;
            foreach (Choice c in choices) Add(c, group);
        }

        void Add(Choice c, string group)
        {
            RadioButton b = new RadioButton { Content = c.Name, Tag = c.Value, GroupName = group };
            b.SetResourceReference(StyleProperty, "Segment");
            // Click only fires for the user, never when code selects a value.
            b.Click += delegate { string old = shown; shown = c.Value; if (old != c.Value && Picked != null) Picked(c.Value); };
            Children.Add(b);
        }

        public string Value
        {
            get { return shown; }
            set
            {
                shown = value;
                foreach (RadioButton b in Children) b.IsChecked = (string)b.Tag == value;
            }
        }
    }

    /// <summary>A drop-down that reports only choices made by the user.</summary>
    class Picker : ComboBox
    {
        public Action<string> Picked;
        bool setting;

        public Picker(string name, params Choice[] choices)
        {
            SetResourceReference(StyleProperty, typeof(ComboBox));
            AutomationProperties.SetName(this, name);
            foreach (Choice c in choices) Items.Add(c);
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
            base.OnSelectionChanged(e);
            if (!setting && SelectedItem != null && Picked != null) Picked(Value);
        }

        public string Value
        {
            get { Choice c = SelectedItem as Choice; return c == null ? "" : c.Value; }
            set
            {
                if (IsDropDownOpen) return;
                Choice match = Items.Cast<Choice>().FirstOrDefault(c => c.Value == value);
                if (match == null && !string.IsNullOrEmpty(value)) Items.Add(match = new Choice(value, value)); // show unknown firmware values instead of guessing
                setting = true;
                SelectedItem = match;
                setting = false;
            }
        }
    }

    static class Ui
    {
        public static TextBlock Text(string text, string style)
        {
            TextBlock t = new TextBlock { Text = text };
            t.SetResourceReference(FrameworkElement.StyleProperty, style);
            return t;
        }

        public static T Paint<T>(T element, DependencyProperty property, string brush) where T : FrameworkElement
        {
            element.SetResourceReference(property, brush);
            return element;
        }

        public static StackPanel Stack(double gap, params UIElement[] children) { return Line(Orientation.Vertical, gap, children); }
        public static StackPanel Row(double gap, params UIElement[] children) { return Line(Orientation.Horizontal, gap, children); }

        static StackPanel Line(Orientation o, double gap, UIElement[] children)
        {
            StackPanel p = new StackPanel { Orientation = o };
            foreach (UIElement c in children)
            {
                if (c == null) continue;
                FrameworkElement f = c as FrameworkElement;
                if (p.Children.Count > 0 && f != null)
                    f.Margin = o == Orientation.Vertical ? new Thickness(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom) : new Thickness(f.Margin.Left + gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom);
                p.Children.Add(c);
            }
            return p;
        }

        public static WrapPanel Buttons(params UIElement[] buttons)
        {
            WrapPanel w = new WrapPanel();
            foreach (FrameworkElement b in buttons) Add(w, b);
            return w;
        }

        public static void Add(WrapPanel row, FrameworkElement button)
        {
            button.Margin = new Thickness(0, 0, 8, 6);
            row.Children.Add(button);
        }

        public static Border Card(params UIElement[] children)
        {
            Border b = new Border { CornerRadius = new CornerRadius(28), Padding = new Thickness(24, 20, 24, 20), Margin = new Thickness(0, 0, 0, 12), Child = Stack(12, children) };
            return Paint(b, Border.BackgroundProperty, "SurfaceContainer");
        }

        public static Button Button(string text, string style, Action click)
        {
            Button b = new Button { Content = text };
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
            b.Click += delegate { click(); };
            return b;
        }

        /// <summary>A line with a title, an optional explanation and a control on the right.</summary>
        public static Grid Item(string title, string hint, UIElement control)
        {
            Grid g = new Grid { MinHeight = 44 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel text = Stack(1, Text(title, "Body"), hint == null ? null : Text(hint, "Hint"));
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(0, 0, 20, 0);
            g.Children.Add(text);
            if (control != null)
            {
                Grid.SetColumn(control, 1);
                ((FrameworkElement)control).VerticalAlignment = VerticalAlignment.Center;
                if (AutomationProperties.GetName(control) == "" && !(control is Button) && !(control is Panel)) AutomationProperties.SetName(control, title);
                g.Children.Add(control);
            }
            return g;
        }

        public static StackPanel Field(string label, Control box)
        {
            AutomationProperties.SetName(box, label);
            return Stack(5, Text(label, "Hint"), box);
        }

        /// <summary>Fields next to each other with equal width.</summary>
        public static UniformGrid Columns(params UIElement[] children)
        {
            UniformGrid g = new UniformGrid { Rows = 1, Margin = new Thickness(-6, 0, -6, 0) };
            foreach (FrameworkElement c in children)
            {
                c.Margin = new Thickness(6, 0, 6, c.Margin.Bottom);
                g.Children.Add(c);
            }
            return g;
        }

        public static CheckBox Switch(bool on)
        {
            CheckBox c = new CheckBox { IsChecked = on };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            return c;
        }

        public static ResourceDictionary LoadTheme()
        {
            using (System.IO.Stream s = typeof(Ui).Assembly.GetManifestResourceStream("Theme.xaml"))
                return (ResourceDictionary)XamlReader.Load(s);
        }
    }

    static class Format
    {
        public static double Number(string s)
        {
            double d;
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        public static string Size(double bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (bytes >= 1024 && i < units.Length - 1) { bytes /= 1024; i++; }
            return bytes.ToString(i < 2 || bytes >= 100 ? "0" : "0.0") + " " + units[i];
        }

        public static string Duration(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min" : t.Minutes + " min";
        }

        /// <summary>Short network name for the badge and the tray icon: "5G", "4G+", "4G", "3G", "2G" or "" without service.</summary>
        public static string Generation(string networkType)
        {
            string t = networkType.ToUpperInvariant().Replace(' ', '_');
            if (t == "" || t.Contains("NO_SERVICE") || t.Contains("LIMITED")) return "";
            if (t.Contains("5G") || t.Contains("NR") || t.Contains("ENDC") || t == "SA" || t.Contains("NSA")) return "5G";
            if (t.Contains("LTE_CA") || t.Contains("LTE-CA") || t.Contains("4G+") || t.Contains("LTE_A") || t.Contains("LTE-A")) return "4G+";
            if (t.Contains("LTE") || t.Contains("4G")) return "4G";
            if (t.Contains("GSM") || t.Contains("GPRS") || t.Contains("EDGE") || t.Contains("2G")) return "2G";
            return "3G";
        }
    }
}
