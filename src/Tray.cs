// Notification-area icon: network generation above signal bars, redrawn as they change.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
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

        public static Bitmap Draw(int size, string generation, int level, bool connected, bool lightTaskbar)
        {
            Color ink = lightTaskbar ? Color.FromArgb(24, 24, 24) : Color.White;
            Color faint = Color.FromArgb(90, ink);
            Bitmap b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Label fills the top of the icon, whatever its width.
                string label = generation == "" ? "--" : generation;
                float labelHeight = size * 0.56f;
                using (GraphicsPath path = new GraphicsPath())
                using (FontFamily family = new FontFamily("Segoe UI"))
                using (SolidBrush brush = new SolidBrush(connected ? ink : faint))
                {
                    path.AddString(label, family, (int)FontStyle.Bold, size, PointF.Empty, StringFormat.GenericTypographic);
                    RectangleF box = path.GetBounds();
                    float width = Math.Min(size, box.Width * labelHeight / Math.Max(box.Height, size * 0.5f));
                    float height = label == "--" ? size * 0.12f : labelHeight;
                    using (Matrix m = new Matrix())
                    {
                        m.Translate((size - width) / 2, label == "--" ? size * 0.25f : 0);
                        m.Scale(width / box.Width, height / box.Height);
                        m.Translate(-box.X, -box.Y);
                        path.Transform(m);
                    }
                    g.FillPath(brush, path);
                }
                // Whole-pixel bars stay crisp at 16 px.
                g.SmoothingMode = SmoothingMode.None;
                int gap = Math.Max(1, size / 16), bar = (size - gap * 4) / 5, left = (size - bar * 5 - gap * 4) / 2, tallest = Math.Max(5, (int)(size * 0.36));
                for (int i = 0; i < 5; i++)
                {
                    int h = Math.Max(1, (int)Math.Round(tallest * (i + 1) / 5.0));
                    using (SolidBrush brush = new SolidBrush(i < level && connected ? ink : faint))
                        g.FillRectangle(brush, left + i * (bar + gap), size - h, bar, h);
                }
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
