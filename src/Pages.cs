// Page list, shared page helpers, and the Home, Network, Wi-Fi, Devices and Messages pages.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pocketbars
{
    partial class Shell
    {
        static readonly string[][] PageList =
        {
            new[] { "home", "Home", "\uE80F" },
            new[] { "network", "Network", "\uE774" },
            new[] { "wifi", "Wi-Fi", "\uE701" },
            new[] { "devices", "Devices", "\uE772" },
            new[] { "messages", "Messages", "\uE8BD" },
            new[] { "sim", "SIM and codes", "\uE8D7" },
            new[] { "data", "Data usage", "\uE9D2" },
            new[] { "power", "Power", "\uE945" },
            new[] { "router", "Router", "\uE968" },
            new[] { "radio", "Radio", "\uE9D9" },
            new[] { "app", "App settings", "\uE713" }
        };

        FrameworkElement Build(string id)
        {
            switch (id)
            {
                case "home": return HomePage();
                case "network": return NetworkPage();
                case "wifi": return WifiPage();
                case "devices": return DevicesPage();
                case "messages": return MessagesPage();
                case "sim": return SimPage();
                case "data": return DataPage();
                case "power": return PowerPage();
                case "router": return RouterPage();
                case "radio": return RadioPage();
                default: return AppPage();
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>A part of a page that appears once its data has been read. "build" gets a callback that reads it again.</summary>
        FrameworkElement Section<T>(Func<T> read, Func<T, Action, UIElement> build)
        {
            ContentControl host = new ContentControl { Focusable = false, MinHeight = 60, Margin = new Thickness(0) };
            Action reload = null;
            reload = delegate
            {
                Load(read, data => host.Content = build(data, reload), error =>
                    host.Content = Ui.Card(Ui.Text(error, "Body"), Ui.Button("Try again", "Tonal", reload)));
            };
            reload();
            return host;
        }

        /// <summary>Logs in if necessary and reads settings; without a login the router leaves many of them empty.</summary>
        Dictionary<string, string> Read(params string[] names)
        {
            api.EnsureLogin();
            return api.Get(names);
        }

        static void Merge(Dictionary<string, string> into, Dictionary<string, string> from) { foreach (string k in from.Keys) into[k] = from[k]; }

        /// <summary>A switch that applies at once and flips back if the router refuses.</summary>
        Grid Toggle(string title, string hint, bool on, Action<bool> set, Action done = null)
        {
            CheckBox box = Ui.Switch(on);
            box.Click += delegate
            {
                bool value = box.IsChecked == true;
                Do(title + (value ? " turned on" : " turned off"), delegate { set(value); }, done, delegate { box.IsChecked = !value; });
            };
            return Ui.Item(title, hint, box);
        }

        /// <summary>A switch stored by the router as "1"/"0" under the same name it is read with.</summary>
        Grid Toggle(string title, string hint, Dictionary<string, string> d, string goformId, string key)
        {
            return Toggle(title, hint, V(d, key) == "1", on => api.Set(goformId, key, on ? "1" : "0"));
        }

        /// <summary>The router says "charging" whenever the charger is connected, even while battery protection holds the charge back at about 80%.</summary>
        public static string BatteryState(Dictionary<string, string> s)
        {
            if (V(s, "battery_charging") != "1") return "On battery";
            return V(s, "battery_protection") == "1" && Format.Number(V(s, "battery_vol_percent")) >= 80 ? "Plugged in, protected" : "Charging";
        }

        static string Or(string value, string fallback) { return value == "" ? fallback : value; }

        static Grid Fact(string name, string value)
        {
            TextBox t = new TextBox { Text = Or(value, "\u2014"), IsReadOnly = true, BorderThickness = new Thickness(0), MinHeight = 0, Padding = new Thickness(0), Background = Brushes.Transparent, TextAlignment = TextAlignment.Right };
            t.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate TargetType='TextBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><ScrollViewer x:Name='PART_ContentHost'/></ControlTemplate>");
            Grid g = Ui.Item(name, null, t);
            g.MinHeight = 28;
            return g;
        }

        static TextBlock Heading(string text) { return Ui.Text(text, "Title"); }

        static string Mask(string s) { return s.Length <= 4 ? s : new string('\u2022', s.Length - 4) + s.Substring(s.Length - 4); }

        // ---------------------------------------------------------------- Home

        FrameworkElement HomePage()
        {
            fields = new[] { "flux_realtime_rx_thrpt", "flux_realtime_tx_thrpt", "flux_monthly_time",
                "flux_data_volume_limit_switch", "flux_data_volume_limit_unit", "flux_data_volume_limit_size", "new_version_state", "simcard_roam" };

            // Hero: network generation in the scalloped badge
            Cookie cookie = new Cookie { Width = 176, Height = 176 };
            Ui.Paint(cookie, Cookie.FillProperty, "Primary");
            TextBlock generation = Ui.Text("", "Headline");
            generation.FontSize = 52;
            generation.HorizontalAlignment = HorizontalAlignment.Center;
            generation.VerticalAlignment = VerticalAlignment.Center;
            Ui.Paint(generation, TextBlock.ForegroundProperty, "OnPrimary");
            Grid badge = new Grid { Margin = new Thickness(0, 0, 28, 0) };
            badge.Children.Add(cookie);
            badge.Children.Add(generation);

            TextBlock provider = Ui.Text("Connecting to the router...", "Headline"), state = Ui.Text("", "Body"), strength = Ui.Text("", "Body");
            provider.FontSize = 30;
            SignalBars bars = new SignalBars { Width = 62, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            strength.VerticalAlignment = VerticalAlignment.Bottom;
            Button connect = Ui.Button("Connect", "Filled", ToggleData);
            connect.IsEnabled = false;
            StackPanel info = Ui.Stack(12, Ui.Stack(2, provider, state), Ui.Row(14, bars, strength), connect);
            info.VerticalAlignment = VerticalAlignment.Center;
            foreach (TextBlock t in new[] { provider, state, strength }) Ui.Paint(t, TextBlock.ForegroundProperty, "OnPrimaryContainer");
            DockPanel hero = new DockPanel();
            hero.Children.Add(badge);
            hero.Children.Add(info);
            Border heroCard = new Border { CornerRadius = new CornerRadius(40, 40, 40, 12), Padding = new Thickness(26), Margin = new Thickness(0, 0, 0, 12), Child = hero };
            Ui.Paint(heroCard, Border.BackgroundProperty, "PrimaryContainer");

            TextBlock down = Ui.Text("", "Value"), up = Ui.Text("", "Value"), battery = Ui.Text("", "Value"), charging = Ui.Text("", "Hint"),
                devices = Ui.Text("", "Value"), messages = Ui.Text("", "Value"), used = Ui.Text("", "Value"), usedHint = Ui.Text("", "Hint");
            WavyProgress quota = new WavyProgress { Visibility = Visibility.Collapsed };
            Border update = Ui.Card(Ui.Item("Router update available", "New software is ready to install.", Ui.Button("Open", "Tonal", delegate { GoTo("router"); })));
            update.Visibility = Visibility.Collapsed;

            onStatus.Add(s =>
            {
                string g = Format.Generation(V(s, "network_type"));
                int level = (int)Format.Number(V(s, "signalbar"));
                generation.Text = g == "" ? "\u2014" : g;
                Ui.Paint(cookie, Cookie.FillProperty, connected ? "Primary" : "Outline");
                cookie.Spinning = connected;
                provider.Text = Or(Provider(s), "No network");
                state.Text = V(s, "ppp_status") == "ppp_connecting" ? "Connecting..." : connected ? (V(s, "simcard_roam").StartsWith("Home", StringComparison.OrdinalIgnoreCase) || V(s, "simcard_roam") == "" ? "Connected" : "Connected, roaming") : "Mobile data is off";
                bars.Level = level;
                AutomationProperties.SetName(bars, "Signal " + level + " of 5");
                string dbm = Dbm(s);
                strength.Text = dbm == "" ? "" : dbm + " dBm";
                connect.IsEnabled = true;
                connect.Content = connected ? "Disconnect" : "Connect";
                down.Text = Format.Size(Format.Number(V(s, "flux_realtime_rx_thrpt"))) + "/s";
                up.Text = Format.Size(Format.Number(V(s, "flux_realtime_tx_thrpt"))) + "/s";
                battery.Text = Or(V(s, "battery_vol_percent"), "\u2014") + "%";
                charging.Text = BatteryState(s);
                devices.Text = Or(V(s, "wifi_access_sta_num"), "0");
                messages.Text = Or(V(s, "sms_unread_num"), "0");
                double bytes = Format.Number(V(s, "flux_monthly_rx_bytes")) + Format.Number(V(s, "flux_monthly_tx_bytes")), limit = LimitBytes(s);
                used.Text = Format.Size(bytes);
                usedHint.Text = (limit > 0 ? "of " + Format.Size(limit) + ", " : "") + "online " + Format.Duration(Format.Number(V(s, "flux_monthly_time")));
                quota.Visibility = limit > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (limit > 0) quota.Value = bytes / limit;
                string v = V(s, "new_version_state");
                update.Visibility = v == "1" || v == "version_has_new_critical_software" || v == "version_has_new_optional_software" ? Visibility.Visible : Visibility.Collapsed;
            });

            return Ui.Stack(0, heroCard, NewVersionCard(), update,
                Ui.Columns(Tile("Download", down, null, null), Tile("Upload", up, null, null), Tile("Battery", battery, charging, "power")),
                Ui.Columns(Tile("Wi-Fi devices", devices, null, "devices"), Tile("Unread messages", messages, null, "messages"), Tile("This month", used, Ui.Stack(4, usedHint, quota), "data")), UsageCard());
        }

        static DockPanel GraphHead(string title, UIElement legend)
        {
            DockPanel p = new DockPanel();
            DockPanel.SetDock(legend, Dock.Right);
            p.Children.Add(legend);
            p.Children.Add(Heading(title));
            return p;
        }

        static Grid HourAxis() { return Axis(Period.Axis("hour")); }

        static Grid Axis(string[] names)
        {
            Grid g = new Grid();
            for (int i = 0; i < 3; i++)
            {
                TextBlock t = Ui.Text(names[i], "Hint");
                t.HorizontalAlignment = new[] { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right }[i];
                g.Children.Add(t);
            }
            return g;
        }

        /// <summary>The period shown by the graphs that offer a choice.</summary>
        string period = "hour";

        /// <summary>A graph with its caption, a choice of period and an axis that follows it.</summary>
        Border PeriodCard(string title, UIElement legend, FrameworkElement graph, double gutter, Action refresh)
        {
            ContentControl axis = new ContentControl { Focusable = false, Margin = new Thickness(gutter, 0, 0, 0) };
            Action show = delegate { axis.Content = Axis(Period.Axis(period)); refresh(); };
            Segments choice = new Segments("Period", new Choice("Hour", "hour"), new Choice("Day", "day"), new Choice("Week", "week"), new Choice("Month", "month")) { Value = period };
            choice.Picked = v => { period = v; show(); };
            show();
            onStatus.Add(s => refresh());
            return Ui.Card(GraphHead(title, legend), graph, axis, choice);
        }

        Border UsageCard()
        {
            UsageGraph graph = new UsageGraph { Height = 96 };
            Action refresh;
            StackPanel legend = UsageLegend(graph, "Data used", delegate { return Period.Read(period, usage, usage.Hours, DateTime.UtcNow); }, out refresh, null, (i, n) => Period.Name(period, i, n));
            return PeriodCard("Data used", legend, graph, 0, refresh);
        }

        static string MinuteName(int minute) { return DateTime.Now.AddMinutes(minute - History.Minutes + 1).ToString("t"); }

        /// <summary>Totals beside a usage graph, or the numbers of the minute under the mouse. "refresh" redraws both.</summary>
        static StackPanel UsageLegend(UsageGraph graph, string name, Func<double[][]> read, out Action refresh, Func<double[][]> scaleTo = null, Func<int, int, string> partName = null, string whole = null)
        {
            TextBlock when = Ui.Text("", "Hint"), down = Ui.Text("", "Body"), up = Ui.Text("", "Body");
            int minute = -1;
            Action show = delegate
            {
                double[][] hour = read();
                if (minute >= hour.Length) minute = -1;
                double[][] all = hour.Where(m => m != null).ToArray(), shown = minute < 0 ? all : new[] { hour[minute] }.Where(m => m != null).ToArray();
                double[] top = (scaleTo == null ? all : scaleTo()).DefaultIfEmpty(new double[2]).ToArray().Aggregate(new double[2], (x, m) => new[] { Math.Max(x[0], m[0]), Math.Max(x[1], m[1]) });
                graph.Scale(top[0], top[1]);
                graph.Data = hour;
                when.Text = minute < 0 ? whole ?? "Total" : partName == null ? MinuteName(minute) : partName(minute, hour.Length);
                down.Text = shown.Length == 0 ? "\u2014" : Format.Size(shown.Sum(m => m[0])) + " down";
                up.Text = shown.Length == 0 ? "\u2014" : Format.Size(shown.Sum(m => m[1])) + " up";
                AutomationProperties.SetName(graph, name + ", " + when.Text + ": " + Format.Size(all.Sum(m => m[0])) + " down, " + Format.Size(all.Sum(m => m[1])) + " up");
            };
            graph.Hovered = i => { minute = i; show(); };
            refresh = show;
            when.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Row(16, when, Ui.Row(6, Dot("Primary"), down), Ui.Row(6, Dot("Tertiary"), up));
        }

        Border SignalCard(Action findSpot)
        {
            SignalGraph graph = new SignalGraph { Height = 110, Gutter = 44 };
            TextBlock text = Ui.Text("", "Body");
            int part = -1;
            Action show = delegate
            {
                double[][] all = Period.Read(period, signal, signal.Hours, DateTime.UtcNow);
                if (part >= all.Length) part = -1;
                double[] dbm = all.Where(m => m != null).Select(m => m[0] / m[1]).ToArray();
                graph.Data = all;
                Func<double, string> name = v => Math.Round(v) + " dBm";
                string summary = dbm.Length == 0 ? "No signal yet" : "Now " + Dbm(last) + " dBm, lowest " + name(dbm.Min()) + ", highest " + name(dbm.Max());
                text.Text = part < 0 ? summary : Period.Name(period, part, all.Length) + "  " + (all[part] == null ? "\u2014" : name(all[part][0] / all[part][1]));
                AutomationProperties.SetName(graph, "Signal in the last " + period + ". " + summary);
            };
            graph.Hovered = i => { part = i; show(); };
            Border card = PeriodCard("Signal", text, graph, graph.Gutter, show);
            StackPanel rows = (StackPanel)card.Child;
            Button find = Ui.Button("Find the best spot", "Tonal", findSpot);
            Segments choice = (Segments)rows.Children[3];
            rows.Children.Remove(choice);
            DockPanel last_ = new DockPanel { Margin = choice.Margin, LastChildFill = true };
            choice.Margin = new Thickness(0);
            DockPanel.SetDock(find, Dock.Right);
            last_.Children.Add(find);
            last_.Children.Add(choice);
            rows.Children.Add(last_);
            return card;
        }

        static string Dbm(Dictionary<string, string> s)
        {
            return Format.Generation(V(s, "network_type")) == "5G" && V(s, "Z5g_rsrp") != "" ? V(s, "Z5g_rsrp") : V(s, "network_lte_rsrp");
        }

        static Border Dot(string brush)
        {
            return Ui.Paint(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center }, Border.BackgroundProperty, brush);
        }

        Border Tile(string title, TextBlock value, UIElement extra, string target)
        {
            Border b = Ui.Card(Ui.Stack(4, Ui.Text(title, "Hint"), value, extra));
            if (target == null) return b;
            b.Cursor = Cursors.Hand;
            b.MouseLeftButtonUp += delegate { GoTo(target); };
            return b;
        }

        /// <summary>The monthly plan in bytes, or 0 when there is no data limit.</summary>
        static double LimitBytes(Dictionary<string, string> s)
        {
            string[] size = V(s, "flux_data_volume_limit_size").Split('_');
            if (V(s, "flux_data_volume_limit_switch") != "1" || V(s, "flux_data_volume_limit_unit") != "data" || size.Length < 2) return 0;
            return Format.Number(size[0]) * Format.Number(size[1]) * 1024 * 1024;
        }

        // ---------------------------------------------------------------- Network

        FrameworkElement NetworkPage()
        {
            ContentControl top = new ContentControl { Focusable = false };
            Action showSignal = null;
            showSignal = delegate { top.Content = SignalCard(delegate { top.Content = SpotCard(showSignal); }); };
            showSignal();
            return Ui.Stack(0, top, Section(delegate
            {
                Dictionary<string, string> d = Read("network_net_select", "network_net_select_mode", "m_netselect_save", "ppp_status");
                Merge(d, api.GetObject("ConnectionMode"));
                return d;
            }, ConnectionCards), Section(delegate { return api.GetApns(); }, ApnCard));
        }

        UIElement ConnectionCards(Dictionary<string, string> d, Action reload)
        {
            CheckBox data = Ui.Switch(V(d, "ppp_status").EndsWith("_connected"));
            data.Click += delegate { data.IsChecked = !data.IsChecked; ToggleData(); };
            onStatus.Add(s => data.IsChecked = connected);

            Segments type = new Segments("Network type", new Choice("Automatic", "54G"), new Choice("5G and 4G together", "5G_NSA"), new Choice("5G only", "Only_5G"), new Choice("4G only", "Only_LTE"));
            string oldType = V(d, "network_net_select");
            type.Value = oldType;
            type.Picked = v => Do("Network type changed", delegate { api.Set("SET_BEARER_PREFERENCE", "BearerPreference", v); }, delegate { oldType = v; }, delegate { type.Value = oldType; });

            string roam = V(d, "autoConnectWhenRoaming") == "on" ? "on" : "off";
            string mode = V(d, "connectionMode") == "manual_dial" ? "manual_dial" : "auto_dial";
            Border connection = Ui.Card(Heading("Connection"),
                Ui.Item("Mobile data", null, data),
                Toggle("Connect automatically", "Otherwise you connect by hand.", mode == "auto_dial", on => api.Set("SET_CONNECTION_MODE", "ConnectionMode", on ? "auto_dial" : "manual_dial", "dial_roam_setting_option", roam), reload),
                Toggle("Use data abroad (roaming)", "Your operator may charge extra.", roam == "on", on => api.Set("SET_CONNECTION_MODE", "ConnectionMode", mode, "dial_roam_setting_option", on ? "on" : "off"), reload));

            Border network = Ui.Card(Heading("Network type"), type, Ui.Text("Automatic is best unless a certain network works badly where you are.", "Hint"));

            bool manual = V(d, "network_net_select_mode") == "manual_select" || V(d, "m_netselect_save") == "manual_select";
            StackPanel found = new StackPanel();
            Button search = null;
            search = Ui.Button("Search for operators", "Tonal", delegate
            {
                if (connected)
                {
                    Confirm("Disconnect to search?", "Mobile data has to be off while the router searches. The search can take a few minutes.", "Disconnect and search", false, delegate
                    {
                        Do("Mobile data disconnected", delegate { api.Set("DISCONNECT_NETWORK", "notCallback", "true"); }, delegate { SearchOperators(search, found); });
                    });
                }
                else SearchOperators(search, found);
            });
            Border operators = Ui.Card(Heading("Operator"), Ui.Text(manual ? "Chosen by hand." : "Chosen automatically by the SIM.", "Body"), found,
                Ui.Buttons(search, Ui.Button("Choose automatically", "TextButton", delegate
                {
                    Do("Operator is chosen automatically", delegate { api.Set("SET_BEARER_PREFERENCE", "BearerPreference", Or(oldType, "54G")); }, reload);
                })));
            return Ui.Stack(0, connection, network, operators);
        }

        void SearchOperators(Button search, StackPanel found)
        {
            search.IsEnabled = false;
            found.Children.Clear();
            found.Children.Add(Ui.Text("Searching. This can take a few minutes...", "Hint"));
            Load(delegate { return api.ScanOperators(); }, list =>
            {
                search.IsEnabled = true;
                found.Children.Clear();
                foreach (Operator o in list)
                {
                    Operator pick = o;
                    found.Children.Add(Ui.Item(o.Name + " " + o.Generation, o.StateText + ", " + o.Code, o.State == "3" ? null :
                        Ui.Button("Use", "TextButton", delegate { Do("Now using " + pick.Name, delegate { api.RegisterOperator(pick); }, delegate { GoTo("network"); }); })));
                }
                found.Children.Add(Ui.Text("Turn mobile data back on when you are done.", "Hint"));
            }, error => { search.IsEnabled = true; found.Children.Clear(); Snack(error); });
        }

        UIElement ApnCard(ApnState state, Action reload)
        {
            StackPanel list = new StackPanel();
            foreach (Apn a in state.Profiles)
            {
                Apn apn = a;
                bool current = !state.Auto && a.Name == state.CurrentName;
                WrapPanel actions = Ui.Buttons();
                if (!current) Ui.Add(actions, Ui.Button("Use", "TextButton", delegate { Do("Access point changed", delegate { api.UseApn(apn); }, reload); }));
                Ui.Add(actions, Ui.Button("Edit", "TextButton", delegate { EditApn(apn, reload); }));
                if (!current) Ui.Add(actions, Ui.Button("Delete", "TextButton", delegate { Confirm("Delete " + apn.Name + "?", "The access point is removed from the router.", "Delete", true, delegate { Do("Access point deleted", delegate { api.DeleteApn(apn.Index); }, reload); }); }));
                list.Children.Add(Ui.Item(a.Name + (current ? " (in use)" : ""), (a.Address == "" ? "" : a.Address + ", ") + a.PdpType, actions));
            }
            int next = state.Profiles.Count;
            return Ui.Card(Heading("Access point (APN)"),
                Ui.Text("In use: " + Or(state.CurrentName ?? "", "unknown") + (string.IsNullOrEmpty(state.CurrentApn) ? "" : " (" + state.CurrentApn + ")"), "Body"),
                Toggle("Choose automatically", state.Auto ? "Turning this off uses the first access point in your own list." : "Uses the settings that belong to your SIM.", state.Auto, on =>
                {
                    if (on) { api.UseAutomaticApn(); return; }
                    if (state.Profiles.Count == 0) throw new RouterException("Add an access point first.");
                    api.UseApn(state.Profiles[0]);
                }, reload),
                list,
                next >= 10 ? null : Ui.Button("Add access point", "Tonal", delegate { EditApn(new Apn { Index = next }, reload); }));
        }

        async void EditApn(Apn a, Action reload)
        {
            TextBox name = new TextBox { Text = a.Name, MaxLength = 30 }, address = new TextBox { Text = a.Address, MaxLength = 64 }, user = new TextBox { Text = a.User, MaxLength = 64 };
            PasswordBox password = new PasswordBox { Password = a.Password, MaxLength = 64 };
            Segments type = new Segments("IP type", new Choice("IPv4 and IPv6", "IPv4v6"), new Choice("IPv4", "IP"), new Choice("IPv6", "IPv6")) { Value = a.PdpType };
            Segments auth = new Segments("Login type", new Choice("None", "none"), new Choice("CHAP", "chap"), new Choice("PAP", "pap")) { Value = a.Auth };
            Apn edited = null;
            if (!await Dialog(a.Name == "" ? "Add access point" : "Edit access point", Ui.Stack(14, Ui.Field("Name", name), Ui.Field("APN", address), type, Ui.Text("Login type", "Hint"), auth, Ui.Field("User name", user), Ui.Field("Password", password)), "Save", Check(delegate
            {
                if (name.Text.Trim() == "") return "Enter a name.";
                if (address.Text.Trim() == "") return "Enter the APN from your operator.";
                edited = new Apn { Index = a.Index, Name = name.Text.Trim(), Address = address.Text.Trim(), User = user.Text, Password = password.Password, Auth = auth.Value, PdpType = type.Value };
                return null;
            }))) return;
            Do("Access point saved", delegate { api.SaveApn(edited); }, reload);
        }

        // ---------------------------------------------------------------- Wi-Fi

        FrameworkElement WifiPage()
        {
            return Ui.Stack(0, Section(delegate { return api.GetWifi(); }, WifiCards),
                Section(delegate { return Read("wifi6_mode", "sleep_sysIdleTimeToSleep", "web_wifi_nfc_switch"); }, WifiExtras));
        }

        UIElement WifiCards(WifiInfo w, Action reload)
        {
            Segments band = new Segments("Wi-Fi band", new Choice("5 GHz (faster)", "chip2"), new Choice("2.4 GHz (reaches further)", "chip1"), new Choice("Off", "0")) { Value = w.Band };
            band.Picked = v => Confirm(v == "0" ? "Turn Wi-Fi off?" : "Change the Wi-Fi band?",
                v == "0" ? "Every wireless device is disconnected, this PC too if it uses the router's Wi-Fi. You can only turn it back on over USB or on the router itself." : "Wireless devices are disconnected for a moment and then join again.",
                v == "0" ? "Turn off" : "Change", v == "0",
                delegate { Do(v == "0" ? "Wi-Fi turned off" : "Wi-Fi band changed", delegate { api.SetWifiBand(v); }, delegate { w.Band = v; }, delegate { band.Value = w.Band; }); },
                delegate { band.Value = w.Band; });

            TextBox name = new TextBox { Text = w.Ssid, MaxLength = 32 }, password = new TextBox { Text = w.Password, MaxLength = 63 };
            PasswordBox hidden = new PasswordBox { Password = w.Password, MaxLength = 63 };
            password.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(password, "Password");
            CheckBox show = Ui.Switch(false);
            show.Click += delegate
            {
                bool on = show.IsChecked == true;
                if (on) password.Text = hidden.Password; else hidden.Password = password.Text;
                password.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                hidden.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            };
            Picker security = new Picker("Security", new Choice("WPA2", "WPA2PSK"), new Choice("WPA2 and WPA3", "WPA2PSKWPA3PSK"), new Choice("WPA3", "WPA3PSK")) { Value = w.AuthMode };
            Picker max = new Picker("Most devices at once", Enumerable.Range(1, 16).Select(i => new Choice(i.ToString(), i.ToString())).ToArray()) { Value = w.MaxStations };
            CheckBox isolate = Ui.Switch(w.Isolate == "1"), invisible = Ui.Switch(w.Hidden);
            Button save = Ui.Button("Save", "Filled", delegate
            {
                string pass = show.IsChecked == true ? password.Text : hidden.Password, ssid = name.Text;
                if (ssid.Trim() == "" || Encoding.UTF8.GetByteCount(ssid) > 32) { Snack("The name must be 1 to 32 characters long."); return; }
                if (security.Value != "OPEN" && !Regex.IsMatch(pass, "^[\\x20-\\x7E]{8,63}$")) { Snack("The password must be 8 to 63 characters: letters, numbers and common symbols."); return; }
                WifiInfo n = new WifiInfo { Band = w.Band, Ssid = ssid, Password = pass, AuthMode = security.Value, MaxStations = max.Value, Isolate = isolate.IsChecked == true ? "1" : "0", Hidden = invisible.IsChecked == true };
                Confirm("Save Wi-Fi settings?", "Wireless devices are disconnected. If you changed the name or password, connect them again with the new one, this PC too.", "Save", false,
                    delegate { Do("Wi-Fi settings saved", delegate { api.SetWifi(n); }); });
            });
            Border settingsCard = Ui.Card(Heading("Wireless network"), Ui.Field("Name", name), Ui.Stack(5, Ui.Text("Password", "Hint"), hidden, password), Ui.Item("Show password", null, show),
                Ui.Columns(Ui.Field("Security", security), Ui.Field("Most devices at once", max)),
                Ui.Item("Hide the network name", "New devices then have to type it.", invisible),
                Ui.Item("Keep devices apart", "Wireless devices cannot see each other.", isolate),
                Ui.Buttons(save, Ui.Button("Show QR code", "Tonal", delegate { ShowQr(w); })));
            return Ui.Stack(0, Ui.Card(Heading("Band"), band), settingsCard);
        }

        void ShowQr(WifiInfo w)
        {
            if (string.IsNullOrEmpty(w.QrPath)) { Snack("The router did not provide a QR code."); return; }
            Load(delegate { return api.Download(w.QrPath.StartsWith("/") ? w.QrPath : "/" + w.QrPath); }, async data =>
            {
                BitmapImage image = new BitmapImage();
                try
                {
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = new MemoryStream(data);
                    image.EndInit();
                }
                catch (NotSupportedException) { Snack("The router sent a QR code this app cannot show."); return; }
                Image picture = new Image { Source = image, Width = 240, Height = 240 };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
                AutomationProperties.SetName(picture, "Wi-Fi QR code");
                await Dialog("Join " + w.Ssid, Ui.Stack(12, new Border { Background = Brushes.White, CornerRadius = new CornerRadius(20), Padding = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, Child = picture },
                    Ui.Text("Point a phone camera at the code to connect.", "Hint")), "Done", null, false, false);
            });
        }

        UIElement WifiExtras(Dictionary<string, string> d, Action reload)
        {
            Picker sleep = new Picker("Turn Wi-Fi off when unused", new Choice("Never", "-1"), new Choice("After 5 minutes", "5"), new Choice("After 10 minutes", "10"), new Choice("After 20 minutes", "20"),
                new Choice("After 30 minutes", "30"), new Choice("After 1 hour", "60"), new Choice("After 2 hours", "120")) { Value = V(d, "sleep_sysIdleTimeToSleep"), Width = 200 };
            sleep.Picked = v => Do("Sleep time changed", delegate { api.Set("SET_WIFI_SLEEP_INFO", "sleep_sysIdleTimeToSleep", v); }, null, reload);
            return Ui.Card(Heading("More"),
                Toggle("Wi-Fi 6", "Faster with newer devices. Turn off if an old device cannot connect.", d, "WIFI6_MODE_SETTING", "wifi6_mode"),
                Toggle("Join by touch (NFC)", "Hold a phone against the router to connect it.", d, "WIFI_NFC_SET", "web_wifi_nfc_switch"),
                Ui.Item("Turn Wi-Fi off when unused", "Saves battery when no device is connected.", sleep));
        }

        // ---------------------------------------------------------------- Devices

        class DeviceData
        {
            public List<Station> Stations;
            public Acl Acl;
            public string OwnIp;
        }

        FrameworkElement DevicesPage()
        {
            return Section(delegate
            {
                api.EnsureLogin();
                List<Station> all = api.GetStations();
                return new DeviceData { Stations = all, Acl = api.GetAcl(), OwnIp = FindOwnIp(api.OwnIp(), all, OwnAddresses(settings.Address)) };
            }, DeviceCards);
        }

        /// <summary>Minutes a device was connected. Before it was first seen it counts as away, if the app was watching.</summary>
        double[][] DeviceHour(string mac)
        {
            PresenceHistory h;
            double[][] all = watched.LastHour(DateTime.UtcNow), own = devices.TryGetValue(mac, out h) ? h.LastHour(DateTime.UtcNow) : all.Select(m => (double[])null).ToArray();
            return own.Zip(all, (o, w) => o ?? (w == null ? null : new[] { 0.0, w[1] })).ToArray();
        }

        /// <summary>What this PC used, and what is left of the router's total for all other devices.</summary>
        Border SharedUsageCard()
        {
            Func<double[][]> total = delegate { return usage.LastHour(DateTime.UtcNow); };
            // Windows also counts a little that never leaves the router, so the PC's part is capped at the total.
            Func<double[][]> mine = delegate { return ownUsage.LastHour(DateTime.UtcNow).Zip(total(), (o, t) => o == null || t == null ? null : new[] { Math.Min(o[0], t[0]), Math.Min(o[1], t[1]) }).ToArray(); };
            Func<double[][]> others = delegate { return mine().Zip(total(), (o, t) => o == null ? null : new[] { t[0] - o[0], t[1] - o[1] }).ToArray(); };
            Func<double[][]> scale = delegate { return mine().Concat(others()).Where(m => m != null).ToArray(); };
            Border card = Ui.Card(Heading("Data used, last hour"));
            StackPanel rows = (StackPanel)card.Child;
            foreach (bool me in new[] { true, false })
            {
                UsageGraph graph = new UsageGraph { Height = 48, Margin = new Thickness(0, 4, 0, me ? 8 : 4) };
                Action show;
                StackPanel legend = UsageLegend(graph, me ? "Data this PC used" : "Data other devices used", me ? mine : others, out show, scale);
                DockPanel head = GraphHead("", legend);
                head.Children.RemoveAt(1);
                head.Children.Add(Ui.Text(me ? "This PC" : "All other devices", "Body"));
                rows.Children.Add(head);
                rows.Children.Add(graph);
                show();
                onStatus.Add(s => show());
            }
            rows.Children.Add(HourAxis());
            card.Margin = new Thickness(0, 0, 0, 12);
            return card;
        }

        /// <summary>Keeps a connection timeline and its text up to date.</summary>
        StackPanel Presence(Station s)
        {
            PresenceGraph graph = new PresenceGraph { Height = 16, Margin = new Thickness(0, 4, 8, 0) };
            TextBlock text = Ui.Text("", "Hint");
            int minute = -1;
            Action show = delegate
            {
                double[][] hour = DeviceHour(s.Mac);
                int on = hour.Count(m => m != null && m[0] > 0), seen = hour.Count(m => m != null);
                graph.Data = hour;
                string summary = "Connected " + on + " of the last " + seen + " min";
                text.Text = minute < 0 ? summary : MinuteName(minute) + "  " + (hour[minute] == null ? "Not recorded" : hour[minute][0] > 0 ? "Connected" : "Not connected");
                AutomationProperties.SetName(graph, s.Name + ": " + summary);
            };
            graph.Hovered = i => { minute = i; show(); };
            show();
            onStatus.Add(z => show());
            return Ui.Stack(0, text, graph);
        }
        UIElement DeviceCards(DeviceData d, Action reload)
        {
            StackPanel all = Ui.Stack(0, SharedUsageCard());
            StackPanel list = Ui.Stack(6, Ui.Item(d.Stations.Count == 1 ? "1 device connected" : d.Stations.Count + " devices connected", null, Ui.Button("Refresh", "TextButton", reload)));
            foreach (Station x in d.Stations)
            {
                Station s = x;
                bool own = s.Ip == d.OwnIp;
                WrapPanel actions = Ui.Buttons(
                    Ui.Button("Rename", "TextButton", delegate { RenameDevice(s, reload); }),
                    Ui.Button(s.FixedIp ? "Release IP" : "Keep this IP", "TextButton", delegate
                    {
                        if (s.FixedIp) Do("The address is no longer fixed", delegate { api.Set("DHCP_RESERVATION_DEL", "mac_addr", s.Mac + ";"); }, reload);
                        else Do(s.Name + " always gets " + s.Ip, delegate { api.Set("DHCP_RESERVATION_TO_STATIC", "host_name_web", s.Name, "mac_addr_web", s.Mac, "ip_addr_web", s.Ip); }, reload);
                    }),
                    Ui.Button("Times", "TextButton", delegate { EditTimes(s); }));
                if (!own) Ui.Add(actions, Ui.Button("Block", "TextButton", delegate
                {
                    Confirm("Block " + s.Name + "?", "It is disconnected and cannot join again until you unblock it.", "Block", true, delegate
                    {
                        Acl a = d.Acl;
                        if (a.Blocked.Count >= 32) { Snack("The block list is full (32 devices)."); return; }
                        a.Blocked.RemoveAll(b => b.Key.Equals(s.Mac, StringComparison.OrdinalIgnoreCase));
                        a.Allowed.RemoveAll(b => b.Key.Equals(s.Mac, StringComparison.OrdinalIgnoreCase));
                        a.Blocked.Add(new KeyValuePair<string, string>(s.Mac, s.Name));
                        if (a.Mode != "1") a.Mode = "2";
                        Do(s.Name + " blocked", delegate { api.SetAcl(a); }, reload, reload);
                    });
                }));
                Border row = Ui.Card(Ui.Stack(4, Ui.Text(s.Name + (own ? " (this PC)" : ""), "Title"), Ui.Text(s.Ip + (s.FixedIp ? " (fixed)" : "") + "  \u00B7  " + s.Mac + "  \u00B7  " + (s.Cable ? "Cable" : "Wi-Fi"), "Hint"), Presence(s), actions));
                row.Padding = new Thickness(22, 16, 14, 8);
                row.Margin = new Thickness(0, 0, 0, 6);
                list.Children.Add(row);
            }
            all.Children.Add(list);

            Acl acl = d.Acl;
            Segments mode = new Segments("Who may join", new Choice("Everyone", "0"), new Choice("Everyone except blocked", "2"), new Choice("Only allowed", "1")) { Value = Or(acl.Mode, "0") };
            string before = mode.Value;
            Action<string> apply = v => { acl.Mode = v; Do("Access rule changed", delegate { api.SetAcl(acl); }, reload, reload); };
            mode.Picked = v =>
            {
                if (v != "1") { apply(v); return; }
                // Never let the user lock out the PC they are sitting at.
                Station me = d.Stations.FirstOrDefault(s => s.Ip == d.OwnIp);
                if (me != null && !acl.Allowed.Any(a => a.Key.Equals(me.Mac, StringComparison.OrdinalIgnoreCase))) acl.Allowed.Add(new KeyValuePair<string, string>(me.Mac, me.Name));
                Confirm("Only allow listed devices?", "Every device that is not on the allowed list is disconnected. " + (me != null ? "This PC is added to the list." : "Check that this PC is on the list, or you may lock yourself out."), "Turn on", true, delegate { apply(v); }, delegate { reload(); });
            };
            Border access = Ui.Card(Heading("Who may join the Wi-Fi"), mode);
            StackPanel stack = (StackPanel)access.Child;
            if (before != "1") stack.Children.Add(AclList("Blocked devices", acl.Blocked, acl, d.OwnIp, reload));
            if (before == "1" || acl.Allowed.Count > 0) stack.Children.Add(AclList("Allowed devices", acl.Allowed, acl, d.OwnIp, reload));
            foreach (FrameworkElement e in stack.Children.Cast<FrameworkElement>().Skip(2)) e.Margin = new Thickness(0, 14, 0, 0);
            access.Margin = new Thickness(0, 12, 0, 12);
            all.Children.Add(access);
            return all;
        }

        UIElement AclList(string title, List<KeyValuePair<string, string>> list, Acl acl, string ownIp, Action reload)
        {
            StackPanel p = Ui.Stack(2, Ui.Item(title, list.Count == 0 ? "None" : null, Ui.Button("Add", "TextButton", async delegate
            {
                TextBox mac = new TextBox { MaxLength = 17 }, name = new TextBox { MaxLength = 32 };
                if (list.Count >= 32) { Snack("The list is full (32 devices)."); return; }
                if (!await Dialog("Add device", Ui.Stack(14, Ui.Field("Hardware (MAC) address, such as 12:34:56:78:9A:BC", mac), Ui.Field("Name", name)), "Add", Check(delegate
                {
                    if (!Regex.IsMatch(mac.Text.Trim(), "^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$")) return "That is not a hardware address. Example: 12:34:56:78:9A:BC";
                    return list.Any(x => x.Key.Equals(mac.Text.Trim(), StringComparison.OrdinalIgnoreCase)) ? "That device is already on the list." : null;
                }))) return;
                list.Add(new KeyValuePair<string, string>(mac.Text.Trim(), name.Text.Trim()));
                Do("Device added", delegate { api.SetAcl(acl); }, reload, reload);
            })));
            foreach (KeyValuePair<string, string> x in list)
            {
                KeyValuePair<string, string> entry = x;
                p.Children.Add(Ui.Item(Or(x.Value, "Unnamed"), x.Key, Ui.Button("Remove", "TextButton", delegate
                {
                    list.Remove(entry);
                    Do("Device removed", delegate { api.SetAcl(acl); }, reload, reload);
                })));
            }
            return p;
        }

        async void RenameDevice(Station s, Action reload)
        {
            TextBox name = new TextBox { Text = s.Name, MaxLength = 32 };
            if (!await Dialog("Rename device", Ui.Field("Name", name), "Save", Check(delegate { return name.Text.Trim() == "" ? "Enter a name." : name.Text.IndexOfAny(";,\"'&<>".ToCharArray()) >= 0 ? "Leave out ; , \" ' & < and >." : null; }))) return;
            string value = name.Text.Trim();
            Do("Device renamed", delegate { api.Set("EDIT_HOSTNAME", "mac", s.Mac, "hostname", value); }, reload);
        }

        static readonly string[] DayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

        /// <summary>Days as the router's digits, Monday first; "0" is Sunday.</summary>
        static WrapPanel DayChips(string selected)
        {
            WrapPanel days = new WrapPanel();
            foreach (int i in new[] { 1, 2, 3, 4, 5, 6, 0 }) days.Children.Add(Chip(DayNames[i], i.ToString(), selected.Contains(i.ToString())));
            return days;
        }

        static CheckBox Chip(string text, string tag, bool on)
        {
            CheckBox c = new CheckBox { Content = text, Tag = tag, IsChecked = on };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            return c;
        }

        static IEnumerable<string> Chosen(Panel chips) { return chips.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag); }

        void EditTimes(Station s)
        {
            Load(delegate { api.EnsureLogin(); return api.GetTimeRules(s.Mac); }, async rules =>
            {
                bool had = rules.Count > 0;
                StackPanel list = new StackPanel();
                Action draw = null;
                draw = delegate
                {
                    list.Children.Clear();
                    foreach (string r in rules)
                    {
                        string rule = r;
                        Match m = Regex.Match(r, @"^(\d*)\+(\d\d:\d\d),(\d\d:\d\d)");
                        string text = m.Success ? string.Join(" ", m.Groups[1].Value.OrderBy(c => c == '0' ? '9' : c).Select(c => DayNames[(c - '0') % 7])) : r;
                        list.Children.Add(Ui.Item(m.Success ? m.Groups[2].Value + " \u2013 " + m.Groups[3].Value : r, text, Ui.Button("Remove", "TextButton", delegate { rules.Remove(rule); draw(); })));
                    }
                    if (rules.Count == 0) list.Children.Add(Ui.Text("No limits yet.", "Hint"));
                };
                draw();
                WrapPanel days = DayChips("");
                TextBox from = new TextBox { Text = "21:00", MaxLength = 5 }, to = new TextBox { Text = "23:59", MaxLength = 5 };
                TextBlock problem = Ui.Text("", "Hint");
                Button add = Ui.Button("Add time", "Tonal", delegate
                {
                    string digits = string.Concat(Chosen(days).OrderBy(x => x));
                    problem.Text = digits == "" ? "Choose at least one day." : !IsTime(from.Text) || !IsTime(to.Text) ? "Write times like 21:30." : string.CompareOrdinal(from.Text, to.Text) >= 0 ? "The end must be later than the start. Split a night into two entries." : rules.Count >= 10 ? "There can be 10 entries at most." : "";
                    if (problem.Text != "") return;
                    rules.Add(digits + "+" + from.Text + "," + to.Text + ",1");
                    draw();
                });
                if (!await Dialog("Offline times for " + s.Name, Ui.Stack(12, Ui.Text("The device has no internet at these times.", "Hint"), list, days, Ui.Columns(Ui.Field("From", from), Ui.Field("To", to)), problem, add), "Save", null)) return;
                if (!had && rules.Count == 0) return;
                Do("Offline times saved", delegate { api.SetTimeRules(s.Mac, rules, had); });
            });
        }

        static bool IsTime(string s) { return Regex.IsMatch(s, "^([01][0-9]|2[0-3]):[0-5][0-9]$"); }

        // ---------------------------------------------------------------- Messages

        string openThread;

        FrameworkElement MessagesPage()
        {
            return Ui.Stack(0, Section(delegate { return api.GetMessages(); }, MessageCards),
                Section(delegate { api.EnsureLogin(); return api.GetObject("sms_parameter_info"); }, (d, reload) =>
                {
                    TextBox centre = new TextBox { Text = V(d, "sms_para_sca"), MaxLength = 20 };
                    return Ui.Card(Heading("Message centre"), Ui.Text("Your operator's number for sending messages. Change it only if sending fails.", "Hint"), centre,
                        Ui.Button("Save number", "Tonal", delegate
                        {
                            string n = centre.Text.Trim();
                            if (!Regex.IsMatch(n, @"^\+?\d{3,20}$")) { Snack("Enter a phone number, such as +358401234567."); return; }
                            Do("Message centre saved", delegate { api.SetSmsCentre(n); });
                        }));
                }));
        }

        static string Tail(string number)
        {
            // The same person may appear with and without the country code.
            string digits = new string(number.Where(char.IsDigit).ToArray());
            return digits.Length >= 7 ? digits.Substring(Math.Max(0, digits.Length - 8)) : number;
        }

        UIElement MessageCards(List<Sms> messages, Action reload)
        {
            List<IGrouping<string, Sms>> threads = messages.GroupBy(m => Tail(m.Number)).ToList();
            ListBox list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Height = 440 };
            AutomationProperties.SetName(list, "Conversations");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ContentControl conversation = new ContentControl { Focusable = false };
            foreach (IGrouping<string, Sms> t in threads)
            {
                int fresh = t.Count(m => m.IsUnread);
                TextBlock preview = Ui.Text(t.First().Content.Replace('\n', ' ').Replace('\r', ' '), "Hint"), who = Ui.Text(t.First().Number, "Body");
                preview.TextWrapping = TextWrapping.NoWrap;
                preview.TextTrimming = who.TextTrimming = TextTrimming.CharacterEllipsis;
                who.TextWrapping = TextWrapping.NoWrap;
                who.FontWeight = fresh > 0 ? FontWeights.Bold : FontWeights.SemiBold;
                string time = t.First().Time;
                TextBlock when = Ui.Text(time + (fresh > 0 ? "  \u00B7  " + fresh + " new" : ""), "Hint");
                ListBoxItem item = new ListBoxItem { Tag = t.Key, Content = Ui.Stack(2, who, preview, when) };
                item.Selected += delegate { when.Text = time; who.FontWeight = FontWeights.SemiBold; };
                item.SetResourceReference(FrameworkElement.StyleProperty, "Thread");
                AutomationProperties.SetName(item, t.First().Number);
                list.Items.Add(item);
            }
            list.SelectionChanged += delegate
            {
                ListBoxItem i = list.SelectedItem as ListBoxItem;
                if (i == null) return;
                openThread = (string)i.Tag;
                conversation.Content = Conversation(threads.First(t => t.Key == openThread).ToList(), reload);
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(conversation, 2);
            g.Children.Add(list);
            g.Children.Add(conversation);
            if (threads.Count == 0) conversation.Content = Ui.Text("No messages.", "Hint");
            else
            {
                ListBoxItem again = list.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == openThread);
                if (again != null) list.SelectedItem = again; // otherwise wait for a click: opening marks messages as read
                else conversation.Content = Ui.Text("Choose a conversation.", "Hint");
            }
            return Ui.Card(Ui.Buttons(Ui.Button("New message", "Filled", delegate { NewMessage(reload); }), Ui.Button("Refresh", "TextButton", reload)), g);
        }

        UIElement Conversation(List<Sms> thread, Action reload)
        {
            string number = thread[0].Number;
            List<string> unreadIds = thread.Where(m => m.IsUnread).Select(m => m.Id).ToList();
            if (unreadIds.Count > 0)
            {
                foreach (Sms m in thread) if (m.IsUnread) m.Tag = "0";
                RouterApi a = api;
                Task.Run(delegate { try { a.MarkRead(unreadIds); } catch (RouterException) { /* they simply stay unread */ } });
            }
            StackPanel bubbles = new StackPanel();
            foreach (Sms x in Enumerable.Reverse(thread))
            {
                Sms m = x;
                bool mine = m.Tag == "2" || m.Tag == "3" || m.Tag == "4";
                TextBlock text = Ui.Text(m.Content, "Body");
                Ui.Paint(text, TextBlock.ForegroundProperty, mine ? "OnPrimaryContainer" : "OnSurface");
                Border bubble = new Border { CornerRadius = mine ? new CornerRadius(20, 20, 6, 20) : new CornerRadius(20, 20, 20, 6), Padding = new Thickness(16, 10, 16, 10), MaxWidth = 380, HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, Child = text };
                Ui.Paint(bubble, Border.BackgroundProperty, mine ? "PrimaryContainer" : "SurfaceHighest");
                ContextMenu menu = new ContextMenu();
                MenuItem copy = new MenuItem { Header = "Copy text" }, delete = new MenuItem { Header = "Delete message" };
                copy.Click += delegate { Clipboard.SetDataObject(m.Content); };
                delete.Click += delegate { Confirm("Delete this message?", "It is removed from the router.", "Delete", true, delegate { Do("Message deleted", delegate { api.DeleteSms(new[] { m.Id }); }, reload); }); };
                menu.Items.Add(copy);
                menu.Items.Add(delete);
                bubble.ContextMenu = menu;
                TextBlock when = Ui.Text(m.Time + (m.Tag == "3" ? ", not sent" : m.Tag == "4" ? ", draft" : ""), "Hint");
                when.FontSize = 11;
                when.HorizontalAlignment = bubble.HorizontalAlignment;
                when.Margin = new Thickness(8, 2, 8, 8);
                if (m.Tag == "3") Ui.Paint(when, TextBlock.ForegroundProperty, "Error");
                bubbles.Children.Add(bubble);
                bubbles.Children.Add(when);
            }
            ScrollViewer scroll = new ScrollViewer { Content = bubbles, Height = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            scroll.Loaded += delegate { scroll.ScrollToEnd(); };
            TextBox reply = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 100, MaxLength = 765 };
            AutomationProperties.SetName(reply, "Reply");
            Button send = Ui.Button("Send", "Filled", delegate
            {
                string text = reply.Text;
                if (text.Trim() == "") return;
                Do("Message sent", delegate { api.SendSms(number, text); }, reload);
            });
            send.Margin = new Thickness(8, 0, 0, 0);
            // Senders such as "Operator" have no number to answer.
            bool canReply = Regex.IsMatch(number, @"^\+?\d+$");
            DockPanel compose = new DockPanel { Visibility = canReply ? Visibility.Visible : Visibility.Collapsed };
            DockPanel.SetDock(send, Dock.Right);
            compose.Children.Add(send);
            compose.Children.Add(reply);
            return Ui.Stack(8, Ui.Item(number, null, Ui.Button("Delete all", "TextButton", delegate
            {
                Confirm("Delete this conversation?", thread.Count + " messages are removed from the router. This cannot be undone.", "Delete", true, delegate { Do("Conversation deleted", delegate { api.DeleteSms(thread.Select(m => m.Id)); }, reload); });
            })), scroll, compose);
        }

        async void NewMessage(Action reload)
        {
            TextBox to = new TextBox { MaxLength = 40 }, text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 110, MaxLength = 765 };
            if (!await Dialog("New message", Ui.Stack(14, Ui.Field("Phone number", to), Ui.Field("Message", text)), "Send", Check(delegate
            {
                return !Regex.IsMatch(to.Text.Replace(" ", ""), @"^\+?\d{2,20}$") ? "Enter a phone number, such as +358401234567." : text.Text.Trim() == "" ? "Write a message." : null;
            }))) return;
            string number = to.Text.Replace(" ", ""), body = text.Text;
            openThread = Tail(number);
            Do("Message sent", delegate { api.SendSms(number, body); }, reload);
        }
    }
}
