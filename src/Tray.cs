// Notification-area icon: the network in coloured letters above signal bars, redrawn as they change.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ZteClient
{
    class Tray : IDisposable
    {
        readonly NotifyIcon icon = new NotifyIcon();
        readonly ToolStripMenuItem data = new ToolStripMenuItem("Disconnect mobile data");
        readonly ToolStripMenuItem status = new ToolStripMenuItem("Connecting...") { Enabled = false };
        IntPtr handle;
        string drawn;
        Action redraw;
        string style = "letters";
        /// <summary>"letters", "pill" or "pixel".</summary>
        public string Style { set { style = value; if (redraw != null) redraw(); } }

        public Tray(Action open, Action panel, Action toggleData, Action exit)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem first = new ToolStripMenuItem("Open", null, delegate { open(); });
            first.Font = new Font(first.Font, FontStyle.Bold);
            data.Click += delegate { toggleData(); };
            menu.Items.AddRange(new ToolStripItem[] { status, new ToolStripSeparator(), first, data, new ToolStripSeparator(), new ToolStripMenuItem("Exit", null, delegate { exit(); }) });
            icon.ContextMenuStrip = menu;
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) panel(); };
            icon.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) open(); };
            icon.BalloonTipClicked += delegate { open(); };
            Update("", 0, false, "ZTE Router - connecting", false);
        }

        public void Update(string generation, int level, bool connected, string tip, bool canToggle)
        {
            redraw = delegate { Update(generation, level, connected, tip, canToggle); };
            bool lightTaskbar = Palette.ReadTheme("SystemUsesLightTheme") == 1;
            int size = SystemInformation.SmallIconSize.Width;
            string key = style + generation + level + connected + lightTaskbar + size;
            if (key != drawn)
            {
                drawn = key;
                IntPtr old = handle;
                using (Bitmap b = Draw(size, generation, level, connected, lightTaskbar, style)) handle = b.GetHicon();
                icon.Icon = Icon.FromHandle(handle);
                if (old != IntPtr.Zero) DestroyIcon(old);
            }
            icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            status.Text = tip;
            data.Enabled = canToggle;
            data.Text = connected ? "Disconnect mobile data" : "Connect mobile data";
        }

        public bool Visible { get { return icon.Visible; } set { if (icon.Visible != value) icon.Visible = value; } }

        public void Notify(string title, string text) { icon.ShowBalloonTip(6000, title, text, ToolTipIcon.Info); }

        /// <summary>Mint for a good signal, amber for a weak one, red for a poor one, grey without a connection.</summary>
        static Color Tone(int level, bool connected, bool lightTaskbar)
        {
            if (!connected) return lightTaskbar ? Color.FromArgb(111, 121, 117) : Color.FromArgb(140, 150, 146);
            if (level >= 3) return lightTaskbar ? Color.FromArgb(0, 107, 84) : Color.FromArgb(99, 221, 184);
            if (level == 2) return lightTaskbar ? Color.FromArgb(138, 90, 0) : Color.FromArgb(255, 196, 87);
            return lightTaskbar ? Color.FromArgb(179, 38, 30) : Color.FromArgb(255, 138, 122);
        }

        static void Pill(Graphics g, Color color, float x, float y, float width, float height, float radius)
        {
            float d = radius * 2;
            using (SolidBrush brush = new SolidBrush(color))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + width - d, y, d, d, 270, 90);
                path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
                path.AddArc(x, y + height - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }

        public static Bitmap Draw(int size, string generation, int level, bool connected, bool lightTaskbar, string style = "letters")
        {
            Color tone = Tone(level, connected, lightTaskbar);
            Color faint = lightTaskbar ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255);
            Bitmap b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                // Everything sits on whole pixels to stay crisp in an icon of only 16 to 32 pixels.
                int gap = Math.Max(1, size / 16);
                if (style == "pixel")
                {
                    // Four rising bars like on a Pixel phone. The text fills the corner above the short bars, so little is hidden.
                    Bars(g, size, 4, (int)Math.Ceiling(level * 0.8), connected, tone, faint, 0.28, size);
                    if (generation != "") Corner(g, generation, lightTaskbar ? Color.FromArgb(24, 24, 24) : Color.White, size);
                    return b;
                }
                if (style == "pill")
                {
                    int flat = Math.Max(2, (int)Math.Round(size * 0.15)), badge = size - flat - gap, inset = Math.Max(1, (int)Math.Round(size * 0.1));
                    Pill(g, tone, 0, 0, size, badge, size * 0.2f);
                    Label(g, generation, lightTaskbar ? Color.White : Color.FromArgb(0, 20, 14), size, gap, inset, badge - inset * 2);
                    Bars(g, size, 5, level, connected, tone, faint, 1, flat);
                    return b;
                }
                int tallest = (int)Math.Round(size * 0.3);
                Label(g, generation, tone, size, 0, 0, size - tallest - gap);
                Bars(g, size, 5, level, connected, tone, faint, 0.2, tallest);
            }
            return b;
        }

        /// <summary>The network name in the top left corner, with a clear edge that keeps it apart from the bars behind it.</summary>
        static void Corner(Graphics g, string text, Color color, int size)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (FontFamily family = new FontFamily("Segoe UI"))
            using (SolidBrush brush = new SolidBrush(color))
            using (Pen edge = new Pen(Color.Transparent, Math.Max(2, size / 8f)) { LineJoin = LineJoin.Round })
            using (Matrix m = new Matrix())
            {
                path.AddString(text, family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF box = path.GetBounds();
                float scaleY = (float)Math.Round(size * 0.5) / box.Height, scaleX = Math.Min(scaleY, size * 0.78f / box.Width);
                m.Scale(scaleX, scaleY);
                m.Translate(-box.X, -box.Y);
                path.Transform(m);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawPath(edge, path);
                g.CompositingMode = CompositingMode.SourceOver;
                g.FillPath(brush, path);
            }
        }

        /// <summary>The network name, or a dash without one, as large as the space allows.</summary>
        static void Label(Graphics g, string text, Color color, int size, int side, int top, int height)
        {
            if (text == "")
            {
                int dash = Math.Max(2, size / 8);
                Pill(g, color, size * 0.25f, top + (height - dash) / 2, size * 0.5f, dash, dash / 2f);
                return;
            }
            using (GraphicsPath path = new GraphicsPath())
            using (FontFamily family = new FontFamily("Segoe UI"))
            using (SolidBrush brush = new SolidBrush(color))
            using (Matrix m = new Matrix())
            {
                path.AddString(text, family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF box = path.GetBounds();
                float scaleY = height / box.Height, scaleX = Math.Min(scaleY, (size - side * 2) / box.Width);
                m.Translate((size - box.Width * scaleX) / 2, top);
                m.Scale(scaleX, scaleY);
                m.Translate(-box.X, -box.Y);
                path.Transform(m);
                g.FillPath(brush, path);
            }
        }

        /// <summary>Signal bars along the bottom, from "lowest" (a share of the tallest) up to the tallest.</summary>
        static void Bars(Graphics g, int size, int count, int level, bool connected, Color on, Color off, double lowest, int tallest)
        {
            int gap = Math.Max(1, size / 16), bar = (size - gap * (count - 1)) / count, left = (size - bar * count - gap * (count - 1)) / 2;
            for (int i = 0; i < count; i++)
            {
                int height = Math.Max(2, (int)Math.Round(tallest * (lowest + (1 - lowest) * i / (count - 1))));
                Pill(g, i < level && connected ? on : off, left + i * (bar + gap), size - height, bar, height, Math.Min(bar, height) * 0.35f);
            }
        }
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            if (handle != IntPtr.Zero) DestroyIcon(handle);
        }
    }
}
