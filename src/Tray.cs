// Notification-area icon: the network in a coloured badge above signal bars, redrawn as they change.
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

        public Tray(Action open, Action toggleData, Action exit)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem first = new ToolStripMenuItem("Open", null, delegate { open(); });
            first.Font = new Font(first.Font, FontStyle.Bold);
            data.Click += delegate { toggleData(); };
            menu.Items.AddRange(new ToolStripItem[] { status, new ToolStripSeparator(), first, data, new ToolStripSeparator(), new ToolStripMenuItem("Exit", null, delegate { exit(); }) });
            icon.ContextMenuStrip = menu;
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) open(); };
            icon.BalloonTipClicked += delegate { open(); };
            Update("", 0, false, "ZTE Router - connecting", false);
        }

        public void Update(string generation, int level, bool connected, string tip, bool canToggle)
        {
            bool lightTaskbar = Palette.ReadTheme("SystemUsesLightTheme") == 1;
            int size = SystemInformation.SmallIconSize.Width;
            string key = generation + level + connected + lightTaskbar + size;
            if (key != drawn)
            {
                drawn = key;
                IntPtr old = handle;
                using (Bitmap b = Draw(size, generation, level, connected, lightTaskbar)) handle = b.GetHicon();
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

        public static Bitmap Draw(int size, string generation, int level, bool connected, bool lightTaskbar)
        {
            Color tone = Tone(level, connected, lightTaskbar);
            Color ink = lightTaskbar ? Color.White : connected ? Color.FromArgb(0, 40, 30) : Color.FromArgb(30, 34, 32);
            Color faint = lightTaskbar ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(70, 255, 255, 255);
            Bitmap b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                // Badge and bars sit on whole pixels so they stay crisp at 16 px.
                int badge = (int)Math.Round(size * 0.65), textHeight = (int)Math.Round(size * 0.43);
                Pill(g, tone, 0, 0, size, badge, size * 0.25f);
                if (generation == "")
                {
                    int dash = Math.Max(2, size / 8);
                    Pill(g, ink, size * 0.3f, (badge - dash) / 2, size * 0.4f, dash, dash / 2f);
                }
                else
                    using (GraphicsPath path = new GraphicsPath())
                    using (FontFamily family = new FontFamily("Segoe UI"))
                    using (SolidBrush brush = new SolidBrush(ink))
                    using (Matrix m = new Matrix())
                    {
                        path.AddString(generation, family, (int)FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                        RectangleF box = path.GetBounds();
                        float scaleY = textHeight / box.Height, scaleX = Math.Min(scaleY, size * 0.78f / box.Width);
                        m.Translate((size - box.Width * scaleX) / 2, (badge - textHeight) / 2f);
                        m.Scale(scaleX, scaleY);
                        m.Translate(-box.X, -box.Y);
                        path.Transform(m);
                        g.FillPath(brush, path);
                    }
                int gap = Math.Max(1, size / 16), bar = (size - gap * 4) / 5, left = (size - bar * 5 - gap * 4) / 2, height = (int)Math.Round(size * 0.25);
                for (int i = 0; i < 5; i++)
                    Pill(g, i < level && connected ? tone : faint, left + i * (bar + gap), size - height, bar, height, bar / 2f);
            }
            return b;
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
