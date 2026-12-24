// The SIM, Data usage, Power, Router, Radio and App settings pages.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ZteClient
{
    partial class Shell
    {
        // ---------------------------------------------------------------- SIM and codes

        FrameworkElement SimPage()
        {
            return Ui.Stack(0, Section(delegate { return api.GetSim(); }, SimCards), UssdCard());
        }

        UIElement SimCards(Dictionary<string, string> d, Action reload)
        {
            string modem = V(d, "modem_main_state"), left = V(d, "sim_pinnumber"), pukLeft = V(d, "puknumber");
            bool needsPuk = modem == "modem_waitpuk" || left == "0" && pukLeft != "0" && pukLeft != "", needsPin = modem == "modem_waitpin";
            string state = needsPuk ? "Locked. The PUK code is needed." : needsPin ? "Waiting for the PIN code." : modem == "modem_init_complete" ? "Ready"
                : modem == "modem_sim_undetected" || modem == "modem_undetected" ? "No SIM card" : modem == "modem_sim_destroy" ? "The SIM card does not work." : modem == "modem_imsi_waitnck" ? "Locked to another operator" : Or(modem, "Unknown");
            Border card = Ui.Card(Heading("SIM card"), Fact("State", state), Fact("Phone number", V(d, "sim_msisdn")), Fact("SIM card number (ICCID)", Mask(V(d, "sim_iccid"))),
                Fact("Subscriber number (IMSI)", Mask(V(d, "sim_imsi"))));

            PasswordBox pin = new PasswordBox { MaxLength = 8 }, puk = new PasswordBox { MaxLength = 8 }, newPin = new PasswordBox { MaxLength = 8 }, repeat = new PasswordBox { MaxLength = 8 };
            CheckBox keep = Ui.Switch(V(d, "sim_pin_save_flag") == "1");
            Func<PasswordBox, bool> valid = b => Regex.IsMatch(b.Password, "^\\d{4,8}$");
            UIElement keepItem = Ui.Item("Remember the PIN on the router", "It is not asked again after a restart.", keep);
            TextBlock tries = Ui.Text(left == "" ? "" : left + " tries left. After that the SIM needs its PUK code.", "Hint");
            Border lockCard;
            if (needsPuk)
                lockCard = Ui.Card(Heading("Unlock with PUK"), Ui.Text("The PUK comes from your operator." + (pukLeft == "" ? "" : " Tries left: " + pukLeft + ". After that the SIM stops working for good."), "Hint"), Ui.Field("PUK", puk), Ui.Columns(Ui.Field("New PIN", newPin), Ui.Field("Repeat new PIN", repeat)), keepItem,
                    Ui.Button("Unlock", "Filled", delegate
                    {
                        if (!Regex.IsMatch(puk.Password, "^\\d{8}$")) { Snack("The PUK has 8 numbers."); return; }
                        if (!valid(newPin) || newPin.Password != repeat.Password) { Snack("Write the same new PIN twice, 4 to 8 numbers."); return; }
                        string u = puk.Password, n = newPin.Password; bool k = keep.IsChecked == true;
                        Do("SIM unlocked", delegate { api.UnlockSim(n, u, k); }, reload, reload);
                    }));
            else if (needsPin)
                lockCard = Ui.Card(Heading("Unlock the SIM"), tries, Ui.Field("PIN", pin), keepItem, Ui.Button("Unlock", "Filled", delegate
                {
                    if (!valid(pin)) { Snack("A PIN has 4 to 8 numbers."); return; }
                    string p = pin.Password; bool k = keep.IsChecked == true;
                    Do("SIM unlocked", delegate { api.UnlockSim(p, null, k); }, reload, reload);
                }));
            else
            {
                bool on = V(d, "sim_pin_status") == "1" || V(d, "pin_status") == "1";
                Action<string> change = action =>
                {
                    if (!valid(pin)) { Snack("Enter the current PIN, 4 to 8 numbers."); return; }
                    if (action == "change" && (!valid(newPin) || newPin.Password != repeat.Password)) { Snack("Write the same new PIN twice, 4 to 8 numbers."); return; }
                    string p = pin.Password, n = newPin.Password; bool k = keep.IsChecked == true;
                    Do(action == "enable" ? "PIN turned on" : action == "disable" ? "PIN turned off" : "PIN changed", delegate { api.SetPin(action, p, n, k); }, reload, reload);
                };
                lockCard = on
                    ? Ui.Card(Heading("PIN code"), Ui.Text("The SIM asks for its PIN when the router starts.", "Body"), tries, Ui.Field("Current PIN", pin), Ui.Columns(Ui.Field("New PIN", newPin), Ui.Field("Repeat new PIN", repeat)), keepItem,
                        Ui.Buttons(Ui.Button("Change PIN", "Filled", delegate { change("change"); }), Ui.Button("Turn PIN off", "Tonal", delegate { change("disable"); })))
                    : Ui.Card(Heading("PIN code"), Ui.Text("The PIN is off, so anyone can use the SIM in another device.", "Body"), tries, Ui.Field("Current PIN", pin), keepItem,
                        Ui.Button("Turn PIN on", "Filled", delegate { change("enable"); }));
            }
            return Ui.Stack(0, card, lockCard);
        }

        UIElement UssdCard()
        {
            TextBox code = new TextBox { MaxLength = 60 };
            TextBlock answer = Ui.Text("", "Body"), label = Ui.Text("Service code, such as *100#", "Hint");
            System.Windows.Automation.AutomationProperties.SetName(code, "Service code");
            answer.Visibility = Visibility.Collapsed;
            bool waiting = false;
            Button end = null;
            end = Ui.Button("End session", "TextButton", delegate
            {
                Do("Session ended", delegate { api.CancelUssd(); });
                waiting = false;
                label.Text = "Service code, such as *100#";
                end.Visibility = Visibility.Collapsed;
            });
            end.Visibility = Visibility.Collapsed;
            Button send = null;
            send = Ui.Button("Send", "Filled", delegate
            {
                string text = code.Text.Trim();
                bool reply = waiting;
                if (!Regex.IsMatch(text, @"^[0-9*#+]+$") && !reply || text == "") { Snack("Use numbers, * and #."); return; }
                send.IsEnabled = false;
                Load(delegate { return api.SendUssd(text, reply); }, r =>
                {
                    send.IsEnabled = true;
                    answer.Text = r.Text;
                    answer.Visibility = Visibility.Visible;
                    code.Text = "";
                    waiting = r.WantsAnswer;
                    label.Text = waiting ? "Your answer" : "Service code, such as *100#";
                    end.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
                }, error => { send.IsEnabled = true; waiting = false; end.Visibility = Visibility.Collapsed; label.Text = "Service code, such as *100#"; Snack(error); });
            });
            return Ui.Card(Heading("Service codes (USSD)"), answer, Ui.Stack(5, label, code), Ui.Buttons(send, end));
        }

        // ---------------------------------------------------------------- Data usage

        FrameworkElement DataPage()
        {
            return Section(delegate
            {
                return Read("flux_data_volume_limit_switch", "flux_data_volume_limit_unit", "flux_data_volume_limit_size", "flux_data_volume_alert_percent", "flux_auto_clear_flow_data_switch",
                    "flux_clear_date", "flux_limited_disconnect", "flux_monthly_rx_bytes", "flux_monthly_tx_bytes", "flux_monthly_time");
            }, DataCards);
        }

        UIElement DataCards(Dictionary<string, string> d, Action reload)
        {
            double rx = Format.Number(V(d, "flux_monthly_rx_bytes")), tx = Format.Number(V(d, "flux_monthly_tx_bytes")), seconds = Format.Number(V(d, "flux_monthly_time")), limit = LimitBytes(d);
            bool byTime = V(d, "flux_data_volume_limit_unit") == "time", limited = V(d, "flux_data_volume_limit_switch") == "1";
            double hours = byTime ? Format.Number(V(d, "flux_data_volume_limit_size")) : 0;
            double share = !limited ? 0 : byTime ? (hours > 0 ? seconds / 3600 / hours : 0) : limit > 0 ? (rx + tx) / limit : 0;
            TextBlock total = Ui.Text(Format.Size(rx + tx), "Headline");
            Border usage = Ui.Card(Heading("This month"), total, limited ? new WavyProgress { Value = share } : null,
                Ui.Text(limited ? (share * 100).ToString("0") + "% of " + (byTime ? hours + " hours" : Format.Size(limit)) + " used" : "No limit set", "Hint"),
                Fact("Downloaded", Format.Size(rx)), Fact("Uploaded", Format.Size(tx)), Fact("Time online", Format.Duration(seconds)), Fact("At this pace", PaceText(d)),
                Ui.Buttons(Ui.Button("Correct usage", "Tonal", delegate { CorrectUsage(rx + tx, seconds, reload); }),
                    Ui.Button("Reset to zero", "TextButton", delegate
                    {
                        Confirm("Reset this month's counters?", "Data and time used start again from zero. Your operator's own counter is not affected.", "Reset", true, delegate
                        {
                            Do("Counters reset", delegate { api.Set("FLOW_CALIBRATION_MANUAL", "calibration_way", "data", "time", "0", "data", "0"); api.Set("FLOW_CALIBRATION_MANUAL", "calibration_way", "time", "time", "0", "data", "0"); }, delegate { counters.Days.Clear(); reload(); });
                        });
                    })));

            CheckBox on = Ui.Switch(limited), cut = Ui.Switch(V(d, "flux_limited_disconnect") == "1"), clear = Ui.Switch(V(d, "flux_auto_clear_flow_data_switch") == "on");
            string[] size = V(d, "flux_data_volume_limit_size").Split('_');
            Segments kind = new Segments("Limit type", new Choice("Data", "data"), new Choice("Time online", "time")) { Value = byTime ? "time" : "data" };
            TextBox amount = new TextBox { Text = Or(size[0], byTime ? "100" : "50"), MaxLength = 7 }, alert = new TextBox { Text = Or(V(d, "flux_data_volume_alert_percent"), "80"), MaxLength = 3 };
            Picker unit = new Picker("Unit", new Choice("MB", "1"), new Choice("GB", "1024"), new Choice("TB", "1048576")) { Value = size.Length > 1 ? size[1] : "1024" };
            Picker day = new Picker("Start of month", Enumerable.Range(1, 31).Select(i => new Choice("Day " + i, i.ToString())).ToArray()) { Value = Or(V(d, "flux_clear_date"), "1"), Width = 130 };
            StackPanel unitField = Ui.Field("Unit", unit);
            StackPanel details = Ui.Stack(12, kind, Ui.Columns(Ui.Field("Limit", amount), unitField, Ui.Field("Warn at (%)", alert)), Ui.Item("Disconnect at the limit", "Mobile data stops until you turn it on again.", cut));
            Action show = delegate { details.Visibility = on.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; unitField.Visibility = kind.Value == "data" ? Visibility.Visible : Visibility.Hidden; };
            on.Click += delegate { show(); };
            kind.Picked = delegate { show(); };
            show();
            Border plan = Ui.Card(Heading("Monthly limit"), Ui.Item("Use a limit", null, on), details,
                Ui.Item("Reset counters every month", null, clear), Ui.Item("Month starts on", null, day),
                Ui.Button("Save", "Filled", delegate
                {
                    List<string> p = new List<string>();
                    if (on.IsChecked == true)
                    {
                        bool isData = kind.Value == "data";
                        string text = amount.Text.Trim().Replace(',', '.');
                        double a = Format.Number(text);
                        int percent;
                        if (a <= 0 || !Regex.IsMatch(text, isData ? @"^\d+(\.\d{1,2})?$" : @"^\d+$")) { Snack(isData ? "Enter the limit as a number, such as 50 or 1.5." : "Enter the limit in whole hours."); return; }
                        if (!int.TryParse(alert.Text, out percent) || percent < 1 || percent > 100) { Snack("The warning level must be from 1 to 100 percent."); return; }
                        p.AddRange(new[] { "flux_data_volume_limit_unit", kind.Value, "flux_data_volume_limit_size", isData ? text + "_" + unit.Value : text, "flux_data_volume_alert_percent", percent.ToString() });
                    }
                    p.AddRange(new[] { "flux_auto_clear_flow_data_switch", clear.IsChecked == true ? "on" : "off", "flux_clear_date", day.Value, "flux_limited_disconnect", cut.IsChecked == true ? "1" : "0",
                        "flux_data_volume_limit_switch", on.IsChecked == true ? "1" : "0", "notify_deviceui_enable", "0" });
                    Do("Data limit saved", delegate { api.Set("DATA_LIMIT_SETTING", p.ToArray()); }, reload);
                }));
            return Ui.Stack(0, usage, TypicalDayCard(), plan);
        }

        /// <summary>Which hours of the day use the most data.</summary>
        Border TypicalDayCard()
        {
            double[][] day = Period.TypicalDay(usage.Hours, DateTime.UtcNow);
            if (usage.Hours.All().Count() < 24) return Ui.Card(Heading("A typical day"), Ui.Text("Shows which hours use the most data, once the app has been running for 24 hours in total.", "Hint"));
            UsageGraph graph = new UsageGraph { Height = 80 };
            Action refresh;
            StackPanel legend = UsageLegend(graph, "Average data use by hour", delegate { return day; }, out refresh, null, (i, n) => i.ToString("00") + ":00", "Average");
            refresh();
            int top = Enumerable.Range(0, 24).OrderByDescending(i => day[i] == null ? 0 : day[i][0] + day[i][1]).First();
            return Ui.Card(GraphHead("A typical day", legend), graph, Axis(new[] { "00:00", "12:00", "24:00" }),
                Ui.Text("Most data is used between " + top.ToString("00") + ":00 and " + ((top + 1) % 24).ToString("00") + ":00. Based on the last 30 days, while this app was running.", "Hint"));
        }

        Border WarningsCard()
        {
            StackPanel rows = Ui.Stack(4, Heading("Warnings"));
            foreach (string[] w in new[] { new[] { "battery", "Low battery", "When the router has 20% left and is not charging." }, new[] { "drop", "Lost connection", "When the router loses its mobile connection." },
                new[] { "device", "New devices", "When a device joins for the first time." }, new[] { "data", "Data running out", "When your data would not last the month. Needs a limit on the Data usage page." } })
            {
                string kind = w[0];
                CheckBox box = Ui.Switch(!settings.Quiet.Contains(kind));
                box.Click += delegate { if (box.IsChecked == true) settings.Quiet.Remove(kind); else settings.Quiet.Add(kind); Snack(settings.Save()); };
                rows.Children.Add(Ui.Item(w[1], w[2], box));
            }
            return Ui.Card(rows);
        }

        async void CorrectUsage(double bytes, double seconds, Action reload)
        {
            System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
            string oldData = (bytes / 1073741824).ToString("0.##", c), oldTime = (seconds / 3600).ToString("0.#", c);
            TextBox data = new TextBox { Text = oldData, MaxLength = 9 }, time = new TextBox { Text = oldTime, MaxLength = 6 };
            if (!await Dialog("Correct usage", Ui.Stack(14, Ui.Text("Use the numbers from your operator if they differ from the router's.", "Hint"), Ui.Field("Data used (GB)", data), Ui.Field("Time online (hours)", time)), "Save",
                Check(delegate { return Regex.IsMatch(data.Text.Replace(',', '.'), @"^\d+(\.\d+)?$") && Regex.IsMatch(time.Text.Replace(',', '.'), @"^\d+(\.\d+)?$") ? null : "Enter numbers, such as 12.5."; }))) return;
            string newData = data.Text.Replace(',', '.'), newTime = time.Text.Replace(',', '.');
            // Only send what was edited, so rounding does not change the other counter.
            Do("Usage corrected", delegate
            {
                if (newData != oldData) api.Set("FLOW_CALIBRATION_MANUAL", "calibration_way", "data", "time", "0", "data", Math.Round(Format.Number(newData) * 1073741824).ToString("0", c));
                if (newTime != oldTime) api.Set("FLOW_CALIBRATION_MANUAL", "calibration_way", "time", "time", Math.Round(Format.Number(newTime) * 3600).ToString("0", c), "data", "0");
            }, delegate { counters.Days.Clear(); reload(); });
        }

        // ---------------------------------------------------------------- Power

        FrameworkElement PowerPage()
        {
            TextBlock level = Ui.Text("", "Headline"), state = Ui.Text("", "Hint");
            WavyProgress bar = new WavyProgress();
            onStatus.Add(s =>
            {
                level.Text = Or(V(s, "battery_vol_percent"), "\u2014") + "%";
                bar.Value = Format.Number(V(s, "battery_vol_percent")) / 100;
                state.Text = V(s, "battery_charging") == "1" ? "Charging" : "On battery";
            });
            return Ui.Stack(0, Ui.Card(Heading("Battery"), level, bar, state),
                Section(delegate { return Read("battery_protection", "power_supply_mode", "router_bw_switch", "indicator_light_switch"); }, (d, reload) => Ui.Card(Heading("Battery care"),
                    Toggle("Protect the battery", "Stops charging at about 80% so the battery lasts longer.", d, "BATTERY_PROTECTION_SETTING", "battery_protection"),
                    Toggle("Always plugged in", "Keeps the battery at 40\u201360% when the router stays on the charger.", d, "POWER_SUPPLY_SETTING", "power_supply_mode"),
                    Toggle("Power saving", "Limits speed so the battery lasts longer.", d, "SPEED_LIM_POWER_SAVE_SET", "router_bw_switch"),
                    Toggle("Indicator light", null, d, "INDICATOR_LIGHT_SETTING", "indicator_light_switch"))));
        }

        // ---------------------------------------------------------------- Router

        FrameworkElement RouterPage()
        {
            return Ui.Stack(0,
                Section(delegate { return Read("model_name", "wa_inner_version", "cr_version", "hardware_version", "imei", "mac_address", "wan_ipaddr", "ipv6_wan_ipaddr", "lan_ipaddr", "msisdn"); }, (d, reload) =>
                    Ui.Card(Heading("About"), Fact("Model", V(d, "model_name")), Fact("Software", V(d, "wa_inner_version")), Fact("Hardware", V(d, "hardware_version")), Fact("IMEI", V(d, "imei")),
                        Fact("MAC address", V(d, "mac_address")), Fact("Internet address (IPv4)", V(d, "wan_ipaddr")), Fact("Internet address (IPv6)", V(d, "ipv6_wan_ipaddr")))),
                Section(delegate { Dictionary<string, string> d = Read("new_version_state", "battery_vol_percent"); Merge(d, api.GetObject("GetUpgAutoSetting")); return d; }, UpdateCard),
                Section(delegate { return Read("lan_ipaddr", "lan_netmask", "dhcpEnabled", "dhcpStart", "dhcpEnd", "dhcpLease_hour", "mtu", "tcp_mss"); }, LanCards),
                Section(delegate { return Read("usb_port_switch", "usb_network_protocal", "Language"); }, UsbCard),
                Section(delegate
                {
                    return Read("reboot_schedule_enable", "reboot_schedule_mode", "reboot_hour1", "reboot_min1", "reboot_hour2", "reboot_min2", "reboot_timeframe_hours1", "reboot_timeframe_hours2",
                        "reboot_dow", "reboot_dod", "systime_mode", "sntp_syn_done", "nitz_sync_flag");
                }, ScheduleCard),
                PasswordCard(), RestartCard());
        }

        UIElement UpdateCard(Dictionary<string, string> d, Action reload)
        {
            bool roaming = V(d, "UpgRoamPermission") == "1", auto = V(d, "UpgMode") == "1";
            string interval = Or(V(d, "UpgIntervalDay"), "15");
            TextBlock state = Ui.Text("", "Body");
            state.Visibility = Visibility.Collapsed;
            Button install = Ui.Button("Install", "Filled", delegate
            {
                if (Format.Number(V(last, "battery_vol_percent")) <= 30 && V(last, "battery_charging") != "1") { Snack("Charge the router above 30% before updating."); return; }
                Confirm("Install the update?", "The router downloads and installs it, then restarts. The internet is off for several minutes. Keep the router on its charger.", "Install", false,
                    delegate { Do("The update has started", delegate { api.Set("IF_UPGRADE", "select_op", "1"); }); });
            });
            install.Visibility = Visibility.Collapsed;
            Action<string> found = v =>
            {
                state.Visibility = Visibility.Visible;
                state.Text = v == null ? "The router is up to date." : "Available: " + v;
                install.Visibility = v == null ? Visibility.Collapsed : Visibility.Visible;
            };
            string now = V(d, "new_version_state");
            if (now == "1" || now == "version_has_new_critical_software" || now == "version_has_new_optional_software") found("new version");
            Action<bool, bool> save = (a, r) => api.Set("SetUpgAutoSetting", "UpgMode", a ? "1" : "0", "UpgIntervalDay", interval, "UpgRoamPermission", r ? "1" : "0");
            return Ui.Card(Heading("Software update"), state,
                Ui.Buttons(install, Ui.Button("Check now", "Tonal", delegate { Load(delegate { return api.CheckForUpdate(); }, found); })),
                Toggle("Update automatically", "The router sends its IMEI, serial number and version to ZTE when it checks.", auto, on => save(on, roaming), reload),
                Toggle("Update while roaming", null, roaming, on => save(auto, on), reload));
        }

        static uint IpNumber(string s)
        {
            IPAddress a;
            if (!Regex.IsMatch(s, @"^\d{1,3}(\.\d{1,3}){3}$") || !IPAddress.TryParse(s, out a)) return 0;
            byte[] b = a.GetAddressBytes();
            return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3];
        }

        /// <summary>Returns what is wrong with the local network settings, or null.</summary>
        public static string CheckLan(string ip, string mask, bool dhcp, string start, string end, string lease)
        {
            uint i = IpNumber(ip), m = IpNumber(mask), s = IpNumber(start), e = IpNumber(end), host = ~m;
            int hours;
            bool isPrivate = i >> 24 == 10 || i >> 20 == 0xAC1 || i >> 16 == 0xC0A8;
            if (!isPrivate) return "The router address must be a private one, such as 192.168.1.1.";
            if (m == 0 || (host & (host + 1)) != 0 || host < 3) return "The subnet mask is not valid. Usually it is 255.255.255.0.";
            if ((i & host) == 0 || (i & host) == host) return "The router address cannot be the first or last address of its network.";
            if (!dhcp) return null;
            if ((s & m) != (i & m) || (e & m) != (i & m) || (s & host) == 0 || (e & host) == host) return "The address range must be in the same network as the router.";
            if (s > e) return "The range must start before it ends.";
            if (i >= s && i <= e) return "The range must not include the router's own address.";
            if (!int.TryParse(lease, out hours) || hours < 1 || hours > 65535) return "The lease time must be at least 1 hour.";
            return null;
        }

        UIElement LanCards(Dictionary<string, string> d, Action reload)
        {
            string oldIp = V(d, "lan_ipaddr"), oldMask = V(d, "lan_netmask");
            TextBox ip = new TextBox { Text = oldIp }, mask = new TextBox { Text = oldMask }, start = new TextBox { Text = V(d, "dhcpStart") }, end = new TextBox { Text = V(d, "dhcpEnd") },
                lease = new TextBox { Text = Regex.Match(V(d, "dhcpLease_hour"), "\\d+").Value }, mtu = new TextBox { Text = V(d, "mtu") }, mss = new TextBox { Text = V(d, "tcp_mss") };
            CheckBox dhcp = Ui.Switch(V(d, "dhcpEnabled") == "1");
            FrameworkElement range = Ui.Columns(Ui.Field("First address", start), Ui.Field("Last address", end), Ui.Field("Lease (hours)", lease));
            Action show = delegate { range.Visibility = dhcp.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; };
            dhcp.Click += delegate { show(); };
            show();
            Border lan = Ui.Card(Heading("Local network"), Ui.Columns(Ui.Field("Router address", ip), Ui.Field("Subnet mask", mask)),
                Ui.Item("Give addresses to devices (DHCP)", "Without this every device needs an address set by hand.", dhcp), range,
                Ui.Button("Save", "Filled", delegate
                {
                    string i = ip.Text.Trim(), m = mask.Text.Trim(), s = start.Text.Trim(), e = end.Text.Trim(), l = lease.Text.Trim();
                    bool on = dhcp.IsChecked == true;
                    string problem = CheckLan(i, m, on, s, e, l);
                    if (problem != null) { Snack(problem); return; }
                    bool moved = i != oldIp;
                    bool subnet = (IpNumber(i) & IpNumber(m)) != (IpNumber(oldIp) & IpNumber(oldMask)) || m != oldMask;
                    Confirm("Change the local network?", "Every device is disconnected while the router restarts its network." + (moved ? " Its new address is " + i + ". This app switches to it." : ""), "Change", moved, delegate
                    {
                        Do("Local network changed. Devices reconnect in a moment.", delegate { api.SetLan(i, m, on, s, e, l, subnet); }, delegate
                        {
                            if (moved)
                            {
                                settings.Address = i;
                                Snack(settings.Save());
                                api = new RouterApi(i) { Password = api.Password };
                            }
                        });
                    });
                }));
            Border packet = Ui.Card(Heading("Packet size"), Ui.Text("Change only if your operator tells you to.", "Hint"), Ui.Columns(Ui.Field("MTU (1300\u20131500)", mtu), Ui.Field("TCP MSS (1260\u20131460)", mss)),
                Ui.Button("Save", "Tonal", delegate
                {
                    int a, b;
                    if (!int.TryParse(mtu.Text, out a) || a < 1300 || a > 1500) { Snack("MTU must be from 1300 to 1500."); return; }
                    if (!int.TryParse(mss.Text, out b) || b < 1260 || b > 1460) { Snack("TCP MSS must be from 1260 to 1460."); return; }
                    if (a - b < 40) { Snack("TCP MSS must be at least 40 smaller than MTU."); return; }
                    Do("Packet size saved", delegate { api.Set("SET_DEVICE_MTU", "mtu", a.ToString(), "tcp_mss", b.ToString()); });
                }));
            return Ui.Stack(0, lan, packet);
        }

        UIElement UsbCard(Dictionary<string, string> d, Action reload)
        {
            string old = V(d, "usb_network_protocal"), oldLanguage = V(d, "Language");
            Segments protocol = new Segments("USB network type", new Choice("Automatic", "0"), new Choice("RNDIS (Windows)", "1"), new Choice("CDC-ECM (Mac, Linux)", "2")) { Value = old };
            protocol.Picked = v => Confirm("Change the USB network type?", "The router restarts to apply this. The internet is off for a minute or two.", "Change and restart", false,
                delegate { Do("Router is restarting", delegate { api.SetAndRestart("SET_USB_NETWORK_PROTOCAL", "usb_network_protocal", v); }, null, reload); }, delegate { protocol.Value = old; });
            Picker language = new Picker("Web page language", new[] { "en|English", "fi|Suomi", "sv|Svenska", "no|Norsk", "de|Deutsch", "fr|Fran\u00E7ais", "es|Espa\u00F1ol", "es-419|Espa\u00F1ol (Latinoam\u00E9rica)", "it|Italiano",
                "pt|Portugu\u00EAs", "pt-br|Portugu\u00EAs (Brasil)", "ru|\u0420\u0443\u0441\u0441\u043A\u0438\u0439", "et|Eesti", "lt|Lietuvi\u0173", "zh-cn|\u4E2D\u6587" }.Select(x => new Choice(x.Split('|')[1], x.Split('|')[0])).ToArray()) { Value = oldLanguage, Width = 220 };
            language.Picked = v => Do("Web page language changed", delegate { api.Set("SET_WEB_LANGUAGE", "Language", v); }, null, reload);
            CheckBox port = Ui.Switch(V(d, "usb_port_switch") == "1");
            port.Click += delegate
            {
                bool on = port.IsChecked == true;
                Action apply = delegate { Do(on ? "USB data turned on" : "USB data turned off", delegate { api.Set("USB_PORT_SETTING", "usb_port_switch", on ? "1" : "0"); }, null, delegate { port.IsChecked = !on; }); };
                if (on) apply();
                else Confirm("Turn USB data off?", "A computer connected by cable loses its connection. If this PC uses the cable, you need Wi-Fi to turn it back on.", "Turn off", true, apply, delegate { port.IsChecked = true; });
            };
            return Ui.Card(Heading("USB and language"), Ui.Item("USB data", "Lets a computer use the internet through the cable.", port), Ui.Text("USB network type", "Body"), protocol,
                Ui.Item("Language of the router's web page", null, language));
        }

        UIElement ScheduleCard(Dictionary<string, string> d, Action reload)
        {
            bool synced = new[] { "sntp", "nitz", "manual" }.Contains(V(d, "systime_mode")) || V(d, "sntp_syn_done") == "1" || V(d, "nitz_sync_flag") == "1";
            CheckBox on = Ui.Switch(V(d, "reboot_schedule_enable") == "1");
            bool weekly = V(d, "reboot_schedule_mode") != "2";
            Segments mode = new Segments("Restart rhythm", new Choice("Every week", "1"), new Choice("Every few days", "2")) { Value = weekly ? "1" : "2" };
            Picker day = new Picker("Day", new[] { 1, 2, 3, 4, 5, 6, 0 }.Select(i => new Choice(((DayOfWeek)i).ToString(), i.ToString())).ToArray()) { Value = Or(V(d, "reboot_dow"), "1") };
            Picker every = new Picker("Days between restarts", Enumerable.Range(1, 30).Select(i => new Choice(i == 1 ? "Every day" : "Every " + i + " days", i.ToString())).ToArray()) { Value = Or(V(d, "reboot_dod"), "7") };
            Func<string, string> number = s => ((int)Format.Number(s)).ToString();
            Func<string, Choice[]> windows = value => Enumerable.Range(0, 12).Select(i => i * 2).Union(new[] { (int)Format.Number(value) }).OrderBy(h => h)
                .Select(h => new Choice(h.ToString("00") + ":00 \u2013 " + (h + 2).ToString("00") + ":00", h.ToString())).ToArray();
            Picker time1 = new Picker("Time", windows(V(d, "reboot_hour1"))) { Value = number(V(d, "reboot_hour1")) }, time2 = new Picker("Time", windows(V(d, "reboot_hour2"))) { Value = number(V(d, "reboot_hour2")) };
            FrameworkElement week = Ui.Columns(Ui.Field("Day", day), Ui.Field("Time", time1)), interval = Ui.Columns(Ui.Field("Rhythm", every), Ui.Field("Time", time2));
            StackPanel details = Ui.Stack(12, mode, week, interval);
            Action show = delegate
            {
                details.Visibility = on.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                week.Visibility = mode.Value == "1" ? Visibility.Visible : Visibility.Collapsed;
                interval.Visibility = mode.Value == "2" ? Visibility.Visible : Visibility.Collapsed;
            };
            on.Click += delegate { show(); };
            mode.Picked = delegate { show(); };
            show();
            return Ui.Card(Heading("Scheduled restart"), Ui.Item("Restart regularly", "Keeps the router running smoothly.", on), details,
                Ui.Button("Save", "Filled", delegate
                {
                    if (!synced && on.IsChecked == true) { Snack("The router does not know the time yet. Try again when it is online."); return; }
                    string[] p = { "reboot_schedule_enable", on.IsChecked == true ? "1" : "0", "reboot_schedule_mode", mode.Value, "reboot_hour1", time1.Value, "reboot_min1", number(V(d, "reboot_min1")),
                        "reboot_hour2", time2.Value, "reboot_min2", number(V(d, "reboot_min2")), "reboot_timeframe_hours1", Or(V(d, "reboot_timeframe_hours1"), "2"), "reboot_timeframe_hours2", Or(V(d, "reboot_timeframe_hours2"), "2"),
                        "reboot_dow", day.Value, "reboot_dod", every.Value };
                    Do("Restart schedule saved", delegate { api.Set("FIX_TIME_REBOOT_SCHEDULE", p); });
                }));
        }

        UIElement PasswordCard()
        {
            return Ui.Card(Ui.Item("Admin password", "The password for this app and the router's web page.", Ui.Button("Change", "Tonal", async delegate
            {
                PasswordBox old = new PasswordBox { MaxLength = 32 }, fresh = new PasswordBox { MaxLength = 32 }, repeat = new PasswordBox { MaxLength = 32 };
                string oldPassword = null, newPassword = null;
                if (!await Dialog("Change admin password", Ui.Stack(14, Ui.Field("Current password", old), Ui.Field("New password", fresh), Ui.Field("Repeat new password", repeat)), "Change", Check(delegate
                {
                    oldPassword = old.Password;
                    newPassword = fresh.Password;
                    if (oldPassword == "") return "Enter the current password.";
                    if (!Regex.IsMatch(newPassword, "^[\\x21-\\x7E]{8,32}$")) return "The new password must be 8 to 32 letters, numbers or symbols without spaces.";
                    return newPassword != repeat.Password ? "The new passwords are different." : null;
                }))) return;
                Do("Admin password changed", delegate { api.ChangePassword(oldPassword, newPassword); }, delegate
                {
                    if (settings.Password == null) return;
                    settings.Password = newPassword;
                    Snack(settings.Save());
                });
            })));
        }

        UIElement RestartCard()
        {
            return Ui.Card(Heading("Restart and reset"), Ui.Buttons(
                Ui.Button("Restart", "Tonal", delegate { Confirm("Restart the router?", "The internet is off for a minute or two.", "Restart", false, delegate { Do("Router is restarting", delegate { api.Restart(); }); }); }),
                Ui.Button("Turn off", "Tonal", delegate { Confirm("Turn the router off?", "You can only turn it on again with its own button.", "Turn off", true, delegate { Do("Router is turning off", delegate { api.Shutdown(); }); }); }),
                Ui.Button("Factory reset", "Danger", async delegate
                {
                    if (Format.Number(V(last, "battery_vol_percent")) < 10) { Snack("Charge the router above 10% first."); return; }
                    TextBox word = new TextBox();
                    CheckBox erase = Ui.Switch(false);
                    if (!await Dialog("Reset everything?", Ui.Stack(14, Ui.Text("All settings return to how they were when the router was new, including the Wi-Fi name and passwords. This cannot be undone.", "Body"),
                        Ui.Item("Also erase personal data", "Such as messages stored on the router.", erase), Ui.Field("Type RESET to continue", word)), "Reset", Check(delegate { return word.Text.Trim() == "RESET" ? null : "Type RESET in capital letters."; }), true)) return;
                    bool all = erase.IsChecked == true;
                    Do("Router is resetting", delegate { api.FactoryReset(all); });
                })));
        }

        // ---------------------------------------------------------------- Radio

        class RadioData
        {
            public Dictionary<string, string> Info;
            public List<string> Bands4, Bands5;
            public List<Dictionary<string, string>> Locked;
        }

        FrameworkElement RadioPage()
        {
            ContentControl live = new ContentControl { Focusable = false };
            Action read = null;
            int visit = visits;
            bool reading = false;
            read = async delegate
            {
                if (reading) return;
                reading = true;
                RouterApi a = api;
                Dictionary<string, string> info = null;
                List<Dictionary<string, string>> near = null;
                // Live values refresh quietly; a login is asked for by the section below.
                try { await Task.Run(delegate { info = a.GetObject("network_information"); near = a.GetList("neighbor_cell_info", "neighbor_cell_info"); }); }
                catch (RouterException) { }
                reading = false;
                if (visit == visits && near != null) live.Content = SignalCards(info, near);
            };
            onStatus.Add(delegate { read(); });
            return Ui.Stack(0, live, Section(delegate
            {
                RadioData r = new RadioData { Info = Read("lte_band_lock", "nr_band_lock") };
                r.Bands4 = api.GetArray("frequency_support_4g");
                r.Bands5 = api.GetArray("frequency_support_5g");
                r.Locked = api.GetList("locked_cell_info", "locked_cell_info");
                return r;
            }, LockCards));
        }

        static string Unit(string v, string unit) { return v == "" ? "" : v + " " + unit; }

        UIElement SignalCards(Dictionary<string, string> d, List<Dictionary<string, string>> near)
        {
            StackPanel p = new StackPanel();
            if (V(d, "Nr_bands") != "")
                p.Children.Add(Ui.Card(Heading("5G signal"), Fact("Band", "n" + V(d, "Nr_bands").TrimStart('n', 'N')), Fact("Strength (RSRP)", Unit(V(d, "Nr_signal_strength"), "dBm")), Fact("Clarity (SINR)", Unit(V(d, "Nr_snr"), "dB")),
                    Fact("Cell (PCI)", V(d, "Nr_pci")), Fact("Channel (ARFCN)", V(d, "Nr_fcn")), Fact("Cell ID", V(d, "Nr_cell_id"))));
            if (V(d, "Lte_bands") != "")
                p.Children.Add(Ui.Card(Heading("4G signal"), Fact("Band", "B" + V(d, "Lte_bands").TrimStart('b', 'B')), Fact("Strength (RSRP)", Unit(V(d, "lte_rsrp"), "dBm")), Fact("Quality (RSRQ)", Unit(V(d, "lte_rsrq"), "dB")),
                    Fact("Total power (RSSI)", Unit(V(d, "lte_rssi"), "dBm")), Fact("Clarity (SINR)", Unit(V(d, "Lte_snr"), "dB")), Fact("Cell (PCI)", V(d, "Lte_pci")), Fact("Channel (EARFCN)", V(d, "Lte_fcn")), Fact("Cell ID", V(d, "Lte_cell_id")), Fact("Area (TAC)", V(d, "lte_tac"))));
            if (p.Children.Count == 0) p.Children.Add(Ui.Card(Heading("Signal"), Ui.Text("No signal details right now.", "Hint")));
            if (near.Count > 0)
            {
                Border card = Ui.Card(Heading("Cells nearby"));
                foreach (Dictionary<string, string> c in near)
                {
                    string pci = V(c, "pci"), channel = V(c, "earfcn"), rat = V(c, "type").Contains("5") || V(c, "type").ToUpperInvariant().Contains("NR") ? "5G" : "4G";
                    ((StackPanel)card.Child).Children.Add(Ui.Item(rat + " band " + V(c, "band") + ", cell " + pci, Unit(V(c, "rsrp"), "dBm") + ", channel " + channel, Ui.Button("Lock...", "TextButton", delegate { LockCell(rat == "4G" ? "12" : "", pci, channel); })));
                }
                p.Children.Add(card);
            }
            return p;
        }

        UIElement LockCards(RadioData r, Action reload)
        {
            Border cells = Ui.Card(Heading("Cell lock"), Ui.Text("Keeps the router on certain cells. If they are out of reach, there is no connection.", "Hint"));
            StackPanel list = (StackPanel)cells.Child;
            foreach (Dictionary<string, string> c in r.Locked) list.Children.Add(Ui.Item((V(c, "rat") == "12" ? "4G" : "5G") + " cell " + V(c, "pci"), "Channel " + V(c, "earfcn"), null));
            WrapPanel actions = Ui.Buttons(Ui.Button("Lock a cell", "Tonal", delegate
            {
                if (r.Locked.Count >= 15) { Snack("15 cells can be locked at most."); return; }
                LockCell("12", "", "");
            }));
            if (r.Locked.Count > 0) Ui.Add(actions, Ui.Button("Unlock all", "TextButton", delegate { RestartFor("Unlock all cells?", delegate { api.SetAndRestart("UNLOCK_ALL_CELL"); }); }));
            actions.Margin = new Thickness(0, 12, 0, 0);
            list.Children.Add(actions);
            return Ui.Stack(0, BandCard("4G bands", "B", r.Bands4, V(r.Info, "lte_band_lock"), "LTE_BAND_LOCK", "lte_band_lock"), BandCard("5G bands", "n", r.Bands5, V(r.Info, "nr_band_lock"), "NR_BAND_LOCK", "nr_band_lock"), cells);
        }

        UIElement BandCard(string title, string prefix, List<string> bands, string locked, string goformId, string key)
        {
            if (bands.Count == 0) return null;
            HashSet<string> on = new HashSet<string>(locked.Split(',').Select(b => b.Trim()));
            WrapPanel chips = new WrapPanel();
            foreach (string b in bands) chips.Children.Add(Chip(prefix + b, b, on.Contains(b)));
            Action<string> apply = v => RestartFor(v == "" ? "Use all " + title + "?" : "Use only these " + title + "?", delegate { api.SetAndRestart(goformId, key, v); });
            return Ui.Card(Heading(title), Ui.Text("Choose bands to stay on. With none chosen the router picks freely.", "Hint"), chips,
                Ui.Buttons(Ui.Button("Apply", "Tonal", delegate { apply(string.Join(",", Chosen(chips))); }), Ui.Button("Use all bands", "TextButton", delegate { apply(""); })));
        }

        void RestartFor(string question, Action work)
        {
            Confirm(question, "The router restarts to apply this. The internet is off for a minute or two.", "Apply and restart", false, delegate { Do("Router is restarting", work); });
        }

        async void LockCell(string rat, string pci, string channel)
        {
            Segments kind = new Segments("Network", new Choice("4G", "12"), new Choice("5G", "16")) { Value = rat == "" ? "16" : rat };
            TextBox cell = new TextBox { Text = pci, MaxLength = 4 }, number = new TextBox { Text = channel, MaxLength = 7 };
            if (!await Dialog("Lock to a cell", Ui.Stack(14, kind, Ui.Field("Cell (PCI)", cell), Ui.Field("Channel (EARFCN)", number), Ui.Text("The router restarts to apply this.", "Hint")), "Lock and restart", Check(delegate
            {
                int a, b;
                if (!int.TryParse(cell.Text, out a) || a < 0 || a > 1007) return "The cell must be a number from 0 to 1007.";
                return !int.TryParse(number.Text, out b) || b < 0 || b > 1000000 ? "The channel must be a number from 0 to 1000000." : null;
            }))) return;
            string p = cell.Text, n = number.Text, k = kind.Value;
            Do("Router is restarting", delegate { api.SetAndRestart("CELL_LOCK", "pci", p, "earfcn", n, "rat", k); });
        }

        // ---------------------------------------------------------------- App settings

        FrameworkElement AppPage()
        {
            Segments theme = new Segments("Colours", new Choice("Same as Windows", "system"), new Choice("Light", "light"), new Choice("Dark", "dark")) { Value = settings.Theme };
            theme.Picked = v => { settings.Theme = v; Snack(settings.Save()); ApplyTheme(); };
            // The preview shows the current signal at twice the usual size.
            System.Windows.Controls.Image preview = new System.Windows.Controls.Image { Width = 40, Height = 40, SnapsToDevicePixels = true };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(preview, System.Windows.Media.BitmapScalingMode.HighQuality);
            Action showPreview = delegate
            {
                using (System.Drawing.Bitmap b = Tray.Draw(80, Format.Generation(V(last, "network_type")), (int)Format.Number(V(last, "signalbar")), connected, !Palette.IsDark, settings.IconStyle))
                using (System.IO.MemoryStream m = new System.IO.MemoryStream())
                {
                    b.Save(m, System.Drawing.Imaging.ImageFormat.Png);
                    m.Position = 0;
                    preview.Source = System.Windows.Media.Imaging.BitmapFrame.Create(m, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                }
            };
            showPreview();
            onStatus.Add(s => showPreview());
            System.Windows.Automation.AutomationProperties.SetName(preview, "Preview of the icon");
            Segments style = new Segments("Icon style", new Choice("Letters", "letters"), new Choice("Pill", "pill"), new Choice("Pixel", "pixel")) { Value = settings.IconStyle };
            style.Picked = v => { settings.IconStyle = v; tray.Style = v; showPreview(); Snack(settings.Save()); };
            CheckBox start = Ui.Switch(AppSettings.StartsWithWindows);
            start.Click += delegate { AppSettings.StartsWithWindows = start.IsChecked == true; };
            CheckBox follow = Ui.Switch(settings.FollowHotspot);
            follow.Click += delegate
            {
                settings.FollowHotspot = follow.IsChecked == true;
                if (settings.FollowHotspot) AppSettings.StartsWithWindows = true;
                start.IsChecked = AppSettings.StartsWithWindows;
                Snack(settings.Save());
                ShowIcon();
                Poll();
            };
            start.Click += delegate
            {
                // Following the hotspot only works while the app waits in the background.
                if (start.IsChecked == true || !settings.FollowHotspot) return;
                settings.FollowHotspot = false;
                follow.IsChecked = false;
                Snack(settings.Save());
                ShowIcon();
            };
            return Ui.Stack(0, Ui.Card(Heading("Colours"), theme),
                Ui.Card(Heading("Icon style"), Ui.Row(24, style, preview), Ui.Text("All show the network and change colour with the signal: green is good, amber weak and red poor. Pixel has large bars like a Pixel phone.", "Hint")),
                Ui.Card(Heading("Notification area"), Ui.Item("Start and stop with the hotspot", "The icon appears when this PC connects to the router and disappears when it leaves.", follow),
                    Ui.Item("Start with Windows", "Only the signal icon shows until you click it.", start),
                    Ui.Text("Click the icon for a small panel, or double-click it for this window. Closing the window keeps the icon running. To quit, right-click the icon and choose Exit.", "Hint")),
                WarningsCard(),
                Ui.Card(Heading("Login"), Fact("Router address", settings.Address), Fact("Password", settings.Password == null ? "Not saved" : "Saved, encrypted for your Windows account"),
                    Ui.Buttons(Ui.Button("Log in again", "Tonal", async delegate { if (await AskLogin(null)) GoTo("app"); }), Ui.Button("Forget password", "TextButton", delegate
                    {
                        settings.Password = null;
                        string error = settings.Save();
                        RouterApi old = api;
                        api = new RouterApi(settings.Address);
                        Task.Run(delegate { old.Logout(); });
                        Snack(error ?? "Password forgotten");
                        GoTo("app");
                    }))), AboutCard());
        }
    }
}
