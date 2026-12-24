// Runs the client and the real window against tests/mock_router.py. Usage: Pocketbars.exe api|light|dark|clicks <port> [picture folder]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Pocketbars
{
    static class Tests
    {
        static int failed, passed;
        static string root;

        [STAThread]
        static int Main(string[] a)
        {
            root = "127.0.0.1:" + a[1]; // "live" takes a router address instead
            try { if (a[0] == "api") { Logic(); Api(); } else if (a[0] == "live") Live(a[1], a[2]); else if (a[0] == "cost") Cost(a[2]); else Pages(a[2], a[0]); }
            catch (Exception ex) { failed++; Console.WriteLine("CRASH " + ex); }
            Console.WriteLine(a[0] + ": " + passed + " passed, " + failed + " failed");
            return failed;
        }

        static void Check(string name, bool ok) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + name); } }

        static string Log() { using (WebClient w = new WebClient { Proxy = null, Encoding = System.Text.Encoding.UTF8 }) return w.DownloadString("http://" + root + "/_log"); }

        /// <summary>Runs a change and checks that the router received this command with these values.</summary>
        static void Sends(string goformId, Action work, params string[] expected)
        {
            Log();
            string error = null;
            try { work(); } catch (RouterException ex) { error = ex.Message; }
            string raw = Log();
            object[] log = (object[])new JavaScriptSerializer().DeserializeObject(raw);
            bool ok = error == null && log.Cast<object[]>().Any(e => (string)e[0] == goformId && Enumerable.Range(0, expected.Length / 2).All(i =>
            { object v; return ((Dictionary<string, object>)e[1]).TryGetValue(expected[i * 2], out v) && (string)v == expected[i * 2 + 1]; }));
            Check(goformId + " " + error + (ok ? "" : " got " + raw), ok);
        }

        static string Error(Action work) { try { work(); return null; } catch (RouterException ex) { return ex.GetType().Name + ": " + ex.Message; } }

        static void Api()
        {
            RouterApi r = new RouterApi(root) { PollDelay = 5 };
            Check("status without login", RouterApi.Val(r.Get("network_type", "signalbar"), "signalbar") == "4");
            Check("asks for a password", (Error(delegate { r.GetWifi(); }) ?? "").StartsWith("LoginException"));
            r.Password = "wrong";
            string e = Error(delegate { r.Login(); });
            Check("wrong password: " + e, e == "LoginException: Wrong password. Attempts left: 4.");
            Check("wrong password is forgotten", r.Password == null);
            r.Password = "Test-pass1";
            Check("login", Error(delegate { r.Login(); }) == null);

            WifiInfo w = r.GetWifi();
            Check("wifi read", w.Password == "wifi-secret" && w.Band == "chip2" && w.Ssid == "Example Wi-Fi" && !w.Hidden);
            w.Password = "new & secret+1"; w.Ssid = "K\u00E4ytt\u00F6 & 1"; w.Hidden = true;
            Sends("setAccessPointInfo", delegate { r.SetWifi(w); }, "SSID", w.Ssid, "ApBroadcastDisabled", "1", "EncrypType", "CCMP");
            Check("wifi round trip", r.GetWifi().Password == "new & secret+1");
            Sends("switchWiFiChip", delegate { r.SetWifiBand("chip1"); }, "ChipEnum", "chip1");
            Sends("switchWiFiModule", delegate { r.SetWifiBand("0"); }, "SwitchOption", "0");
            Check("wifi off", r.GetWifi().Band == "0");
            Check("qr", r.Download("/img/qr.png").Length > 60);

            List<Sms> sms = r.GetMessages();
            Check("sms read", sms.Count == 4 && sms[0].IsUnread && sms[0].Number == "+358400000001" && sms[2].Content.EndsWith("\U0001F4F6") && sms[0].Time == "2026-12-24 15:02");
            Sends("SEND_SMS", delegate { r.SendSms("+358401", "Hei \u00E4"); }, "Number", "+358401", "MessageBody", "00480065006900200" + "0E4", "encode_type", "GSM7_default");
            Sends("SEND_SMS", delegate { r.SendSms("+358401", "\u4E2D"); }, "encode_type", "UNICODE");
            Sends("SET_MSG_READ", delegate { r.MarkRead(new[] { "4" }); }, "msg_id", "4;", "tag", "0");
            Sends("DELETE_SMS", delegate { r.DeleteSms(new[] { "1", "2" }); }, "msg_id", "1;2;");
            Check("sms deleted", r.GetMessages().Count == 2);
            Sends("SET_MESSAGE_CENTER", delegate { r.SetSmsCentre("+35850"); }, "MessageCenter", "+35850", "save_time", "largest");
            UssdReply u = r.SendUssd("*100#", false);
            Check("ussd", u.Text == "Balance 5 e. 1: More" && u.WantsAnswer);
            Sends("USSD_PROCESS", delegate { r.SendUssd("1", true); }, "USSD_operator", "ussd_reply", "USSD_reply_number", "1");
            Sends("USSD_PROCESS", delegate { r.CancelUssd(); }, "USSD_operator", "ussd_cancel");

            ApnState apn = r.GetApns();
            Check("apn read", apn.Auto && apn.Profiles.Count == 1 && apn.Profiles[0].Password == "apn-secret" && apn.Profiles[0].Address == "work.example" && apn.Profiles[0].Auth == "chap");
            Sends("APN_PROC_EX", delegate { r.SaveApn(new Apn { Index = 1, Name = "Own", Address = "own.example", Password = "x+y" }); }, "profile_name", "Own", "apn_ppp_passwd", "x+y", "index", "1");
            apn = r.GetApns();
            Check("apn saved", apn.Profiles.Count == 2 && apn.Profiles[1].Password == "x+y");
            Sends("APN_PROC_EX", delegate { r.UseApn(apn.Profiles[1]); }, "apn_action", "set_default", "index", "1");
            Check("apn used", !r.GetApns().Auto && r.GetApns().CurrentName == "Own");
            Sends("APN_PROC_EX", delegate { r.UseAutomaticApn(); }, "apn_mode", "auto");
            Sends("APN_PROC_EX", delegate { r.DeleteApn(1); }, "apn_action", "delete");
            List<Operator> ops = r.ScanOperators();
            Check("operators", ops.Count == 3 && ops[0].StateText == "Current" && ops[1].Generation == "5G" && ops[1].Code == "24405");
            Sends("SET_NETWORK", delegate { r.RegisterOperator(ops[1]); }, "NetworkNumber", "24405", "Rat", "12");

            List<Station> st = r.GetStations();
            Check("devices", st.Count == 3 && st.Single(s => s.Name == "Desktop").Cable && st.Single(s => s.Name == "Laptop").FixedIp);
            Acl acl = r.GetAcl();
            acl.Blocked.Add(new KeyValuePair<string, string>("02:00:00:00:00:11", "Phone"));
            Sends("setDeviceAccessControlList", delegate { r.SetAcl(acl); }, "AclMode", "2", "BlackMacList", "02:00:00:00:00:99;02:00:00:00:00:11;", "BlackNameList", "Old tablet;Phone;");
            Sends("CHILD_MAC_RULE_ADD", delegate { r.SetTimeRules("02:00:00:00:00:11", new List<string> { "12+21:00,23:00,1" }, false); }, "child_mac_rule_info", "02:00:00:00:00:11;12+21:00,23:00,1;");
            Check("time rules", r.GetTimeRules("02:00:00:00:00:11").Single() == "12+21:00,23:00,1");
            Sends("CHILD_MAC_RULE_CLEAR", delegate { r.SetTimeRules("02:00:00:00:00:11", new List<string>(), true); });

            Dictionary<string, string> sim = r.GetSim();
            Check("sim numbers decrypted", sim["sim_msisdn"] == "+358400000009" && sim["sim_iccid"] == "8900000000000001234" && sim["sim_imsi"] == "001010000005678" && sim["sim_pinnumber"] == "3");
            Sends("ENABLE_PIN", delegate { r.SetPin("enable", "1234", null, true); }, "OldPinNumber", "1234", "sim_pin_save_flag", "1");
            Sends("ENABLE_PIN", delegate { r.SetPin("change", "1234", "4321", false); }, "NewPinNumber", "4321");
            Check("wrong pin", Error(delegate { r.SetPin("disable", "0000", null, false); }) == "RouterException: The SIM did not accept that PIN.");
            Sends("ENTER_PIN", delegate { r.UnlockSim("1234", null, true); }, "PinNumber", "1234");
            Sends("ENTER_PUK", delegate { r.UnlockSim("1234", "12345678", false); }, "PUKNumber", "12345678");
            Sends("DHCP_SETTING", delegate { r.SetLan("192.168.1.1", "255.255.255.0", true, "192.168.1.100", "192.168.1.200", "24", true); }, "lanDhcpType", "SERVER", "mac_ip_reset", "1");
            Check("update check", r.CheckForUpdate() == "TEST_B11");
            Sends("REBOOT_DEVICE", delegate { r.SetAndRestart("NR_BAND_LOCK", "nr_band_lock", "28,78"); });
            Sends("SHUTDOWN_DEVICE", r.Shutdown);
            Sends("RESTORE_FACTORY_SETTINGS_EXTEND", delegate { r.FactoryReset(false); }, "delete_user_data", "0");
            Check("refusal is reported", Error(delegate { r.Set("NO_SUCH_THING"); }) == "RouterException: The router rejected the change (failure).");

            using (WebClient c = new WebClient { Proxy = null }) c.DownloadString("http://" + root + "/_expire");
            Check("logs in again when the session ends", Error(delegate { r.GetWifi(); }) == null);
            Check("old password checked", Error(delegate { r.ChangePassword("nope", "Another1"); }) != null);
            Sends("CHANGE_PASSWORD", delegate { r.ChangePassword("Test-pass1", "Another-1"); }, "newPassword", "Another-1");
            Check("works after password change", Error(delegate { r.GetWifi(); }) == null);
            Sends("LOGOUT", r.Logout);
            // Several threads share one session in the app
            Parallel.For(0, 24, i => { if (i % 3 == 0) r.Set("SET_DEVICE_MTU", "mtu", "1500", "tcp_mss", "1460"); else if (i % 3 == 1) r.GetMessages(); else r.Get("signalbar"); });
            Check("parallel use", true);
            Check("unreachable", Error(delegate { new RouterApi("127.0.0.1:1").Get("x"); }) == "RouterException: Cannot reach the router at http://127.0.0.1:1.");

            Func<string, string, string, string, string> lan = (ip, mask, s, f) => Shell.CheckLan(ip, mask, true, s, f, "24");
            Check("lan ok", lan("192.168.1.1", "255.255.255.0", "192.168.1.2", "192.168.1.254") == null && lan("10.0.0.1", "255.0.0.0", "10.0.0.2", "10.9.0.1") == null && lan("172.16.0.1", "255.255.0.0", "172.16.0.2", "172.16.4.1") == null);
            Check("lan refused", new[] { lan("8.8.8.8", "255.255.255.0", "8.8.8.9", "8.8.8.10"), lan("192.168.1.1", "255.0.255.0", "192.168.1.2", "192.168.1.3"), lan("192.168.1.1", "255.255.255.0", "192.168.2.2", "192.168.2.3"),
                lan("192.168.1.5", "255.255.255.0", "192.168.1.2", "192.168.1.9"), lan("192.168.1.1", "255.255.255.0", "192.168.1.9", "192.168.1.2"), lan("192.168.1.0", "255.255.255.0", "192.168.1.2", "192.168.1.9") }.All(x => x != null));
            List<string> home = new List<string> { "192.168.85.1" }, other = new List<string> { "10.0.0.1" };
            Check("near the router", Shell.IsNear("192.168.85.1", home) && !Shell.IsNear("192.168.85.1", other) && !Shell.IsNear("192.168.85.1", new List<string>()) && Shell.IsNear("router.example", other));
            UsageHistory use = new UsageHistory();
            DateTime t0 = new DateTime(2026, 1, 1, 12, 0, 10, DateTimeKind.Utc);
            use.AddTotals(t0, 1000, 100); use.AddTotals(t0.AddSeconds(3), 1500, 110); use.AddTotals(t0.AddSeconds(6), 1600, 130); use.AddTotals(t0.AddSeconds(56), 1700, 131);
            double[][] hour = use.LastHour(t0.AddSeconds(56));
            Check("usage per minute", hour.Length == 60 && hour[58][0] == 600 && hour[58][1] == 30 && hour[59][0] == 100 && hour[59][1] == 1 && hour[57] == null);
            use.AddTotals(t0.AddSeconds(59), 5, 1); use.AddTotals(t0.AddSeconds(62), 9e12, 1); use.Break(); use.AddTotals(t0.AddSeconds(64), 1, 1); use.AddTotals(t0.AddMinutes(9), 999, 999);
            Check("usage ignores resets, corrections and gaps", use.LastHour(t0.AddMinutes(9)).Where(m => m != null).Sum(m => m[0] + m[1]) == 731);
            Check("usage forgets after an hour", use.LastHour(t0.AddMinutes(61)).All(m => m == null));
            SignalHistory level = new SignalHistory();
            level.Add(t0, -90); level.Add(t0.AddSeconds(3), -100); level.Add(t0.AddSeconds(6), 0);
            double[] mean = level.LastHour(t0)[59];
            Check("signal average", mean[0] / mean[1] == -95);
            Check("connected devices without login", new RouterApi(root).GetConnected().Count == 3);
            List<Station> two = new List<Station> { new Station { Ip = "192.168.85.2" }, new Station { Ip = "192.168.85.3" } };
            Check("own address", Shell.FindOwnIp("", two, new List<string> { "10.0.0.1", "192.168.85.3" }) == "192.168.85.3" && Shell.FindOwnIp("192.168.85.2", two, new List<string>()) == "192.168.85.2" && Shell.FindOwnIp("", two, new List<string>()) == "");
            Check("generation", Format.Generation("LTE") == "4G" && Format.Generation("ENDC") == "5G" && Format.Generation("No Service") == "" && Format.Generation("LTE_CA") == "4G+" && Format.Generation("HSPA") == "3G" && Format.Generation("SA") == "5G");
        }

        // ---------------------------------------------------------------- the window itself

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static T Get<T>(object o, string field) { return (T)o.GetType().GetField(field, Any).GetValue(o); }
        static object Call(object o, string method, params object[] args) { return o.GetType().GetMethods(Any).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(o, args); }

        static void Wait(int ms)
        {
            DispatcherFrame f = new DispatcherFrame();
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; };
            t.Start();
            Dispatcher.PushFrame(f);
        }

        static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(o, i);
                if (c is T) yield return (T)c;
                foreach (T x in Find<T>(c)) yield return x;
            }
        }

        static void Picture(FrameworkElement e, string file, bool full)
        {
            e.UpdateLayout();
            int w = (int)e.ActualWidth, h = (int)Math.Ceiling(e.ActualHeight);
            DrawingVisual v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle((Brush)Application.Current.Resources["Surface"], null, new Rect(0, 0, w, h));
                dc.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
            }
            RenderTargetBitmap b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            PngBitmapEncoder p = new PngBitmapEncoder();
            p.Frames.Add(BitmapFrame.Create(b));
            using (FileStream s = File.Create(file)) p.Save(s);
        }

        static void Click(DependencyObject from, string text)
        {
            ButtonBase b = Find<ButtonBase>(from).FirstOrDefault(x => x.IsVisible && (x.Content as string == text || System.Windows.Automation.AutomationProperties.GetName(x) == text));
            Check("button " + text, b != null);
            if (b == null) return;
            if (b is ToggleButton) ((ToggleButton)b).IsChecked = !(((ToggleButton)b).IsChecked == true) || b is RadioButton;
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Wait(250);
        }

        static void Logic()
        {
            DateTime t = new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc);
            Watch w = new Watch();
            Check("battery warns once", !w.BatteryLow(21, false) && w.BatteryLow(20, false) && !w.BatteryLow(15, false) && !w.BatteryLow(18, true) && w.BatteryLow(19, false) && !w.BatteryLow(0, false));
            Check("no drop before a connection", !w.Dropped(t, false, false) && !w.Dropped(t.AddMinutes(1), false, false));
            w.Dropped(t, true, false);
            Check("drop after 15 seconds, once", !w.Dropped(t.AddSeconds(3), false, false) && !w.Dropped(t.AddSeconds(12), false, false) && w.Dropped(t.AddSeconds(18), false, false) && !w.Dropped(t.AddSeconds(40), false, false));
            w.Dropped(t, true, false); w.Dropped(t.AddSeconds(3), false, true);
            Check("no drop warning when asked for", !w.Dropped(t.AddSeconds(30), false, false) && !w.Dropped(t.AddSeconds(60), false, false));
            w.Dropped(t, true, false); w.Lost();
            Check("no drop warning after leaving", !w.Dropped(t.AddSeconds(30), false, false) && !w.Dropped(t.AddSeconds(60), false, false));

            Counters c = new Counters();
            c.Add(t, 1e9);
            Check("pace needs a day", c.Pace(t.AddHours(20), 2e9) == -1 && Math.Abs(c.Pace(t.AddDays(2), 5e9) - 2e9) < 1);
            for (int i = 1; i < 20; i++) c.Add(t.AddDays(i), 1e9 * (i + 1));
            Check("a week of counters", c.Days.Count == 8 && Math.Abs(c.Pace(t.AddDays(19), 20e9) - 1e9) < 1);
            c.Add(t.AddDays(20), 5e6);
            Check("counters restart with the month", c.Days.Count == 1);
            Check("month start", Counters.NextStart(new DateTime(2026, 1, 31), 31) == new DateTime(2026, 2, 28) && Counters.NextStart(new DateTime(2026, 12, 5), 1) == new DateTime(2027, 1, 1) && Counters.NextStart(new DateTime(2026, 5, 3), 10) == new DateTime(2026, 5, 10) && Counters.NextStart(new DateTime(2026, 5, 3), 0) == new DateTime(2026, 6, 1));

            UsageHistory u = new UsageHistory();
            DateTime noon = DateTime.Now.Date.AddHours(12).ToUniversalTime();
            for (int i = 40; i >= 0; i--) { u.Hours.Load(noon.AddDays(-i), new[] { 100.0 + i, 10 }); u.Hours.Load(noon.AddDays(-i).AddHours(1), new[] { 50.0, 5 }); }
            double[][] week = Period.Read("week", u, u.Hours, noon.AddHours(3)), month = Period.Read("month", u, u.Hours, noon.AddHours(3)), day = Period.Read("day", u, u.Hours, noon.AddHours(3));
            Check("week and month", week.Length == 7 && week[6][0] == 150 && week[0][0] == 156 && month.Length == 30 && month[0][0] == 179 && month.All(m => m[1] == 15));
            Check("day", day.Length == 24 && day.Count(m => m != null) == 2 && day[20][0] == 100 && day[21][0] == 50);
            double[][] typical = Period.TypicalDay(u.Hours, noon.AddHours(3));
            Check("typical day", typical.Count(m => m != null) == 2 && typical[13][0] == 50 && typical[12][1] == 10);
            for (int i = 0; i < 24 * 200; i++) u.Hours.Record(noon.AddHours(i), 1, 1);
            Check("old hours are dropped", u.Hours.All().Count() == 24 * 62);

            string box = Environment.GetEnvironmentVariable("POCKETBARS_DATA") + "/move";
            if (Directory.Exists(box)) Directory.Delete(box, true);
            Directory.CreateDirectory(box + "/old");
            File.WriteAllText(box + "/old/settings.txt", "kept");
            AppSettings.MoveFolder(box + "/old", box + "/new");
            Check("old settings move", File.ReadAllText(box + "/new/settings.txt") == "kept" && !Directory.Exists(box + "/old"));
            Directory.CreateDirectory(box + "/old");
            AppSettings.MoveFolder(box + "/old", box + "/new");
            Check("newer settings are never replaced", File.ReadAllText(box + "/new/settings.txt") == "kept" && Directory.Exists(box + "/old"));

            Check("history size limit", Shell.Limit(Enumerable.Repeat("12345678", 100).ToList(), 95).Count == 9 && Shell.Limit(Enumerable.Repeat(new string('x', 1022), 60000).ToList(), 25 * 1024 * 1024).Sum(l => l.Length + 2) == 25 * 1024 * 1024);

            Func<string, string> pick = tag => Updates.Pick("{\"tag_name\":\"" + tag + "\"}", new Version(1, 1, 0, 0));
            Check("newer version", pick("v1.2.0") == "1.2.0" && pick("1.10.0") == "1.10.0" && pick("v1.1.0") == null && pick("v1.0.9") == null && pick("v2.0.0-beta") == null && Updates.Pick("not json", new Version(1, 0)) == null && Updates.Pick("[]", new Version(1, 0)) == null);
            Updates.Address = "http://" + root + "/_release";
            Check("version lookup", Updates.Newer() == "9.8.7");

            List<Spot> spots = new List<Spot> { new Spot { Name = "Window", Network = "4G", Dbm = -84 }, new Spot { Name = "Shelf", Network = "4G", Dbm = -95 } };
            Func<string, string, string, string> battery = (level, charger, care) => Shell.BatteryState(new Dictionary<string, string> { { "battery_vol_percent", level }, { "battery_charging", charger }, { "battery_protection", care } });
            Check("battery text", battery("85", "1", "1") == "Plugged in, protected" && battery("80", "1", "1") == "Plugged in, protected" && battery("79", "1", "1") == "Charging" && battery("85", "1", "0") == "Charging" && battery("85", "0", "1") == "On battery" && battery("85", "1", "") == "Charging");
            Check("spots", Spot.Compare(spots, "4G", -80) == "4 dB better than the best so far (Window)." && Spot.Compare(spots, "4G", -95).StartsWith("11 dB weaker") && Spot.Compare(spots, "4G", -83).StartsWith("About the same") && Spot.Compare(spots, "5G", -70).StartsWith("First reading on 5G") && Spot.Compare(new List<Spot>(), "4G", -90).StartsWith("Save this spot"));
        }

        /// <summary>Shows the home page of a real router. Only reads public status, never logs in.</summary>
        static void Live(string address, string folder)
        {
            root = address;
            Shell shell = Prepare(folder, "system");
            Get<AppSettings>(shell, "settings").Updates = false;
            shell.Start(true);
            Wait(4000);
            Check("status arrives", Get<Dictionary<string, string>>(shell, "last").Count > 5);
            Picture(Get<Grid>(shell, "root"), folder + "/live.png", false);
            Call(shell, "Exit");
        }

        /// <summary>Prints processor and memory use with only the icon, with the window open and after closing it.</summary>
        static void Cost(string folder)
        {
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Shell shell = Prepare(folder, "dark");
            AppSettings settings = Get<AppSettings>(shell, "settings");
            settings.Updates = false;
            settings.Password = "Test-pass1";
            shell.Start(true);
            Wait(3000);
            Measure("icon only, never opened");
            Get<Window>(shell, "window").Show();
            Wait(3000);
            Measure("Home behind others");
            Activate(shell, true);
            Measure("Home in use");
            Call(shell, "GoTo", "network");
            Wait(1500);
            Measure("Network open");
            Call(shell, "GoTo", "home");
            Wait(2000);
            Activate(shell, true);
            Get<Window>(shell, "window").Close();
            Wait(3000);
            Measure("window closed again");
            Measure("10 seconds later");
            Measure("20 seconds later");
            Call(shell, "Exit");
        }

        /// <summary>As if the window had the focus; tests must not take it from the user.</summary>
        static Cookie Activate(Shell shell, bool active)
        {
            Cookie c = Find<Cookie>(Get<Grid>(shell, "root")).First();
            c.SetValue(Cookie.ActiveProperty, active);
            return c;
        }

        static void Measure(string name)
        {
            const int seconds = 10; // at least one poll
            System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess();
            TimeSpan before = p.TotalProcessorTime;
            Wait(seconds * 1000);
            p.Refresh();
            Console.WriteLine("{0,-26} {1,5:0.0} % of a core {2,5} MB private {3,5} MB in use", name, (p.TotalProcessorTime - before).TotalSeconds / seconds * 100, p.PrivateMemorySize64 >> 20, p.WorkingSet64 >> 20);
        }

        static Shell Prepare(string folder, string theme)
        {
            Directory.CreateDirectory(folder);
            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(Ui.LoadTheme());
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Check("no crash: " + e.Exception, false); };
            Shell shell = new Shell();
            AppSettings settings = Get<AppSettings>(shell, "settings");
            settings.Address = root;
            Updates.Address = "http://" + root + "/_release"; // never GitHub from a test
            typeof(Shell).GetField("panelPlace", Any).SetValue(shell, new Point(-4000, 0));
            settings.Theme = theme;
            Window window = Get<Window>(shell, "window");
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -4000;
            if (theme == "system") { window.Show(); }
            Call(shell, "ApplyTheme");
            return shell;
        }

        static void Pages(string folder, string part)
        {
            Shell shell = Prepare(folder, part);
            Window window = Get<Window>(shell, "window");
            AppSettings settings = Get<AppSettings>(shell, "settings");
            Grid view = Get<Grid>(shell, "root");

            settings.Updates = part == "clicks";
            shell.Start(false); // no saved password, so this asks for one
            Wait(700);
            if (part == "light") Picture(view, folder + "/login.png", false);
            PasswordBox pw = Find<PasswordBox>(view).First();
            pw.Password = "wrong";
            Click(view, "Log in");
            Check("login error shown", Find<TextBlock>(view).Any(t => t.IsVisible && t.Text.StartsWith("Wrong password.")));
            pw.Password = "Test-pass1";
            Click(view, "Log in");
            Wait(500);
            Check("login closes", !Find<PasswordBox>(view).Any());
            Check("password not stored as text", !File.ReadAllText(Environment.GetEnvironmentVariable("POCKETBARS_DATA") + "/settings.txt").Contains("Test-pass1"));

            if (part != "clicks")
            {
                // An hour of made-up use, with ten minutes missing
                UsageHistory use = Get<UsageHistory>(shell, "usage");
                DateTime start = DateTime.UtcNow.AddMinutes(-60);
                double down = 0, up = 0;
                for (int i = 0; i < 1200; i++)
                {
                    int m = i / 20;
                    down += 4e4 + (m % 13 == 5 ? 1.2e6 : m > 35 && m < 48 ? 6e5 + 3e5 * Math.Sin(m) : 1e5 * (m % 4));
                    up += 2e4 + (m % 17 == 3 ? 3e5 : 3e4 * (m % 3));
                    if (m < 8 || m > 17) use.AddTotals(start.AddSeconds(i * 3), down, up);
                }
                use.Break();
                SignalHistory level = Get<SignalHistory>(shell, "signal");
                Dictionary<string, PresenceHistory> devices = Get<Dictionary<string, PresenceHistory>>(shell, "devices");
                PresenceHistory phone = devices["02:00:00:00:00:11"] = new PresenceHistory(), laptop = devices["02:00:00:00:00:12"] = new PresenceHistory();
                for (int i = 0; i < 60; i++)
                {
                    if (i > 7 && i < 18) continue;
                    level.Add(start.AddMinutes(i), -96 + 9 * Math.Sin(i / 5.0) - (i > 40 && i < 46 ? 14 : 0) + i % 3);
                    Get<PresenceHistory>(shell, "watched").Add(start.AddMinutes(i), true);
                    phone.Add(start.AddMinutes(i), i < 5 || i > 25 && i < 40 || i > 46);
                    if (i > 30) laptop.Add(start.AddMinutes(i), true);
                }
                UsageHistory pc = Get<UsageHistory>(shell, "ownUsage");
                for (int i = 0; i < 1200; i++) if (i < 160 || i > 350) pc.AddTotals(start.AddSeconds(i * 3), i * 9e4 + 3e6 * Math.Sin(i / 90.0), i * 1.5e4);
                pc.Break();
                // A month of made-up hours, with a day missing
                for (int i = 720; i > 1; i--)
                {
                    DateTime at = DateTime.UtcNow.AddHours(-i);
                    int hour = at.ToLocalTime().Hour;
                    if (i > 200 && i < 225) continue;
                    double busy = hour < 7 ? 2e6 : hour > 18 && hour < 23 ? 1.6e8 : 4e7;
                    use.Hours.Load(at, new[] { busy * (1 + i % 5 * 0.3), busy * 0.12 });
                    level.Hours.Load(at, new[] { -95 + 8 * Math.Sin(i / 9.0), 1 });
                }
                double month = 0;
                Counters counters = Get<Counters>(shell, "counters");
                month = counters.Days.Values.Last()[1];
                counters.Days[DateTime.Now.Date.AddDays(-3)] = new[] { DateTime.UtcNow.AddDays(-3).Ticks, month - 6e9 };
                string theme = part;
                foreach (string id in Get<Dictionary<string, RadioButton>>(shell, "nav").Keys)
                {
                    Call(shell, "GoTo", id);
                    Wait(700);
                    ScrollViewer s = Get<ScrollViewer>(shell, "scroller");
                    Check(theme + " " + id + " loads", !Find<Button>(s).Any(b => b.Content as string == "Try again"));
                    // Nothing may be cut off at the right edge
                    Check(theme + " " + id + " fits", ((FrameworkElement)s.Content).DesiredSize.Width <= s.ViewportWidth + 1);
                    Picture((FrameworkElement)s.Content, folder + "/" + theme + "-" + id + ".png", true);
                    if (id == "home") Picture(view, folder + "/" + theme + "-window.png", false);
                }
            }

            FieldInfo period = typeof(Shell).GetField("period", Any);
            if (part != "clicks")
            {
                foreach (string p in new[] { "day", "week", "month" })
                    foreach (string id in new[] { "home", "network" })
                    {
                        period.SetValue(shell, p);
                        Call(shell, "GoTo", id);
                        Wait(500);
                        Picture((FrameworkElement)Get<ScrollViewer>(shell, "scroller").Content, folder + "/" + part + "-" + id + "-" + p + ".png", true);
                    }
                Get<List<Spot>>(shell, "spots").AddRange(new[] { new Spot { Name = "Shelf", Network = "4G", Dbm = -102 }, new Spot { Name = "Kitchen window", Network = "4G", Dbm = -86 }, new Spot { Name = "Balcony door", Network = "5G", Dbm = -93 } });
                Click(view, "Find the best spot");
                Wait(1500);
                Picture((FrameworkElement)Get<ScrollViewer>(shell, "scroller").Content, folder + "/" + part + "-spot.png", true);
                Call(shell, "TogglePanel");
                Wait(700);
                Picture((FrameworkElement)Get<Window>(shell, "panel").Content, folder + "/" + part + "-panel.png", false);
                Call(shell, "Exit");
                return;
            }

            // Click through real controls and see what reaches the router
            Call(shell, "GoTo", "power");
            Wait(500);
            Sends("BATTERY_PROTECTION_SETTING", delegate { Click(view, "Protect the battery"); Wait(300); }, "battery_protection", "0");
            Call(shell, "GoTo", "network");
            Wait(500);
            Sends("SET_BEARER_PREFERENCE", delegate { Click(view, "4G only"); Wait(300); }, "BearerPreference", "Only_LTE");
            Sends("SET_CONNECTION_MODE", delegate { Click(view, "Use data abroad (roaming)"); Wait(300); }, "ConnectionMode", "auto_dial", "dial_roam_setting_option", "on");
            Sends("DISCONNECT_NETWORK", delegate { Click(view, "Mobile data"); Wait(500); });
            Call(shell, "GoTo", "data");
            Wait(500);
            Sends("DATA_LIMIT_SETTING", delegate { Click(view, "Save"); Wait(300); }, "flux_data_volume_limit_size", "100_1024", "flux_data_volume_limit_switch", "1", "flux_clear_date", "1");
            Call(shell, "GoTo", "router");
            Wait(600);
            Click(view, "Restart");
            Picture(view, folder + "/confirm.png", false);
            Log();
            Click(view, "Cancel");
            Check("cancel changes nothing", Log() == "[]");
            Click(view, "Factory reset");
            Click(view, "Reset");
            Check("reset needs the word", Log() == "[]" && Find<TextBlock>(view).Any(t => t.IsVisible && t.Text == "Type RESET in capital letters."));
            Click(view, "Cancel");
            Call(shell, "GoTo", "messages");
            Wait(500);
            Check("opening the page does not mark messages read", Log() == "[]");
            Find<ListBox>(view).First().SelectedIndex = 0;
            Wait(500);
            Check("opening a conversation marks it read", Log().Contains("SET_MSG_READ"));
            Picture(view, folder + "/conversation.png", false);

            Tray tray = Get<Tray>(shell, "tray");
            Call(shell, "GoTo", "app");
            Wait(300);
            Directory.CreateDirectory(AppSettings.Folder);
            string saved = File.ReadAllText(AppSettings.Folder + "/settings.txt");
            File.WriteAllText(AppSettings.Folder + "/settings.txt", saved.Replace("icon=letters", "icon=pixel"));
            Check("old icon name still works", AppSettings.Load().IconStyle == "bars");
            foreach (string name in new[] { "Pill", "Bars" })
            {
                Click(view, name);
                Check("icon style " + name, AppSettings.Load().IconStyle == name.ToLowerInvariant() && Get<string>(tray, "style") == name.ToLowerInvariant());
            }

            // Warnings can be turned off, and the app tells about a newer version
            Click(view, "Low battery");
            Click(view, "Lost connection");
            Check("warnings are saved", AppSettings.Load().Quiet.SetEquals(new[] { "battery", "drop" }));
            Click(view, "Lost connection");
            Check("warning back on", AppSettings.Load().Quiet.SetEquals(new[] { "battery" }));
            Click(view, "Check now");
            Wait(500);
            Check("new version found", Get<string>(shell, "newVersion") == "9.8.7");
            Click(view, "Look for new versions");
            Check("version check can be turned off", !AppSettings.Load().Updates && Get<string>(shell, "newVersion") == null);

            // Best spot: needs a few readings, then keeps a list
            Call(shell, "GoTo", "network");
            Wait(500);
            Click(view, "Week");
            Check("period is kept", Get<string>(shell, "period") == "week");
            Click(view, "Find the best spot");
            Check("signal is read faster", Get<DispatcherTimer>(shell, "timer").Interval.TotalSeconds == 1);
            Wait(4500);
            Click(view, "Save this spot");
            List<Spot> spots = Get<List<Spot>>(shell, "spots");
            Check("spot saved", spots.Count == 1 && spots[0].Dbm == -91 && spots[0].Name == "Spot 1" && spots[0].Network == "4G");
            Click(view, "Done");
            Wait(1300);
            Check("normal pace again", Get<DispatcherTimer>(shell, "timer").Interval.TotalSeconds == 3);

            // The panel from the icon
            Call(shell, "TogglePanel");
            Wait(700);
            Window panel = Get<Window>(shell, "panel");
            DependencyObject inside = (DependencyObject)panel.Content;
            Check("panel shows the network", panel.IsVisible && Find<TextBlock>(inside).Any(x => x.Text == "Example Mobile"));
            Sends("SET_BEARER_PREFERENCE", delegate { Click(inside, "5G"); Wait(600); }, "BearerPreference", "Only_5G");
            Check("panel says what happened", Get<TextBlock>(shell, "panelNote").Text == "Network type changed");
            Sends("CONNECT_NETWORK", delegate { Click(inside, "Connect"); Wait(600); });
            Check("panel follows the connection", Find<Button>(inside).Any(b => b.Content as string == "Disconnect"));
            Call(shell, "TogglePanel");
            Check("panel closes", !panel.IsVisible);

            // Following the hotspot: gone without the router, back with it
            Call(shell, "GoTo", "home");
            FieldInfo api = typeof(Shell).GetField("api", Any);
            object real = api.GetValue(shell);
            Call(shell, "GoTo", "home");
            Wait(600);
            Cookie badge = Activate(shell, false);
            Check("badge rests behind other windows", !badge.Turning);
            Activate(shell, true);
            Check("badge turns in use", badge.Turning);
            DispatcherTimer timer = Get<DispatcherTimer>(shell, "timer");
            Check("asks often while open", timer.Interval.TotalSeconds == 3);
            window.Hide();
            Check("badge stops when closed", !badge.Turning);
            Call(shell, "Poll");
            Wait(1000);
            int drawn = 0;
            System.Windows.Threading.DispatcherHookEventHandler count = (o, e) => { if (e.Operation.Priority == DispatcherPriority.Render) drawn++; };
            Dispatcher.CurrentDispatcher.Hooks.OperationCompleted += count;
            Wait(1000);
            Dispatcher.CurrentDispatcher.Hooks.OperationCompleted -= count;
            Check("nothing is drawn when closed: " + drawn, drawn < 10);
            Check("asks less often when closed", timer.Interval.TotalSeconds == 10);
            window.Show(); // not Open, which would take the focus from the user
            Call(shell, "Poll");
            Wait(400);
            Check("asks often again", timer.Interval.TotalSeconds == 3);
            window.Hide();
            settings.FollowHotspot = true;
            Wait(400);
            Check("icon shows at the router", tray.Visible);
            api.SetValue(shell, new RouterApi("127.0.0.1:1"));
            Call(shell, "Poll");
            Wait(4500);
            Check("icon hides away from the router", !tray.Visible);
            // While the icon is hidden, Windows shows no notifications for it
            Dictionary<string, string> visitors = Get<HashSet<string>>(shell, "known").ToDictionary(m => m, m => "");
            Check("first devices are known", visitors.Count == 3 && Get<string>(shell, "lastWarning") == null);
            Call(shell, "CheckDevices", visitors);
            Check("known devices are quiet", Get<string>(shell, "lastWarning") == null);
            visitors["02:00:00:00:00:77"] = "Guest";
            Call(shell, "CheckDevices", visitors);
            Check("new device warning", (Get<string>(shell, "lastWarning") ?? "").Contains("Guest joined"));
            settings.FollowHotspot = false;
            Call(shell, "ShowIcon");
            Check("icon stays without the setting", tray.Visible);
            settings.FollowHotspot = true;
            api.SetValue(shell, real);
            Call(shell, "OnNetworkChanged", null, null);
            Wait(1500);
            Check("icon returns", tray.Visible);
            settings.Save();
            Dictionary<string, PresenceHistory> seen = Get<Dictionary<string, PresenceHistory>>(shell, "devices");
            Check("devices are watched", seen.Count == 3 && seen.Values.All(x => x.LastHour(DateTime.UtcNow).Last(m => m != null)[0] > 0));
            Check("setting is saved", AppSettings.Load().FollowHotspot);

            // The history survives a restart, and its file stays small even when full
            string file = Environment.GetEnvironmentVariable("POCKETBARS_DATA") + "/history.txt";
            Get<UsageHistory>(shell, "usage").Hours.Load(DateTime.UtcNow.AddDays(-3), new[] { 123456789.5, 42 });
            Call(shell, "SaveHistory");
            DateTime written = File.GetLastWriteTimeUtc(file);
            Shell again = new Shell();
            Call(again, "LoadHistory");
            Check("history survives", Get<UsageHistory>(again, "usage").Hours.All().Any(x => x.Value[0] == 123456789.5 && x.Value[1] == 42) && Get<HashSet<string>>(again, "known").SetEquals(Get<HashSet<string>>(shell, "known"))
                && Get<SignalHistory>(again, "signal").All().Count() == Get<SignalHistory>(shell, "signal").All().Count() && Get<Counters>(again, "counters").Days.Count == 1 && Get<Dictionary<string, PresenceHistory>>(again, "devices").Count == Get<Dictionary<string, PresenceHistory>>(shell, "devices").Count);
            Call(shell, "Poll");
            Wait(4000);
            Check("polling does not write", File.GetLastWriteTimeUtc(file) == written);
            for (int i = 0; i < 5000; i++) Get<HashSet<string>>(again, "known").Add("02:00:00:00:" + i);
            for (int i = 0; i < 24 * 90; i++) { Get<UsageHistory>(again, "usage").Hours.Record(DateTime.UtcNow.AddHours(i - 24 * 90), 123456789.123 + i, 98765.4321); Get<SignalHistory>(again, "signal").Hours.Record(DateTime.UtcNow.AddHours(i - 24 * 90), -123456.789, 1200); }
            for (int d = 0; d < 32; d++) { PresenceHistory p = new PresenceHistory(); for (int i = 0; i < 60; i++) p.Add(DateTime.UtcNow.AddMinutes(i - 60), true); Get<Dictionary<string, PresenceHistory>>(again, "devices")["02:00:00:00:01:" + d] = p; }
            Call(again, "SaveHistory");
            Console.WriteLine("full history: " + new FileInfo(file).Length / 1024 + " KB");
            Check("full history stays small", new FileInfo(file).Length < 1024 * 1024);
            File.WriteAllText(file, "usage\tx\t1\t2\nrubbish\nusage-hours\t99999999999999999999\t1\t1\ndevice\t5\t1\t1\n");
            Call(again, "LoadHistory");
            Check("damaged history is skipped", true);

            // The colour follows the signal, and each level lights one more bar
            Func<int, bool, System.Drawing.Color> tone = (l, on) => { using (System.Drawing.Bitmap b = Tray.Draw(20, "4G", l, on, false)) return b.GetPixel(1, 18); };
            Func<int, int, int, System.Drawing.Color> pixel = (l, x, y) => { using (System.Drawing.Bitmap b = Tray.Draw(20, "4G", l, true, false, "bars")) return b.GetPixel(x, y); };
            Check("Bars icon colours", new[] { pixel(5, 2, 17), pixel(2, 2, 17), pixel(1, 2, 17) }.Distinct().Count() == 3 && pixel(5, 17, 17) == pixel(5, 2, 17) && pixel(3, 17, 17) != pixel(3, 2, 17));
            using (System.Drawing.Bitmap b = Tray.Draw(20, "4G", 5, true, false, "bars"))
                Check("Bars icon text", Enumerable.Range(0, 200).Count(i => b.GetPixel(i % 20, i / 20).ToArgb() == -1) > 15);
            Check("tray colours", new[] { tone(5, true), tone(2, true), tone(1, true), tone(5, false) }.Distinct().Count() == 4 && tone(3, true) == tone(5, true));
            Func<int, int> lit = l => { using (System.Drawing.Bitmap b = Tray.Draw(20, "4G", l, true, false)) return Enumerable.Range(0, 5).Count(i => b.GetPixel(1 + i * 4, 18).A == 255); };
            Check("tray bars", Enumerable.Range(0, 6).All(l => lit(l) == l));
            // Tray icon at the sizes Windows uses
            string[] styles = { "letters", "pill", "bars" };
            using (System.Drawing.Bitmap sheet = new System.Drawing.Bitmap(700, 600))
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(sheet))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                for (int row = 0; row < 6; row++)
                {
                    g.FillRectangle(row % 2 == 0 ? System.Drawing.Brushes.Black : System.Drawing.Brushes.WhiteSmoke, 0, row * 100, 700, 100);
                    string[] gen = { "5G", "4G", "4G+", "3G", "4G", "" };
                    int[] size = { 16, 16, 20, 24, 32, 16 };
                    for (int i = 0; i < 6; i++) using (System.Drawing.Bitmap b = Tray.Draw(size[i], gen[i], i == 5 ? 0 : 5 - i, i != 4 && i != 5, row % 2 == 1, styles[row / 2])) g.DrawImage(b, 10 + i * 115, row * 100 + 2, 96, 96);
                }
                sheet.Save(folder + "/tray.png");
            }
            Call(shell, "Exit");
        }
    }
}
