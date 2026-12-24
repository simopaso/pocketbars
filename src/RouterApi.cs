// Client for the ZTE U30 Pro (MU5358) "goform" web API.
// Written for the C# 5 compiler that ships with Windows, so no newer syntax here.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ZteClient
{
    public class RouterException : Exception
    {
        public RouterException(string message) : base(message) { }
    }

    /// <summary>The router needs a (different) admin password from the user.</summary>
    public class LoginException : RouterException
    {
        public LoginException(string message) : base(message) { }
    }

    public class Sms
    {
        public string Id { get; set; }
        public string Number { get; set; }
        public string Content { get; set; }
        public string Time { get; set; }
        public string Tag { get; set; }
        public bool IsUnread { get { return Tag == "1"; } }
        public string Kind
        {
            get
            {
                switch (Tag)
                {
                    case "1": return "New";
                    case "2": return "Sent";
                    case "3": return "Not sent";
                    case "4": return "Draft";
                    default: return "Received";
                }
            }
        }
    }

    public class Station
    {
        public string Name { get; set; }
        public string Ip { get; set; }
        public string Mac { get; set; }
        public bool Cable;
        public bool FixedIp;
    }

    public class Apn
    {
        public int Index;
        public string Name = "", Address = "", Auth = "none", User = "", Password = "", PdpType = "IPv4v6";
    }

    public class ApnState
    {
        public bool Auto;
        public string CurrentName, CurrentApn;
        public readonly List<Apn> Profiles = new List<Apn>();
    }

    public class Operator
    {
        public string Name, Code, Rat, State;
        public string Generation { get { return Rat == "12" ? "5G" : Rat == "7" ? "4G" : Rat == "2" ? "3G" : Rat == "0" ? "2G" : ""; } }
        public string StateText { get { return State == "2" ? "Current" : State == "1" ? "Available" : State == "3" ? "Not allowed" : "Unknown"; } }
    }

    public class UssdReply
    {
        public string Text;
        public bool WantsAnswer;
    }

    /// <summary>Which devices may join. Mode "2" blocks the listed ones, "1" allows only the listed ones, "0" is off.</summary>
    public class Acl
    {
        public string Mode;
        public List<KeyValuePair<string, string>> Allowed, Blocked; // MAC -> name

        public static List<KeyValuePair<string, string>> Parse(string macs, string names)
        {
            string[] m = macs.Split(';'), n = names.Split(';');
            return m.Select((mac, i) => new KeyValuePair<string, string>(mac, i < n.Length ? n[i] : "")).Where(x => x.Key != "").ToList();
        }

        public static string Join(List<KeyValuePair<string, string>> list, bool macs)
        {
            return string.Concat(list.Select(x => (macs ? x.Key : x.Value.Replace(";", " ")) + ";"));
        }
    }

    public class WifiInfo
    {
        public string Band;          // "chip1" = 2.4 GHz, "chip2" = 5 GHz, "0" = off
        public string Ssid;
        public string Password;
        public string AuthMode;
        public string MaxStations;
        public string Isolate;
        public bool Hidden;
        public string QrPath;
    }

    public class RouterApi
    {
        readonly string baseUrl;
        readonly object gate = new object();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        CookieContainer cookies = new CookieContainer();
        byte[] sessionKey;

        /// <summary>Admin password; null when the user has to be asked for it.</summary>
        public string Password { get; set; }

        public RouterApi(string address)
        {
            address = address.Trim().TrimEnd('/');
            if (!address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                address = "http://" + address;
            Uri u = new Uri(address);
            baseUrl = u.GetLeftPart(UriPartial.Authority);
        }

        // ---------------------------------------------------------------- reading

        /// <summary>Reads several values at once. Status fields do not need a login.</summary>
        public Dictionary<string, string> Get(params string[] names)
        {
            return Flatten(Query("multi_data=1&cmd=" + Uri.EscapeDataString(string.Join(",", names))));
        }

        /// <summary>Reads one command that answers with a single object.</summary>
        public Dictionary<string, string> GetObject(string cmd) { return Flatten(Query("cmd=" + cmd)); }

        /// <summary>Reads one command that answers with a list of objects.</summary>
        public List<Dictionary<string, string>> GetList(string cmd, string key)
        {
            return Items(Query("cmd=" + cmd), key).Select(x => Flatten(x)).ToList();
        }

        /// <summary>The bands this router supports, e.g. "frequency_support_4g".</summary>
        public List<string> GetArray(string cmd)
        {
            Dictionary<string, object> d = Query("multi_data=1&cmd=" + cmd) as Dictionary<string, object>;
            object v;
            if (d == null || !d.TryGetValue(cmd, out v) || v is string || !(v is IEnumerable)) return new List<string>();
            return ((IEnumerable)v).Cast<object>().Select(x => Convert.ToString(x)).ToList();
        }

        public List<Station> GetStations()
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Dictionary<string, string> d in GetList("hostNameList", "devices")) names[Val(d, "mac")] = Val(d, "hostname");
            HashSet<string> cable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, string>> all = GetList("station_list", "station_list");
            foreach (Dictionary<string, string> d in GetList("lan_station_list", "lan_station_list"))
            {
                if (all.Any(x => string.Equals(Val(x, "mac_addr"), Val(d, "mac_addr"), StringComparison.OrdinalIgnoreCase))) continue;
                cable.Add(Val(d, "mac_addr"));
                all.Add(d);
            }
            return all.Select(d =>
            {
                string mac = Val(d, "mac_addr"), name;
                if (!names.TryGetValue(mac, out name) || name == "") name = Val(d, "hostname");
                return new Station { Name = name == "" ? "Unknown device" : name, Ip = Val(d, "ip_addr"), Mac = mac, Cable = cable.Contains(mac), FixedIp = Val(d, "mac_bind_flag") == "1" };
            }).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Bytes per second down and up for each device, by MAC address.</summary>
        public Dictionary<string, double[]> GetSpeeds()
        {
            EnsureLogin();
            Dictionary<string, double[]> result = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string list in new[] { "station_list", "lan_station_list" })
                foreach (Dictionary<string, string> d in GetList(list, list))
                    if (Val(d, "DLSpeed") != "" && Val(d, "mac_addr") != "") result[Val(d, "mac_addr")] = new[] { Format.Number(Val(d, "DLSpeed")), Format.Number(Val(d, "ULSpeed")) };
            return result;
        }

        public WifiInfo GetWifi()
        {
            EnsureLogin();
            string module = Str(Query("cmd=queryWiFiModuleSwitch"), "WiFiModuleSwitch");
            WifiInfo info = null;
            string on24 = "", on5 = "";
            foreach (Dictionary<string, object> ap in Items(Query("cmd=queryAccessPointInfo"), "ResponseList"))
            {
                if (Str(ap, "AccessPointIndex") != "0") continue;
                if (Str(ap, "ChipIndex") == "1") { on5 = Str(ap, "AccessPointSwitchStatus"); continue; }
                on24 = Str(ap, "AccessPointSwitchStatus");
                info = new WifiInfo
                {
                    Ssid = Str(ap, "SSID"),
                    Password = FromBase64(Decrypt(Str(ap, "Password"))),
                    AuthMode = Str(ap, "AuthMode"),
                    MaxStations = Str(ap, "ApMaxStationNumber"),
                    Isolate = Str(ap, "ApIsolate") == "1" ? "1" : "0",
                    Hidden = Str(ap, "ApBroadcastDisabled") == "1",
                    QrPath = Str(ap, "QrImageUrl")
                };
            }
            if (info == null) throw new RouterException("The router did not return its Wi-Fi settings.");
            info.Band = module == "0" ? "0" : on5 == "1" && on24 != "1" ? "chip2" : "chip1";
            return info;
        }

        public List<Sms> GetMessages()
        {
            EnsureLogin();
            object data = Query("cmd=sms_data_total&page=0&data_per_page=500&mem_store=1&tags=10&order_by="
                + Uri.EscapeDataString("order by id desc"));
            List<Sms> result = new List<Sms>();
            foreach (Dictionary<string, object> m in Items(data, "messages"))
            {
                // Parts of a long message that has not fully arrived yet
                if (Str(m, "received_all_concat_sms") == "0") continue;
                result.Add(new Sms
                {
                    Id = Str(m, "id"),
                    Number = FromBase64(Decrypt(Str(m, "number"))),
                    Content = FromBase64(Decrypt(Str(m, "content"))),
                    Time = FormatSmsTime(Str(m, "date")),
                    Tag = Str(m, "tag")
                });
            }
            return result;
        }

        // ---------------------------------------------------------------- writing

        /// <summary>Runs a settings command and throws unless the router confirms it.</summary>
        public void Set(string goformId, params string[] keyValues)
        {
            EnsureLogin();
            RequireSuccess(PostSigned(goformId, keyValues));
        }

        /// <summary>For settings the router only applies after a restart.</summary>
        public void SetAndRestart(string goformId, params string[] keyValues)
        {
            Set(goformId, keyValues);
            Restart();
        }

        public void Restart() { EnsureLogin(); PostMayDrop("REBOOT_DEVICE"); }
        public void Shutdown() { EnsureLogin(); PostMayDrop("SHUTDOWN_DEVICE"); }
        public void FactoryReset(bool eraseUserData)
        {
            EnsureLogin();
            PostMayDrop("RESTORE_FACTORY_SETTINGS_EXTEND", "delete_user_data", eraseUserData ? "1" : "0");
        }

        public void SetWifi(WifiInfo w)
        {
            EnsureLogin();
            List<string> p = new List<string> {
                "ChipIndex", "0", "AccessPointIndex", "0", "QrImageShow", "",
                "lan_sec_ssid_control", "", "wifi_syncparas_flag", "",
                "SSID", w.Ssid, "ApIsolate", w.Isolate, "AuthMode", w.AuthMode,
                "ApBroadcastDisabled", w.Hidden ? "1" : "0", "ApMaxStationNumber", w.MaxStations };
            if (w.AuthMode == "OPEN")
                p.AddRange(new[] { "EncrypType", "NONE" });
            else
                p.AddRange(new[] {
                    "EncrypType", w.AuthMode == "WPAPSKWPA2PSK" ? "TKIPCCMP" : "CCMP",
                    "Password", Encrypt(Convert.ToBase64String(Encoding.UTF8.GetBytes(w.Password))) });
            PostMayDrop("setAccessPointInfo", p.ToArray());
        }

        /// <summary>band: "chip1" (2.4 GHz), "chip2" (5 GHz) or "0" (off).</summary>
        public void SetWifiBand(string band)
        {
            EnsureLogin();
            if (band == "0") PostMayDrop("switchWiFiModule", "SwitchOption", "0");
            else PostMayDrop("switchWiFiChip", "ChipEnum", band, "GuestEnable", "0");
        }

        /// <summary>The router restarts its network after this, so the answer may never arrive.</summary>
        public void SetLan(string ip, string mask, bool dhcp, string start, string end, string leaseHours, bool subnetChanged)
        {
            EnsureLogin();
            List<string> p = new List<string> { "lanIp", ip, "lanNetmask", mask, "lanDhcpType", dhcp ? "SERVER" : "DISABLE" };
            if (dhcp) p.AddRange(new[] { "dhcpStart", start, "dhcpEnd", end, "dhcpLease", leaseHours });
            p.AddRange(new[] { "dhcp_reboot_flag", "1", "mac_ip_reset", subnetChanged ? "1" : "0" });
            PostMayDrop("DHCP_SETTING", p.ToArray());
        }

        public void ChangePassword(string oldPassword, string newPassword)
        {
            EnsureLogin();
            if (Str(PostSigned("CHANGE_PASSWORD", "newPassword", Encrypt(newPassword), "oldPassword", Sha256(oldPassword)), "result") != "success")
                throw new RouterException("The router did not accept the current password.");
            Password = newPassword;
            sessionKey = null;
        }

        /// <summary>action: "enable", "disable" or "change" (also used to save the PIN).</summary>
        public void SetPin(string action, string pin, string newPin, bool savePin)
        {
            EnsureLogin();
            List<string> p = new List<string> { "OldPinNumber", Encrypt(pin) };
            if (action == "change") p.AddRange(new[] { "NewPinNumber", Encrypt(newPin) });
            p.AddRange(new[] { "sim_pin_save_flag", action != "disable" && savePin ? "1" : "0" });
            if (Str(PostSigned(action == "disable" ? "DISABLE_PIN" : "ENABLE_PIN", p.ToArray()), "result") != "success")
                throw new RouterException("The SIM did not accept that PIN.");
        }

        /// <summary>The SIM's state and its numbers, which the router sends encrypted.</summary>
        public Dictionary<string, string> GetSim()
        {
            EnsureLogin();
            Dictionary<string, string> d = Get("modem_main_state", "sim_pinnumber", "puknumber", "sim_pin_save_flag", "pin_status", "sim_pin_status", "sim_msisdn", "sim_iccid", "sim_imsi");
            foreach (string name in new[] { "sim_msisdn", "sim_iccid", "sim_imsi" }) d[name] = Decrypt(Val(d, name));
            return d;
        }

        /// <summary>Unlocks a SIM that is waiting for its PIN, or for its PUK plus a new PIN.</summary>
        public void UnlockSim(string pin, string puk, bool savePin)
        {
            EnsureLogin();
            List<string> p = new List<string>();
            if (puk != null) p.AddRange(new[] { "PUKNumber", Encrypt(puk) });
            p.AddRange(new[] { "PinNumber", Encrypt(pin), "sim_pin_save_flag", savePin ? "1" : "0" });
            if (Str(PostSigned(puk != null ? "ENTER_PUK" : "ENTER_PIN", p.ToArray()), "result") != "success")
                throw new RouterException("The SIM did not accept that code.");
        }

        // ---------------------------------------------------------------- APN

        static readonly string[] ApnFields = new[] { "apn_mode", "apn_interface_version", "profile_name_ui", "apn_m_profile_name", "profile_name", "wan_apn_ui", "apn_wan_apn", "apn_auto_config" }
            .Concat(Enumerable.Range(0, 20).Select(i => "APN_config" + i)).Concat(Enumerable.Range(0, 20).Select(i => "ipv6_APN_config" + i)).ToArray();

        public ApnState GetApns()
        {
            EnsureLogin();
            Dictionary<string, string> d = Get(ApnFields);
            ApnState s = new ApnState { Auto = Val(d, "apn_mode") != "manual" };
            double version;
            bool v2 = double.TryParse(Val(d, "apn_interface_version"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out version) && version >= 2;
            string manual = Val(d, "apn_m_profile_name");
            s.CurrentName = v2 ? Val(d, "profile_name_ui") : manual != "" ? manual : Val(d, "profile_name");
            s.CurrentApn = v2 ? Val(d, "wan_apn_ui") : Val(d, "apn_wan_apn");
            for (int i = 0; i < 20; i++)
            {
                string v4 = Decrypt(Val(d, "APN_config" + i)), v6 = Decrypt(Val(d, "ipv6_APN_config" + i));
                if (v4 == "" && v6 == "") continue;
                string[] p4 = v4.Split(new[] { "($)" }, StringSplitOptions.None), p6 = v6.Split(new[] { "($)" }, StringSplitOptions.None);
                Func<string[], int, string> at = (a, n) => n < a.Length ? a[n] : "";
                string type = at(p4, 7) != "" ? at(p4, 7) : at(p6, 7);
                string[] src = type == "IPv6" ? p6 : p4;
                // The router numbers profiles by their position in the list.
                s.Profiles.Add(new Apn { Index = s.Profiles.Count, Name = at(p4, 0) != "" ? at(p4, 0) : at(p6, 0), Address = at(src, 1),
                    Auth = at(src, 4) == "" ? "none" : at(src, 4).ToLowerInvariant(), User = at(src, 5), Password = at(src, 6), PdpType = type == "" ? "IPv4v6" : type });
            }
            return s;
        }

        public void SaveApn(Apn a)
        {
            EnsureLogin();
            List<string> p = new List<string> { "apn_action", "save", "apn_mode", "manual", "profile_name", a.Name, "apn_wan_dial", "*99#",
                "apn_select", "manual", "apn_pdp_type", a.PdpType, "apn_pdp_select", "auto", "apn_pdp_addr", "", "index", a.Index.ToString() };
            if (a.PdpType != "IPv6")
                p.AddRange(new[] { "apn_wan_apn", a.Address, "apn_ppp_auth_mode", a.Auth, "apn_ppp_username", a.User, "apn_ppp_passwd", Encrypt(a.Password),
                    "dns_mode", "auto", "prefer_dns_manual", "", "standby_dns_manual", "" });
            if (a.PdpType != "IP")
                p.AddRange(new[] { "apn_ipv6_wan_apn", a.Address, "apn_ipv6_ppp_auth_mode", a.Auth, "apn_ipv6_ppp_username", a.User, "apn_ipv6_ppp_passwd", Encrypt(a.Password),
                    "ipv6_dns_mode", "auto", "ipv6_prefer_dns_manual", "", "ipv6_standby_dns_manual", "" });
            RequireSuccess(PostSigned("APN_PROC_EX", p.ToArray()));
        }

        public void DeleteApn(int index) { Set("APN_PROC_EX", "apn_action", "delete", "apn_mode", "manual", "index", index.ToString()); }
        public void UseAutomaticApn() { Set("APN_PROC_EX", "apn_mode", "auto"); }
        public void UseApn(Apn a)
        {
            Set("APN_PROC_EX", "apn_mode", "manual", "apn_action", "set_default", "set_default_flag", "1", "apn_pdp_type", a.PdpType, "index", a.Index.ToString());
        }

        // ---------------------------------------------------------------- operators

        /// <summary>Takes up to a few minutes. Mobile data must be disconnected first.</summary>
        public List<Operator> ScanOperators()
        {
            Set("SCAN_NETWORK");
            DateTime limit = DateTime.UtcNow.AddMinutes(5);
            while (Str(Query("cmd=m_netselect_status"), "m_netselect_status") == "manual_selecting")
            {
                if (DateTime.UtcNow > limit) throw new RouterException("The network search did not finish in time.");
                Thread.Sleep(PollDelay);
            }
            List<Operator> found = new List<Operator>();
            string raw = Str(Query("cmd=network_m_netselect_contents"), "network_m_netselect_contents");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(raw, "([^,;]*),([^,]*),([^,]*),([^,;]*)"))
                found.Add(new Operator { State = m.Groups[1].Value.Trim(), Name = m.Groups[2].Value.Replace("\"", ""),
                    Code = new string(m.Groups[3].Value.Where(char.IsDigit).ToArray()), Rat = m.Groups[4].Value.Trim() });
            if (found.Count == 0) throw new RouterException("The router found no networks.");
            return found;
        }

        public void RegisterOperator(Operator o)
        {
            Set("SET_NETWORK", "NetworkNumber", o.Code, "Rat", o.Rat);
            for (int i = 0; i < 120; i++)
            {
                string r = Str(Query("cmd=m_netselect_result"), "m_netselect_result");
                if (r == "manual_success") return;
                if (r == "manual_fail") throw new RouterException("That network refused the connection.");
                Thread.Sleep(PollDelay);
            }
            throw new RouterException("The network did not answer in time.");
        }

        // ---------------------------------------------------------------- messages and codes

        public void SendSms(string number, string text)
        {
            EnsureLogin();
            RequireSuccess(PostSigned("SEND_SMS",
                "notCallback", "true",
                "Number", Encrypt(number),
                "sms_time", SmsTimestamp(DateTimeOffset.Now),
                "MessageBody", Encrypt(EncodeSms(text)),
                "ID", "-1",
                "encode_type", IsGsm7(text) ? "GSM7_default" : "UNICODE"));
            WaitSmsCommand("4", "The network did not accept the message.");
        }

        public void DeleteSms(IEnumerable<string> ids)
        {
            Set("DELETE_SMS", "msg_id", string.Join(";", ids) + ";", "notCallback", "true");
            WaitSmsCommand("6", "The router could not delete the message.");
        }

        public void MarkRead(IEnumerable<string> ids) { Set("SET_MSG_READ", "msg_id", string.Join(";", ids) + ";", "tag", "0"); }

        public void SetSmsCentre(string number)
        {
            string validity;
            switch (Str(Query("cmd=sms_parameter_info"), "sms_para_validity_period"))
            {
                case "167": validity = "one_day"; break;
                case "173": validity = "one_week"; break;
                case "244": case "255": validity = "largest"; break;
                default: validity = "twelve_hours"; break;
            }
            Set("SET_MESSAGE_CENTER", "save_time", validity, "MessageCenter", number, "status_save", "", "save_location", "native", "notCallback", "true");
            WaitSmsCommand("3", "The router could not save the number.");
        }

        void WaitSmsCommand(string command, string failure)
        {
            for (int i = 0; i < 30; i++)
            {
                Thread.Sleep(PollDelay);
                string r = Str(Query("cmd=sms_cmd_status_info&sms_cmd=" + command), "sms_cmd_status_result");
                if (r == "3") return;
                if (r == "2") throw new RouterException(failure);
            }
            throw new RouterException("The router did not confirm this in time. Refresh to see what happened.");
        }

        /// <summary>Sends a service code such as *100#, or an answer to the menu it opened.</summary>
        public UssdReply SendUssd(string code, bool isReply)
        {
            Set("USSD_PROCESS", "USSD_operator", isReply ? "ussd_reply" : "ussd_send", isReply ? "USSD_reply_number" : "USSD_send_number", code, "notCallback", "true");
            for (int i = 0; i < 60; i++)
            {
                switch (Str(Query("cmd=ussd_write_flag"), "ussd_write_flag"))
                {
                    case "15": break;
                    case "16":
                        Dictionary<string, string> d = GetObject("ussd_data_info");
                        return new UssdReply { Text = Val(d, "ussd_dcs") == "15" ? Val(d, "ussd_data") : DecodeSms(Val(d, "ussd_data")), WantsAnswer = Val(d, "ussd_action") == "1" };
                    case "1": throw new RouterException("There is no network service for codes right now.");
                    case "2": throw new RouterException("The network ended the session.");
                    case "3": case "4": case "unknown": throw new RouterException("The network did not answer the code.");
                    case "10": throw new RouterException("The network is busy. Try the code again.");
                    case "41": case "99": throw new RouterException("The network does not support this code.");
                    default: break;
                }
                Thread.Sleep(PollDelay);
            }
            throw new RouterException("The network did not answer the code in time.");
        }

        public void CancelUssd() { Set("USSD_PROCESS", "USSD_operator", "ussd_cancel"); }

        // ---------------------------------------------------------------- devices

        public Acl GetAcl()
        {
            Dictionary<string, string> d = GetObject("queryDeviceAccessControlList");
            return new Acl { Mode = Val(d, "AclMode"), Allowed = Acl.Parse(Val(d, "WhiteMacList"), Val(d, "WhiteNameList")), Blocked = Acl.Parse(Val(d, "BlackMacList"), Val(d, "BlackNameList")) };
        }

        public void SetAcl(Acl a)
        {
            EnsureLogin();
            PostMayDrop("setDeviceAccessControlList", "AclMode", a.Mode,
                "WhiteMacList", Acl.Join(a.Allowed, true), "BlackMacList", Acl.Join(a.Blocked, true),
                "WhiteNameList", Acl.Join(a.Allowed, false), "BlackNameList", Acl.Join(a.Blocked, false));
        }

        public string OwnIp() { return Val(Get("user_ip_addr"), "user_ip_addr"); }

        /// <summary>Times when a device is kept offline, as the router stores them: "days+HH:mm,HH:mm,enabled".</summary>
        public List<string> GetTimeRules(string mac)
        {
            string raw = Str(Query("cmd=child_mac_rule_info&mac_addr=" + Uri.EscapeDataString(mac)), "child_mac_rule_info");
            return raw.Split(';').Skip(1).Where(x => x != "").ToList();
        }

        public void SetTimeRules(string mac, List<string> rules, bool hadRules)
        {
            if (rules.Count == 0) { Set("CHILD_MAC_RULE_CLEAR", "mac_addr", mac); return; }
            string info = mac + ";" + string.Join(";", rules) + ";";
            if (hadRules) Set("CHILD_MAC_RULE_UPDATE", "mac_addr", mac, "child_mac_rule_info", info);
            else Set("CHILD_MAC_RULE_ADD", "child_mac_rule_info", info);
        }

        // ---------------------------------------------------------------- updates

        /// <summary>Returns the new version's name, or null when the router is up to date.</summary>
        public string CheckForUpdate()
        {
            Set("IF_UPGRADE", "select_op", "check", "ota_manual_check_roam_state", "1");
            for (int i = 0; i < 90; i++)
            {
                switch (Str(Query("cmd=new_version_state"), "new_version_state"))
                {
                    case "1":
                    case "version_has_new_critical_software":
                    case "version_has_new_optional_software":
                        string v = Val(Get("dm_new_version"), "dm_new_version");
                        return v == "" ? "New version" : v;
                    case "0":
                    case "version_no_new_software": return null;
                    case "version_checking_failed":
                    case "network_unavailable": throw new RouterException("The router could not reach the update server.");
                }
                Thread.Sleep(PollDelay);
            }
            throw new RouterException("The update server did not answer in time.");
        }

        /// <summary>Downloads a file the router serves, such as the Wi-Fi QR code.</summary>
        public byte[] Download(string path)
        {
            EnsureLogin();
            return SendRaw(path, null);
        }

        /// <summary>Milliseconds between checks on long-running router jobs.</summary>
        public int PollDelay = 1000;

        // ---------------------------------------------------------------- session

        public void Login()
        {
            lock (gate) { sessionKey = null; EnsureLogin(); }
        }

        public void Logout()
        {
            lock (gate)
            {
                if (sessionKey == null) return;
                try { PostSigned("LOGOUT"); } catch (RouterException) { }
                sessionKey = null;
            }
        }

        public void EnsureLogin() { lock (gate) EnsureLoginLocked(); }

        void EnsureLoginLocked()
        {
            if (sessionKey != null && Str(Query("multi_data=1&cmd=loginfo"), "loginfo") == "ok") return;
            sessionKey = null;
            if (string.IsNullOrEmpty(Password)) throw new LoginException("Enter the router's admin password.");

            Dictionary<string, string> state = Flatten(Query("multi_data=1&cmd=psw_fail_num_str,login_lock_time"));
            if (Val(state, "psw_fail_num_str") == "0")
                throw new LoginException("The router has locked logins after too many wrong passwords. Try again in "
                    + Val(state, "login_lock_time") + " seconds.");

            cookies = new CookieContainer();
            string ld = Str(Query("cmd=LD"), "LD");
            string result = Str(Post(new[] { "isTest", "false", "goformId", "LOGIN",
                "password", Sha256(Sha256(Password) + ld) }), "result");
            if (result != "0" && result != "4")
            {
                // Forget it at once: retrying a wrong password would lock the router.
                if (result == "2") throw new RouterException("Someone else is logged in to the router right now. Log out there and try again.");
                if (result == "5") throw new RouterException("The router is refusing web logins right now. Check its own screen.");
                Password = null;
                string left = Str(Query("multi_data=1&cmd=psw_fail_num_str,login_lock_time"), "psw_fail_num_str");
                throw new LoginException("Wrong password." + (left == "" ? "" : " Attempts left: " + left + "."));
            }

            // Agree on the AES key that protects passwords and messages.
            byte[] key = new byte[32];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(key);
            string pem = Str(Query("cmd=web_crt_get"), "result");
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.ImportParameters(ParsePublicKey(pem));
                string wrapped = Convert.ToBase64String(rsa.Encrypt(Encoding.ASCII.GetBytes(Hex(key).ToLowerInvariant()), false));
                RequireSuccess(PostSigned("web_http_enstr_set", "web_enstr", wrapped));
            }
            sessionKey = key;
        }

        // ---------------------------------------------------------------- transport

        object PostSigned(string goformId, params string[] keyValues)
        {
          lock (gate)
          {
            Dictionary<string, string> v = Flatten(Query("multi_data=1&cmd=Language,cr_version,wa_inner_version"));
            string rd = Str(Query("cmd=RD"), "RD");
            string ad = Sha256(Sha256(Val(v, "wa_inner_version") + Val(v, "cr_version")) + rd);
            List<string> p = new List<string> { "isTest", "false", "goformId", goformId };
            p.AddRange(keyValues);
            p.Add("AD");
            p.Add(ad);
            return Post(p.ToArray());
          }
        }

        // Wi-Fi changes can cut our own connection before the answer arrives.
        void PostMayDrop(string goformId, params string[] keyValues)
        {
            object r;
            try { r = PostSigned(goformId, keyValues); }
            catch (ConnectionLostException) { return; }
            RequireSuccess(r);
        }

        class ConnectionLostException : RouterException
        {
            public ConnectionLostException(string message) : base(message) { }
        }

        object Query(string query)
        {
            return Send("/goform/goform_get_cmd_process?isTest=false&" + query + "&_=" + DateTime.UtcNow.Ticks, null);
        }

        object Post(string[] keyValues)
        {
            StringBuilder body = new StringBuilder();
            for (int i = 0; i < keyValues.Length; i += 2)
                body.Append(i == 0 ? "" : "&").Append(Uri.EscapeDataString(keyValues[i])).Append('=')
                    .Append(Uri.EscapeDataString(keyValues[i + 1] ?? ""));
            return Send("/goform/goform_set_cmd_process", body.ToString());
        }

        object Send(string path, string body)
        {
            try { return json.DeserializeObject(Encoding.UTF8.GetString(SendRaw(path, body))); }
            catch (ArgumentException) { throw new RouterException("The router sent an answer this app does not understand."); }
            catch (InvalidOperationException) { throw new RouterException("The router sent an answer this app does not understand."); }
        }

        byte[] SendRaw(string path, string body)
        {
            lock (gate) return SendLocked(path, body);
        }

        byte[] SendLocked(string path, string body)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + path);
            req.Proxy = null;
            req.Timeout = req.ReadWriteTimeout = 10000;
            req.CookieContainer = cookies;
            req.Referer = baseUrl + "/index.html";
            req.AllowAutoRedirect = false;
            bool sent = false;
            try
            {
                if (body != null)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    req.Method = "POST";
                    req.ServicePoint.Expect100Continue = false;
                    req.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
                    using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                    sent = true;
                }
                using (WebResponse resp = req.GetResponse())
                using (MemoryStream copy = new MemoryStream())
                {
                    resp.GetResponseStream().CopyTo(copy);
                    return copy.ToArray();
                }
            }
            catch (WebException ex)
            {
                if (sent && ex.Response == null) throw new ConnectionLostException("Lost the connection to the router.");
                throw new RouterException("Cannot reach the router at " + baseUrl + ".");
            }
            catch (IOException) { throw new RouterException("Lost the connection to the router."); }
        }

        static void RequireSuccess(object response)
        {
            string r = Str(response, "result");
            if (r != "success" && r != "0") throw new RouterException("The router rejected the change" + (r == "" ? "." : " (" + r + ")."));
        }

        // ---------------------------------------------------------------- JSON helpers

        static string Str(object obj, string key)
        {
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null
                ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
        }

        static IEnumerable<Dictionary<string, object>> Items(object obj, string key)
        {
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            object v;
            if (d == null || !d.TryGetValue(key, out v) || !(v is IEnumerable) || v is string)
                return Enumerable.Empty<Dictionary<string, object>>();
            return ((IEnumerable)v).OfType<Dictionary<string, object>>();
        }

        static Dictionary<string, string> Flatten(object obj)
        {
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            return d == null ? new Dictionary<string, string>() : d.Keys.ToDictionary(k => k, k => Str(d, k));
        }

        public static string Val(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        // ---------------------------------------------------------------- SMS encoding

        const string Gsm7 = "\n\f\r !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_abcdefghijklmnopqrstuvwxyz{|}~"
            + "\u00A0\u00A1\u00A3\u00A4\u00A5\u00A7\u00BF\u00C4\u00C5\u00C6\u00C7\u00C9\u00D1\u00D6\u00D8\u00DC\u00DF\u00E0\u00E4\u00E5\u00E6\u00E8\u00E9\u00EC\u00F1\u00F2\u00F6\u00F8\u00F9\u00FC"
            + "\u0393\u0394\u0398\u039B\u039E\u03A0\u03A3\u03A6\u03A8\u03A9\u20AC";

        public static bool IsGsm7(string text) { return text.All(c => Gsm7.IndexOf(c) >= 0); }

        public static string EncodeSms(string text)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    sb.Append(char.ConvertToUtf32(text[i], text[++i]).ToString("X"));
                else
                    sb.Append(((int)text[i]).ToString("X4"));
            }
            return sb.ToString();
        }

        public static string DecodeSms(string hex)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i + 4 <= hex.Length; i += 4)
            {
                ushort c;
                if (!ushort.TryParse(hex.Substring(i, 4), System.Globalization.NumberStyles.HexNumber, null, out c)) return hex;
                if (c != 0) sb.Append((char)c);
            }
            return sb.ToString();
        }

        public static string SmsTimestamp(DateTimeOffset t)
        {
            string offset = t.Offset.TotalHours.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return t.ToString("yy;MM;dd;HH;mm;ss;", System.Globalization.CultureInfo.InvariantCulture)
                + (t.Offset > TimeSpan.Zero ? "+" : "") + offset;
        }

        static string FormatSmsTime(string raw)
        {
            string[] p = raw.Split(',');
            return p.Length < 5 ? raw : "20" + p[0] + "-" + p[1].PadLeft(2, '0') + "-" + p[2].PadLeft(2, '0')
                + " " + p[3].PadLeft(2, '0') + ":" + p[4].PadLeft(2, '0');
        }

        // ---------------------------------------------------------------- crypto

        static string Sha256(string s)
        {
            using (SHA256 h = SHA256.Create()) return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(s)));
        }

        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", ""); }

        static string FromBase64(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch (FormatException) { return s; }
        }

        // Wire format: base64(iv[12] + tag[16] + ciphertext)
        string Encrypt(string text)
        {
            byte[] iv = new byte[12], tag = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);
            byte[] cipher = AesGcm.Run(true, sessionKey, iv, tag, Encoding.UTF8.GetBytes(text));
            return Convert.ToBase64String(iv.Concat(tag).Concat(cipher).ToArray());
        }

        string Decrypt(string b64)
        {
            byte[] raw;
            try { raw = Convert.FromBase64String(b64); }
            catch (FormatException) { return ""; }
            if (raw.Length <= 28) return "";
            return Encoding.UTF8.GetString(AesGcm.Run(false, sessionKey,
                raw.Take(12).ToArray(), raw.Skip(12).Take(16).ToArray(), raw.Skip(28).ToArray()));
        }

        // Minimal DER walk: SubjectPublicKeyInfo -> BIT STRING -> modulus, exponent
        static RSAParameters ParsePublicKey(string pem)
        {
            try
            {
                string b64 = pem.Replace("-----BEGIN PUBLIC KEY-----", "").Replace("-----END PUBLIC KEY-----", "");
                byte[] der = Convert.FromBase64String(b64);
                int pos = 0;
                ReadHeader(der, ref pos, 0x30);
                int algorithm = ReadHeader(der, ref pos, 0x30);
                pos += algorithm;
                ReadHeader(der, ref pos, 0x03);
                pos++; // unused-bits byte
                ReadHeader(der, ref pos, 0x30);
                RSAParameters p = new RSAParameters();
                p.Modulus = ReadInteger(der, ref pos);
                p.Exponent = ReadInteger(der, ref pos);
                return p;
            }
            catch (Exception ex)
            {
                if (ex is FormatException || ex is IndexOutOfRangeException || ex is ArgumentException)
                    throw new RouterException("The router sent an unusable encryption key.");
                throw;
            }
        }

        static int ReadHeader(byte[] d, ref int pos, byte tag)
        {
            if (d[pos++] != tag) throw new FormatException();
            int len = d[pos++];
            if (len < 0x80) return len;
            int n = len & 0x7F;
            for (len = 0; n > 0; n--) len = (len << 8) | d[pos++];
            return len;
        }

        static byte[] ReadInteger(byte[] d, ref int pos)
        {
            int len = ReadHeader(d, ref pos, 0x02);
            byte[] v = new byte[len];
            Array.Copy(d, pos, v, 0, len);
            pos += len;
            return v[0] == 0 ? v.Skip(1).ToArray() : v;
        }
    }

    /// <summary>AES-256-GCM through Windows CNG; .NET Framework has no managed wrapper for it.</summary>
    static class AesGcm
    {
        [StructLayout(LayoutKind.Sequential)]
        struct AuthInfo
        {
            public int cbSize, dwInfoVersion;
            public IntPtr pbNonce; public int cbNonce;
            public IntPtr pbAuthData; public int cbAuthData;
            public IntPtr pbTag; public int cbTag;
            public IntPtr pbMacContext; public int cbMacContext;
            public int cbAAD; public long cbData; public int dwFlags;
        }

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr alg, string id, string impl, int flags);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        static extern int BCryptSetProperty(IntPtr obj, string prop, byte[] value, int size, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptGenerateSymmetricKey(IntPtr alg, out IntPtr key, IntPtr obj, int cbObj, byte[] secret, int cbSecret, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptEncrypt(IntPtr key, byte[] input, int cbInput, ref AuthInfo info, IntPtr iv, int cbIv, byte[] output, int cbOutput, out int result, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDecrypt(IntPtr key, byte[] input, int cbInput, ref AuthInfo info, IntPtr iv, int cbIv, byte[] output, int cbOutput, out int result, int flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDestroyKey(IntPtr key);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr alg, int flags);

        /// <summary>Encrypting fills <paramref name="tag"/>; decrypting verifies it.</summary>
        public static byte[] Run(bool encrypt, byte[] secret, byte[] iv, byte[] tag, byte[] input)
        {
            IntPtr alg = IntPtr.Zero, key = IntPtr.Zero;
            GCHandle hIv = GCHandle.Alloc(iv, GCHandleType.Pinned), hTag = GCHandle.Alloc(tag, GCHandleType.Pinned);
            try
            {
                Check(BCryptOpenAlgorithmProvider(out alg, "AES", null, 0));
                byte[] mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
                Check(BCryptSetProperty(alg, "ChainingMode", mode, mode.Length, 0));
                Check(BCryptGenerateSymmetricKey(alg, out key, IntPtr.Zero, 0, secret, secret.Length, 0));
                AuthInfo info = new AuthInfo();
                info.cbSize = Marshal.SizeOf(typeof(AuthInfo));
                info.dwInfoVersion = 1;
                info.pbNonce = hIv.AddrOfPinnedObject(); info.cbNonce = iv.Length;
                info.pbTag = hTag.AddrOfPinnedObject(); info.cbTag = tag.Length;
                byte[] output = new byte[input.Length];
                int written;
                Check(encrypt
                    ? BCryptEncrypt(key, input, input.Length, ref info, IntPtr.Zero, 0, output, output.Length, out written, 0)
                    : BCryptDecrypt(key, input, input.Length, ref info, IntPtr.Zero, 0, output, output.Length, out written, 0));
                return output;
            }
            finally
            {
                if (key != IntPtr.Zero) BCryptDestroyKey(key);
                if (alg != IntPtr.Zero) BCryptCloseAlgorithmProvider(alg, 0);
                hIv.Free();
                hTag.Free();
            }
        }

        static void Check(int status)
        {
            if (status != 0) throw new RouterException("Could not encrypt or decrypt router data (0x" + status.ToString("X8") + ").");
        }
    }
}
