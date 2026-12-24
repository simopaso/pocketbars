// The small panel that opens from the notification-area icon.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Pocketbars
{
    partial class Shell
    {
        static readonly string[] PanelFields = { "flux_realtime_rx_thrpt", "flux_realtime_tx_thrpt", "network_net_select" };
        Window panel;
        Action<Dictionary<string, string>> panelShow;
        TextBlock panelNote;
        DateTime panelClosed;
        /// <summary>Fixed place for tests; normally the corner beside the notification area.</summary>
        Point? panelPlace = null;

        bool PanelOpen { get { return panel != null && panel.IsVisible; } }

        public void TogglePanel()
        {
            if (panel == null) BuildPanel();
            // Clicking the icon takes the focus first, which already closed an open panel.
            if (panel.IsVisible) { panel.Hide(); return; }
            if ((DateTime.UtcNow - panelClosed).TotalMilliseconds < 300) return;
            PanelNote("");
            panelShow(reachable ? last : null);
            panel.ShowActivated = panelPlace == null;
            panel.Show();
            PlacePanel();
            if (panelPlace == null) panel.Activate();
            Poll();
        }

        void PanelNote(string text)
        {
            panelNote.Text = text;
            panelNote.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void PlacePanel()
        {
            Rect area = SystemParameters.WorkArea;
            System.Drawing.Point mouse = System.Windows.Forms.Cursor.Position;
            bool top = mouse.Y < System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height / 2;
            Point p = panelPlace ?? new Point(area.Right - panel.ActualWidth - 12, top ? area.Top + 12 : area.Bottom - panel.ActualHeight - 12);
            panel.Left = p.X;
            panel.Top = p.Y;
        }

        void BuildPanel()
        {
            TextBlock provider = Ui.Text("", "Title"), state = Ui.Text("", "Hint"), strength = Ui.Text("", "Hint"), generation = Ui.Text("", "Headline"),
                down = Ui.Text("", "Body"), up = Ui.Text("", "Body"), battery = Ui.Text("", "Body"), data = Ui.Text("", "Body"), dataName = Ui.Text("", "Hint");
            SignalBars bars = new SignalBars { Width = 48, Height = 26 };
            generation.Margin = new Thickness(0, 0, 16, 0);
            generation.VerticalAlignment = VerticalAlignment.Center;
            StackPanel right = Ui.Stack(4, bars, strength);
            DockPanel head = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            DockPanel.SetDock(generation, Dock.Left);
            head.Children.Add(right);
            head.Children.Add(generation);
            head.Children.Add(Ui.Stack(2, provider, state));

            Func<UIElement, TextBlock, UIElement> cell = (name, value) => Ui.Stack(2, name, value);
            UIElement numbers = Ui.Stack(10, Ui.Columns(cell(Ui.Text("Download", "Hint"), down), cell(Ui.Text("Upload", "Hint"), up)), Ui.Columns(cell(Ui.Text("Battery", "Hint"), battery), cell(dataName, data)));

            UsageGraph graph = new UsageGraph { Height = 56 };
            Action refresh;
            StackPanel legend = UsageLegend(graph, "Data used", delegate { return usage.LastHour(DateTime.UtcNow); }, out refresh, null, null, "Last hour");

            Segments type = new Segments("Network type", new Choice("Auto", "54G"), new Choice("5G+4G", "5G_NSA"), new Choice("5G", "Only_5G"), new Choice("4G", "Only_LTE"));
            string oldType = "";
            type.Picked = v => { string back = oldType; oldType = v; Do("Network type changed", delegate { api.Set("SET_BEARER_PREFERENCE", "BearerPreference", v); }, null, delegate { type.Value = oldType = back; }); };
            Button toggle = Ui.Button("Connect", "Tonal", ToggleData);
            panelNote = Ui.Text("", "Hint");
            panelNote.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetLiveSetting(panelNote, AutomationLiveSetting.Polite);

            StackPanel all = Ui.Stack(14, head, numbers, Ui.Stack(6, legend, graph), type, Ui.Buttons(toggle, Ui.Button("Open app", "TextButton", delegate { panel.Hide(); Open(); })), panelNote);
            Border box = new Border { CornerRadius = new CornerRadius(28), Padding = new Thickness(22, 20, 22, 12), BorderThickness = new Thickness(1), Child = all };
            Ui.Paint(box, Border.BackgroundProperty, "SurfaceContainer");
            Ui.Paint(box, Border.BorderBrushProperty, "OutlineVariant");

            panelShow = s =>
            {
                refresh();
                bool there = s != null;
                foreach (Control c in new Control[] { toggle }) c.IsEnabled = there && !busy;
                type.IsEnabled = there && !busy;
                if (!there)
                {
                    provider.Text = "Router not reachable";
                    generation.Text = "\u2014";
                    state.Text = strength.Text = "";
                    down.Text = up.Text = battery.Text = data.Text = "\u2014";
                    dataName.Text = "This month";
                    bars.Level = 0;
                    return;
                }
                generation.Text = Or(Format.Generation(V(s, "network_type")), "\u2014");
                provider.Text = Or(Provider(s), "No network");
                state.Text = connected ? "Connected" : V(s, "ppp_status") == "ppp_connecting" ? "Connecting..." : "Mobile data is off";
                bars.Level = (int)Format.Number(V(s, "signalbar"));
                strength.Text = Dbm(s) == "" ? "" : Dbm(s) + " dBm";
                down.Text = Format.Size(Format.Number(V(s, "flux_realtime_rx_thrpt"))) + "/s";
                up.Text = Format.Size(Format.Number(V(s, "flux_realtime_tx_thrpt"))) + "/s";
                battery.Text = Or(V(s, "battery_vol_percent"), "\u2014") + "%" + (V(s, "battery_charging") == "1" ? BatteryState(s) == "Charging" ? ", charging" : ", protected" : "");
                double limit = LimitBytes(s), used = MonthBytes(s);
                dataName.Text = limit > 0 ? "Data left" : "Used this month";
                data.Text = Format.Size(limit > 0 ? Math.Max(0, limit - used) : used);
                toggle.Content = connected ? "Disconnect" : "Connect";
                if (busy || V(s, "network_net_select") == "") return;
                type.Value = oldType = V(s, "network_net_select");
            };

            panel = new Window { Title = "Pocketbars panel", Width = 380, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Content = box, FontSize = 14, UseLayoutRounding = true };
            panel.SetResourceReference(Control.FontFamilyProperty, "TextFont");
            panel.SetResourceReference(Control.ForegroundProperty, "OnSurface");
            panel.Deactivated += delegate { if (panel.IsVisible) { panelClosed = DateTime.UtcNow; panel.Hide(); } };
            panel.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) panel.Hide(); };
            panel.SizeChanged += delegate { if (panel.IsVisible) PlacePanel(); };
            panel.Closing += (s, e) => { if (!exiting) { e.Cancel = true; panel.Hide(); } };
        }
    }
}
