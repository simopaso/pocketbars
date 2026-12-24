// Start-up, saved settings and the application shell (navigation, polling, dialogs, login).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Pocketbars")]
[assembly: AssemblyProduct("Pocketbars")]
[assembly: AssemblyVersion("1.2.2.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Pocketbars
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool isFirst;
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Pocketbars.Show", out isFirst))
            {
                if (!isFirst) { show.Set(); return; } // already running: bring that window up instead

                AppSettings.MoveFromOldName();
                // Drawing without the graphics card saves about 95 MB, and this window is simple enough not to need it.
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(Ui.LoadTheme());
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    MessageBox.Show("Something went wrong in the app:\n\n" + e.Exception.Message, "Pocketbars", MessageBoxButton.OK, MessageBoxImage.Error);
                };
                Shell shell = new Shell();
                ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(new Action(shell.Open)); }, null, -1, false);
                app.Startup += delegate { shell.Start(args.Contains("--tray")); };
                app.Run();
            }
        }
    }

    /// <summary>App settings. The router password is encrypted for this Windows user (DPAPI).</summary>
    class AppSettings
    {
        public string Address = "192.168.85.1", Theme = "system", IconStyle = "letters", Password;
        /// <summary>Show the icon only while this PC is connected to the router.</summary>
        public bool FollowHotspot;

        /// <summary>Ask GitHub once a day for a newer version of this app.</summary>
        public bool Updates = true;
        /// <summary>Warnings that are turned off: battery, drop, device, data.</summary>
        public HashSet<string> Quiet = new HashSet<string>();

        public static readonly string Folder = Environment.GetEnvironmentVariable("POCKETBARS_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pocketbars");
        static readonly string FilePath = Path.Combine(Folder, "settings.txt");

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i < 0) continue;
                    string value = line.Substring(i + 1);
                    switch (line.Substring(0, i))
                    {
                        case "address": s.Address = value; break;
                        case "theme": s.Theme = value; break;
                        case "icon": s.IconStyle = value == "pixel" ? "bars" : value; break; // its name until 1.1.0
                        case "updates": s.Updates = value != "0"; break;
                        case "quiet": s.Quiet = new HashSet<string>(value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); break;
                        case "follow": s.FollowHotspot = value == "1"; break;
                        case "password": s.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser)); break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (FormatException) { }
            catch (CryptographicException) { }
            return s;
        }

        /// <summary>Until version 1.1.0 this app was called ZTE Router. Takes over its settings, history and start with Windows.</summary>
        public static void MoveFromOldName()
        {
            const string old = "ZteRouterClient";
            MoveFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), old), Folder);
            if (Registry.GetValue(RunKey, old, null) == null) return;
            StartsWithWindows = true;
            RemoveFromStart(old);
        }

        public static void MoveFolder(string from, string to)
        {
            try { if (Directory.Exists(from) && !Directory.Exists(to)) Directory.Move(from, to); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void RemoveFromStart(string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey.Substring(RunKey.IndexOf('\\') + 1), true)) if (k != null) k.DeleteValue(name, false);
        }

        /// <summary>Returns an error message, or null when saved.</summary>
        public string Save()
        {
            try
            {
                List<string> lines = new List<string> { "address=" + Address, "theme=" + Theme, "icon=" + IconStyle, "updates=" + (Updates ? "1" : "0"), "quiet=" + string.Join(",", Quiet), "follow=" + (FollowHotspot ? "1" : "0") };
                if (Password != null) lines.Add("password=" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Password), null, DataProtectionScope.CurrentUser)));
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, lines);
                return null;
            }
            catch (IOException ex) { return ex.Message; }
            catch (UnauthorizedAccessException ex) { return ex.Message; }
            catch (CryptographicException ex) { return ex.Message; }
        }

        const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartsWithWindows
        {
            get { return (Registry.GetValue(RunKey, "Pocketbars", null) as string) == RunCommand; }
            set
            {
                if (value) Registry.SetValue(RunKey, "Pocketbars", RunCommand);
                else RemoveFromStart("Pocketbars");
            }
        }
        static string RunCommand { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"; } }
    }

    partial class Shell
    {
        readonly AppSettings settings = AppSettings.Load();
        readonly Window window;
        readonly Grid root = new Grid();
        readonly ScrollViewer scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        readonly WavyProgress progress = new WavyProgress { Value = -1, Visibility = Visibility.Hidden, Margin = new Thickness(28, 6, 28, 0) };
        readonly TextBlock footer = Ui.Text("Connecting...", "Hint");
        readonly Border snack;
        readonly TextBlock snackText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        readonly DispatcherTimer snackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly Dictionary<string, RadioButton> nav = new Dictionary<string, RadioButton>();
        Tray tray;

        RouterApi api;
        bool polling, busy;
        int loads;
        bool connected, reachable;
        int unread = -1;
        readonly UsageHistory usage = new UsageHistory();
        readonly SignalHistory signal = new SignalHistory();
        readonly UsageHistory ownUsage = new UsageHistory();
        string ownAdapters;
        readonly PresenceHistory watched = new PresenceHistory();
        readonly Dictionary<string, PresenceHistory> devices = new Dictionary<string, PresenceHistory>(StringComparer.OrdinalIgnoreCase);
        DateTime devicesRead;
        Task<bool> loginTask;
        Dictionary<string, string> last = new Dictionary<string, string>();

        // What the open page wants from the status poll
        string page;
        int visits;
        string[] fields = new string[0];
        readonly List<Action<Dictionary<string, string>>> onStatus = new List<Action<Dictionary<string, string>>>();

        static readonly string[] StatusFields = { "network_provider_fullname", "network_provider", "network_type", "signalbar", "network_lte_rsrp", "Z5g_rsrp", "ppp_status",
            "battery_vol_percent", "battery_charging", "battery_protection", "wifi_access_sta_num", "sms_unread_num", "model_name", "wa_inner_version", "loginfo", "flux_monthly_rx_bytes", "flux_monthly_tx_bytes",
            "flux_data_volume_limit_switch", "flux_data_volume_limit_unit", "flux_data_volume_limit_size", "flux_clear_date" };

        public Shell()
        {
            Palette.Apply(Application.Current.Resources, settings.Theme);
            window = new Window { Title = "Pocketbars", Width = 1060, Height = 760, MinWidth = 820, MinHeight = 520, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = root, FontSize = 14, UseLayoutRounding = true };
            window.SetResourceReference(Control.FontFamilyProperty, "TextFont");
            window.SetResourceReference(Control.BackgroundProperty, "Surface");
            window.SetResourceReference(Control.ForegroundProperty, "OnSurface");
            using (System.Drawing.Icon i = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
                window.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());

            StackPanel rail = new StackPanel { Margin = new Thickness(12, 16, 12, 8) };
            foreach (string[] p in PageList) rail.Children.Add(NavItem(p[0], p[1], p[2]));
            DockPanel side = new DockPanel { Width = 224 };
            Ui.Paint(side, Panel.BackgroundProperty, "SurfaceContainer");
            footer.Margin = new Thickness(28, 8, 16, 16);
            footer.FontSize = 12;
            DockPanel.SetDock(footer, Dock.Bottom);
            side.Children.Add(footer);
            side.Children.Add(new ScrollViewer { Content = rail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            DockPanel main = new DockPanel();
            DockPanel.SetDock(progress, Dock.Top);
            main.Children.Add(progress);
            main.Children.Add(scroller);
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            root.Children.Add(side);
            Grid.SetColumn(main, 1);
            root.Children.Add(main);

            snack = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 14, 20, 14), Margin = new Thickness(24), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Child = snackText, Visibility = Visibility.Collapsed };
            Ui.Paint(snack, Border.BackgroundProperty, "OnSurface");
            Ui.Paint(snackText, TextBlock.ForegroundProperty, "Surface");
            AutomationProperties.SetLiveSetting(snackText, AutomationLiveSetting.Polite);
            Grid.SetColumn(snack, 1);
            Panel.SetZIndex(snack, 20);
            root.Children.Add(snack);
            snackTimer.Tick += delegate { snackTimer.Stop(); snack.Visibility = Visibility.Collapsed; };

            window.SourceInitialized += delegate { Palette.ColourTitleBar(window); };
            // Closing keeps the signal icon in the notification area; Exit is in its menu.
            window.Closing += (s, e) => { if (!exiting) { e.Cancel = true; window.Hide(); ShowIcon(); } };
            SystemEvents.UserPreferenceChanged += OnWindowsThemeChanged;
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            window.StateChanged += delegate { if (Watched) Poll(); };
            timer.Tick += delegate { Poll(); };
            Application.Current.SessionEnding += delegate { SaveHistory(); };
        }

        public void Start(bool hidden)
        {
            api = new RouterApi(settings.Address) { Password = settings.Password };
            LoadHistory();
            tray = new Tray(Open, TogglePanel, ToggleData, Exit) { Style = settings.IconStyle };
            ShowIcon();
            GoTo("home");
            timer.Start();
            if (hidden) return;
            window.Show();
            if (settings.Password == null) { Task<bool> ignored = AskLogin(null); }
        }

        public void Open()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
            ShowIcon();
            Poll();
        }

        bool exiting;
        void Exit()
        {
            exiting = true;
            timer.Stop();
            SaveHistory();
            if (panel != null) panel.Close();
            SystemEvents.UserPreferenceChanged -= OnWindowsThemeChanged;
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            tray.Dispose();
            window.Close();
            RouterApi a = api;
            // Free the router's login slot, but never hang on exit.
            Task.Run(delegate { a.Logout(); }).Wait(2500);
            Application.Current.Shutdown();
        }

        void OnWindowsThemeChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General && settings.Theme == "system") window.Dispatcher.BeginInvoke(new Action(ApplyTheme));
        }

        void ApplyTheme()
        {
            Palette.Apply(Application.Current.Resources, settings.Theme);
            Palette.ColourTitleBar(window);
            foreach (UIElement e in new UIElement[] { progress }) e.InvalidateVisual();
        }

        // ---------------------------------------------------------------- navigation

        RadioButton NavItem(string id, string title, string glyph)
        {
            TextBlock icon = Ui.Text(glyph, "Icon"), label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
            RadioButton b = new RadioButton { Content = Ui.Row(14, icon, label), GroupName = "nav" };
            icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            b.SetResourceReference(FrameworkElement.StyleProperty, "Nav");
            AutomationProperties.SetName(b, title);
            b.Checked += delegate { if (page != id) GoTo(id); };
            nav[id] = b;
            return b;
        }

        void GoTo(string id)
        {
            page = id;
            visits++;
            nav[id].IsChecked = true;
            onStatus.Clear();
            spotting = false;
            fields = new string[0];
            FrameworkElement body = Build(id);
            string title = PageList.First(p => p[0] == id)[1];
            StackPanel content = Ui.Stack(18, Ui.Text(title, "Headline"), body);
            content.Margin = new Thickness(28, 10, 28, 28);
            content.MaxWidth = 860;
            content.HorizontalAlignment = HorizontalAlignment.Stretch;
            scroller.Content = content;
            scroller.ScrollToTop();
            if (SystemParameters.ClientAreaAnimation)
            {
                TranslateTransform slide = new TranslateTransform();
                content.RenderTransform = slide;
                slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(22, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } });
                content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            }
            Poll();
        }

        // ---------------------------------------------------------------- status

        /// <summary>True while the window or the panel is on screen. Otherwise only the icon needs the router, so it is asked less often.</summary>
        bool Watched { get { return PanelOpen || window.IsVisible && window.WindowState != WindowState.Minimized; } }

        async void Poll()
        {
            if (polling) return;
            polling = true;
            RouterApi a = api;
            string asked = page;
            Dictionary<string, string> s = null;
            string error = null;
            bool follow = settings.FollowHotspot;
            string address = settings.Address;
            string[] names = StatusFields.Concat(fields).Concat(PanelOpen ? PanelFields : new string[0]).Distinct().ToArray();
            bool withPanel = PanelOpen, readDevices = (DateTime.UtcNow - devicesRead).TotalSeconds > 5;
            Dictionary<string, string> present = null;
            string adapters = "";
            double[] own = null;
            try
            {
                s = await Task.Run(delegate
                {
                    // On other networks nothing is sent; this only looks at Windows' own list of gateways.
                    own = OwnTraffic(address, out adapters);
                    if (follow && adapters == "" && !IsNear(address, Gateways())) throw new RouterException("This PC is not connected to the router.");
                    Dictionary<string, string> r = a.Get(names);
                    if (readDevices) present = a.GetConnected();
                    return r;
                });
                if (V(s, "model_name") == "") { s = null; error = "The device at " + address + " is not the router."; }
            }
            catch (RouterException ex) { error = ex.Message; }
            polling = false;
            if (exiting || a != api) return;
            if (s == null)
            {
                connected = reachable = false;
                footer.Text = error;
                watch.Lost();
                if (PanelOpen) panelShow(null);
                tray.Update("", 0, false, "Pocketbars - not reachable", false);
                ShowIcon();
                // Look less often while away; joining a network triggers a check at once.
                timer.Interval = TimeSpan.FromSeconds(Watched ? 3 : follow ? 15 : 10);
                return;
            }
            last = s;
            reachable = true;
            if (busy || V(s, "flux_monthly_rx_bytes") == "") usage.Break(); // the counters may be changing by hand
            else usage.AddTotals(DateTime.UtcNow, Format.Number(V(s, "flux_monthly_rx_bytes")), Format.Number(V(s, "flux_monthly_tx_bytes")));
            timer.Interval = TimeSpan.FromSeconds(!Watched ? 10 : spotting ? 1 : 3);
            signal.Add(DateTime.UtcNow, Format.Number(Dbm(s)));
            if (adapters != ownAdapters) { ownAdapters = adapters; ownUsage.Break(); } // another adapter counts from another start
            if (adapters != "") ownUsage.AddTotals(DateTime.UtcNow, own[0], own[1]);
            if (present != null)
            {
                devicesRead = DateTime.UtcNow;
                watched.Add(devicesRead, true);
                foreach (string mac in present.Keys) if (!devices.ContainsKey(mac)) devices[mac] = new PresenceHistory();
                foreach (string mac in devices.Keys.ToList())
                {
                    devices[mac].Add(devicesRead, present.ContainsKey(mac));
                    if (devices[mac].LastHour(devicesRead).All(m => m == null || m[0] == 0)) devices.Remove(mac);
                }
            }
            ShowStatus(s);
            ShowIcon();
            CheckWarnings(s);
            if (present != null) CheckDevices(present);
            if ((DateTime.UtcNow - historySaved).TotalMinutes >= SaveEveryMinutes) SaveHistory();
            LookForUpdate();
            if (PanelOpen) { if (withPanel) panelShow(s); else { Poll(); return; } } // just opened: read its numbers too
            if (asked != page) { Poll(); return; } // the page changed meanwhile and needs its own fields
            if (busy || !Watched) return; // do not flip controls back while a change is on its way
            foreach (Action<Dictionary<string, string>> act in onStatus.ToList()) act(s);
        }

        void ShowIcon() { tray.Visible = !settings.FollowHotspot || reachable || window.IsVisible; }

        void OnNetworkChanged(object sender, EventArgs e) { window.Dispatcher.BeginInvoke(new Action(Poll)); }

        static List<string> Gateways()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address.ToString()).ToList();
            }
            catch (NetworkInformationException) { return new List<string>(); }
        }

        static IEnumerable<NetworkInterface> AdaptersTo(string address)
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.ToString() == address));
        }

        /// <summary>Bytes this PC has received and sent through the router, as counted by Windows. "adapters" is empty when it does not use the router.</summary>
        static double[] OwnTraffic(string address, out string adapters)
        {
            adapters = "";
            double[] sum = new double[2];
            try
            {
                foreach (NetworkInterface n in AdaptersTo(address))
                {
                    IPInterfaceStatistics x = n.GetIPStatistics();
                    adapters += n.Id;
                    sum[0] += x.BytesReceived;
                    sum[1] += x.BytesSent;
                }
            }
            catch (NetworkInformationException) { adapters = ""; }
            return sum;
        }

        static List<string> OwnAddresses(string address)
        {
            try { return AdaptersTo(address).SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address.ToString()).ToList(); }
            catch (NetworkInformationException) { return new List<string>(); }
        }

        /// <summary>This PC's address in the device list. Some firmware does not say who is asking, so then Windows is asked.</summary>
        public static string FindOwnIp(string fromRouter, IEnumerable<Station> stations, List<string> fromWindows)
        {
            return fromRouter != "" ? fromRouter : stations.Select(s => s.Ip).FirstOrDefault(fromWindows.Contains) ?? "";
        }

        /// <summary>True if the router is one of the PC's gateways. Anything but a plain IP address cannot be compared, so it counts as near.</summary>
        public static bool IsNear(string address, List<string> gateways)
        {
            IPAddress ip;
            return !IPAddress.TryParse(address, out ip) || gateways.Contains(address);
        }

        static string V(Dictionary<string, string> s, string key) { return RouterApi.Val(s, key); }
        static string Provider(Dictionary<string, string> s) { return V(s, "network_provider_fullname") != "" ? V(s, "network_provider_fullname") : V(s, "network_provider"); }

        void ShowStatus(Dictionary<string, string> s)
        {
            string state = V(s, "ppp_status");
            connected = state == "ppp_connected" || state == "ipv6_connected" || state == "ipv4_ipv6_connected";
            string generation = Format.Generation(V(s, "network_type"));
            int level = (int)Format.Number(V(s, "signalbar"));
            footer.Text = V(s, "model_name") + "\nUpdated " + DateTime.Now.ToString("HH:mm:ss");
            string provider = Provider(s);
            tray.Update(generation, level, connected, (provider == "" ? "No network" : provider) + (generation == "" ? "" : " " + generation) + ", signal " + level + "/5, battery " + V(s, "battery_vol_percent") + "%"
                + (connected ? "" : ", offline"), true);
            int now = (int)Format.Number(V(s, "sms_unread_num"));
            if (unread >= 0 && now > unread) tray.Notify("New message", now == 1 ? "You have a new text message." : "You have " + now + " new text messages.");
            unread = now;
        }

        // ---------------------------------------------------------------- talking to the router

        /// <summary>Runs a change. Asks for the password and repeats the change if a login is needed.</summary>
        async void Do(string success, Action work, Action done = null, Action failed = null)
        {
            if (busy) { Snack("Still working on the previous change."); if (failed != null) failed(); return; }
            busy = true;
            ShowProgress();
            string error = await Attempt(work);
            busy = false;
            ShowProgress();
            Snack(error ?? success);
            Action next = error == null ? done : failed;
            if (next != null) next();
            Poll();
        }

        /// <summary>Reads something for the open page; the result is dropped if the user has moved on.</summary>
        async void Load<T>(Func<T> read, Action<T> show, Action<string> failed = null)
        {
            string asked = page;
            int visit = visits;
            T result = default(T);
            loads++;
            ShowProgress();
            string error = await Attempt(delegate { result = read(); });
            loads--;
            ShowProgress();
            if (asked != page || visit != visits) return;
            if (error == null) show(result);
            else if (failed != null) failed(error);
            else Snack(error);
        }

        async Task<string> Attempt(Action work)
        {
            while (true)
            {
                string login;
                try { await Task.Run(work); return null; }
                catch (LoginException ex) { login = ex.Message; }
                catch (RouterException ex) { return ex.Message; }
                if (!await AskLogin(login)) return "Log in to the router to do this.";
            }
        }

        void ShowProgress() { progress.Visibility = busy || loads > 0 ? Visibility.Visible : Visibility.Hidden; }

        void Snack(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (PanelOpen) PanelNote(text);
            snackText.Text = text;
            snack.Visibility = Visibility.Visible;
            snackTimer.Stop();
            snackTimer.Start();
        }

        void ToggleData()
        {
            bool off = connected;
            offByUser = off;
            Do(off ? "Mobile data disconnected" : "Mobile data connecting", delegate { api.Set(off ? "DISCONNECT_NETWORK" : "CONNECT_NETWORK", "notCallback", "true"); });
        }

        // ---------------------------------------------------------------- dialogs

        /// <summary>Shows a dialog over the window. "accept" returns an error to keep it open, or null to close it.</summary>
        Task<bool> Dialog(string title, UIElement content, string okText, Func<Task<string>> accept, bool danger = false, bool cancel = true)
        {
            if (!window.IsVisible) Open();
            TaskCompletionSource<bool> result = new TaskCompletionSource<bool>();
            IInputElement before = Keyboard.FocusedElement;
            TextBlock error = Ui.Text("", "Body");
            Ui.Paint(error, TextBlock.ForegroundProperty, "Error");
            error.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
            WavyProgress wait = new WavyProgress { Value = -1, Visibility = Visibility.Collapsed };

            Grid layer = new Grid();
            layer.Children.Add(new Border { Background = Brushes.Black, Opacity = 0.45 });
            Button ok = null, no = null;
            Action<bool> close = value =>
            {
                root.Children.Remove(layer);
                if (before != null) before.Focus();
                result.TrySetResult(value);
            };
            no = Ui.Button("Cancel", "TextButton", delegate { close(false); });
            no.IsCancel = true;
            ok = Ui.Button(okText, danger ? "Danger" : "Filled", async delegate
            {
                error.Visibility = Visibility.Collapsed;
                ok.IsEnabled = false;
                wait.Visibility = Visibility.Visible;
                string problem = accept == null ? null : await accept();
                wait.Visibility = Visibility.Collapsed;
                ok.IsEnabled = true;
                if (problem == null) { close(true); return; }
                error.Text = problem;
                error.Visibility = Visibility.Visible;
            });
            ok.IsDefault = true;
            StackPanel buttons = cancel ? Ui.Row(8, no, ok) : Ui.Row(8, ok);
            if (!cancel) ok.IsCancel = true;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            StackPanel stack = Ui.Stack(16, Ui.Text(title, "Title"), content, error, wait, buttons);
            ((TextBlock)stack.Children[0]).FontSize = 24;
            Border box = new Border { CornerRadius = new CornerRadius(28), Padding = new Thickness(26), Width = 440, Margin = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, RenderTransformOrigin = new Point(0.5, 0.5) };
            Ui.Paint(box, Border.BackgroundProperty, "SurfaceHigh");
            if (SystemParameters.ClientAreaAnimation)
            {
                ScaleTransform grow = new ScaleTransform();
                box.RenderTransform = grow;
                DoubleAnimation spring = new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } };
                grow.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
                grow.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
            }
            layer.Children.Add(box);
            Grid.SetColumnSpan(layer, 2);
            Panel.SetZIndex(layer, 10);
            KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(layer, KeyboardNavigationMode.Cycle);
            root.Children.Add(layer);
            layer.Loaded += delegate { if (!layer.MoveFocus(new TraversalRequest(FocusNavigationDirection.First))) ok.Focus(); if (danger) no.Focus(); };
            return result.Task;
        }

        static Func<Task<string>> Check(Func<string> validate) { return () => Task.FromResult(validate()); }

        async void Confirm(string title, string text, string okText, bool danger, Action yes, Action noAction = null)
        {
            if (await Dialog(title, Ui.Text(text, "Body"), okText, null, danger)) yes();
            else if (noAction != null) noAction();
        }

        /// <summary>Only one login dialog at a time; everyone who needs it waits for the same one.</summary>
        Task<bool> AskLogin(string message)
        {
            if (loginTask == null || loginTask.IsCompleted) loginTask = ShowLogin(message);
            return loginTask;
        }

        async Task<bool> ShowLogin(string message)
        {
            TextBox address = new TextBox { Text = settings.Address };
            PasswordBox password = new PasswordBox();
            CheckBox remember = Ui.Switch(true);
            StackPanel form = Ui.Stack(14, Ui.Text(message ?? "Use the same password as on the router's web page. It stays on this PC, encrypted for your Windows account.", "Hint"),
                Ui.Field("Router address", address), Ui.Field("Admin password", password), Ui.Item("Remember password", null, remember));
            form.Loaded += delegate { password.Focus(); };
            return await Dialog("Log in to the router", form, "Log in", async delegate
            {
                RouterApi candidate;
                string where = address.Text.Trim(), pass = password.Password;
                if (pass == "") return "Enter the password.";
                try { candidate = new RouterApi(where) { Password = pass }; }
                catch (UriFormatException) { return "That address does not look right. Example: 192.168.85.1"; }
                string failure = null;
                try { await Task.Run(delegate { candidate.Login(); }); }
                catch (RouterException ex) { failure = ex.Message; }
                if (failure != null) { password.Clear(); password.Focus(); return failure; }
                api = candidate;
                settings.Address = where;
                settings.Password = remember.IsChecked == true ? pass : null;
                string saveError = settings.Save();
                if (saveError != null) Snack("Logged in, but the settings could not be saved: " + saveError);
                return null;
            });
        }
    }
}
