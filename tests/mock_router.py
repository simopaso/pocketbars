"""A pretend ZTE U30 Pro for tests. It checks logins, signatures and encryption as strictly as the real one. All data is made up."""
import base64, hashlib, json, os, sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qsl, urlparse
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa
from cryptography.hazmat.primitives.ciphers.aead import AESGCM

sha = lambda s: hashlib.sha256(s.encode()).hexdigest().upper()
b64 = lambda s: base64.b64encode(s.encode()).decode()
KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
PEM = KEY.public_key().public_bytes(serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo).decode()

PUBLIC = dict(network_provider_fullname="Example Mobile", network_type="LTE", signalbar="4", network_lte_rsrp="-91", Z5g_rsrp="", ppp_status="ppp_connected",
    battery_vol_percent="76", battery_charging="1", wifi_access_sta_num="3", sms_unread_num="1", model_name="MU5358", wa_inner_version="TEST_B10", cr_version="CR_TEST",
    flux_realtime_rx_thrpt="2411724", flux_realtime_tx_thrpt="310000", flux_monthly_rx_bytes="38654705664", flux_monthly_tx_bytes="4294967296", flux_monthly_time="432000", new_version_state="0",
    simcard_roam="Home", Language="en", psw_fail_num_str="5", login_lock_time="0")
PRIVATE = dict(flux_data_volume_limit_switch="1", flux_data_volume_limit_unit="data", flux_data_volume_limit_size="100_1024", flux_data_volume_alert_percent="80", flux_auto_clear_flow_data_switch="on",
    flux_clear_date="1", flux_limited_disconnect="0", network_net_select="5G_NSA", network_net_select_mode="auto_select", m_netselect_save="", wifi6_mode="1", sleep_sysIdleTimeToSleep="10", web_wifi_nfc_switch="0",
    battery_protection="1", power_supply_mode="0", router_bw_switch="0", indicator_light_switch="1", usb_port_switch="1", usb_network_protocal="0", lan_ipaddr="192.168.0.1", lan_netmask="255.255.255.0",
    dhcpEnabled="1", dhcpStart="192.168.0.100", dhcpEnd="192.168.0.200", dhcpLease_hour="24h", mtu="1500", tcp_mss="1460", reboot_schedule_enable="1", reboot_schedule_mode="1", reboot_hour1="2", reboot_min1="0",
    reboot_hour2="2", reboot_min2="0", reboot_timeframe_hours1="2", reboot_timeframe_hours2="2", reboot_dow="2", reboot_dod="7", systime_mode="sntp", modem_main_state="modem_init_complete", sim_pin_status="0",
    sim_pinnumber="3", puknumber="10", sim_pin_save_flag="0", hardware_version="HW1", imei="000000000000000", mac_address="02:00:00:00:00:01", lte_band_lock="", nr_band_lock="78", user_ip_addr="192.168.0.101",
    apn_mode="auto", apn_interface_version="2", profile_name_ui="Example", wan_apn_ui="internet", dm_new_version="TEST_B11")
# What each command may contain. Anything else is refused, so a misspelt parameter fails the test.
WRITES = {"SET_BEARER_PREFERENCE": "BearerPreference", "SET_CONNECTION_MODE": "ConnectionMode dial_roam_setting_option", "CONNECT_NETWORK": "notCallback", "DISCONNECT_NETWORK": "notCallback",
    "BATTERY_PROTECTION_SETTING": "battery_protection", "POWER_SUPPLY_SETTING": "power_supply_mode", "SPEED_LIM_POWER_SAVE_SET": "router_bw_switch", "INDICATOR_LIGHT_SETTING": "indicator_light_switch",
    "WIFI_NFC_SET": "web_wifi_nfc_switch", "WIFI6_MODE_SETTING": "wifi6_mode", "USB_PORT_SETTING": "usb_port_switch", "SET_WIFI_SLEEP_INFO": "sleep_sysIdleTimeToSleep", "SET_USB_NETWORK_PROTOCAL": "usb_network_protocal",
    "SET_DEVICE_MTU": "mtu tcp_mss", "FIX_TIME_REBOOT_SCHEDULE": "reboot_schedule_enable reboot_schedule_mode reboot_hour1 reboot_min1 reboot_hour2 reboot_min2 reboot_timeframe_hours1 reboot_timeframe_hours2 reboot_dow reboot_dod",
    "REBOOT_DEVICE": "", "SHUTDOWN_DEVICE": "", "RESTORE_FACTORY_SETTINGS_EXTEND": "delete_user_data", "SET_WEB_LANGUAGE": "Language",
    "DATA_LIMIT_SETTING": "flux_data_volume_limit_unit flux_data_volume_limit_size flux_data_volume_alert_percent flux_auto_clear_flow_data_switch flux_clear_date flux_limited_disconnect flux_data_volume_limit_switch notify_deviceui_enable",
    "FLOW_CALIBRATION_MANUAL": "calibration_way time data", "SetUpgAutoSetting": "UpgMode UpgIntervalDay UpgRoamPermission", "IF_UPGRADE": "select_op ota_manual_check_roam_state", "EDIT_HOSTNAME": "mac hostname",
    "DHCP_RESERVATION_TO_STATIC": "host_name_web mac_addr_web ip_addr_web", "DHCP_RESERVATION_DEL": "mac_addr", "CELL_LOCK": "pci earfcn rat", "UNLOCK_ALL_CELL": "", "LTE_BAND_LOCK": "lte_band_lock", "NR_BAND_LOCK": "nr_band_lock",
    "switchWiFiModule": "SwitchOption", "switchWiFiChip": "ChipEnum GuestEnable", "setAccessPointInfo": "ChipIndex AccessPointIndex QrImageShow lan_sec_ssid_control wifi_syncparas_flag SSID ApIsolate AuthMode ApBroadcastDisabled ApMaxStationNumber EncrypType Password",
    "DHCP_SETTING": "lanIp lanNetmask lanDhcpType dhcpStart dhcpEnd dhcpLease dhcp_reboot_flag mac_ip_reset", "CHANGE_PASSWORD": "newPassword oldPassword", "ENABLE_PIN": "OldPinNumber NewPinNumber sim_pin_save_flag",
    "DISABLE_PIN": "OldPinNumber sim_pin_save_flag", "ENTER_PIN": "PinNumber sim_pin_save_flag", "ENTER_PUK": "PUKNumber PinNumber sim_pin_save_flag", "SCAN_NETWORK": "", "SET_NETWORK": "NetworkNumber Rat",
    "SEND_SMS": "notCallback Number sms_time MessageBody ID encode_type", "DELETE_SMS": "msg_id notCallback", "SET_MSG_READ": "msg_id tag", "SET_MESSAGE_CENTER": "save_time MessageCenter status_save save_location notCallback",
    "USSD_PROCESS": "USSD_operator USSD_send_number USSD_reply_number notCallback", "setDeviceAccessControlList": "AclMode WhiteMacList BlackMacList WhiteNameList BlackNameList",
    "CHILD_MAC_RULE_ADD": "child_mac_rule_info", "CHILD_MAC_RULE_UPDATE": "mac_addr child_mac_rule_info", "CHILD_MAC_RULE_CLEAR": "mac_addr", "LOGOUT": "",
    "APN_PROC_EX": "apn_action apn_mode profile_name apn_wan_dial apn_select apn_pdp_type apn_pdp_select apn_pdp_addr index apn_wan_apn apn_ppp_auth_mode apn_ppp_username apn_ppp_passwd dns_mode prefer_dns_manual standby_dns_manual "
        "apn_ipv6_wan_apn apn_ipv6_ppp_auth_mode apn_ipv6_ppp_username apn_ipv6_ppp_passwd ipv6_dns_mode ipv6_prefer_dns_manual ipv6_standby_dns_manual set_default_flag"}
SECRET = {"Password", "newPassword", "OldPinNumber", "NewPinNumber", "PinNumber", "PUKNumber", "Number", "MessageBody", "apn_ppp_passwd", "apn_ipv6_ppp_passwd"}

class S:  # state
    password = "Test-pass1"; cookie = None; key = None; ld = rd = ""; fails = 5; log = []
    wifi = dict(SSID="Example Wi-Fi", Password="wifi-secret", AuthMode="WPA2PSKWPA3PSK", ApMaxStationNumber="16", ApIsolate="0", ApBroadcastDisabled="0"); band = "chip2"; module = "1"
    acl = dict(AclMode="2", WhiteMacList="", BlackMacList="02:00:00:00:00:99;", WhiteNameList="", BlackNameList="Old tablet;")
    fixed = {"02:00:00:00:00:12"}; names = {}; rules = {}; locked = [dict(rat="12", pci="101", earfcn="1300")]
    apns = [["Work", "work.example", "chap", "me", "apn-secret", "IPv4v6"]]
    sms = [dict(id="4", number="+358400000001", content="Thanks, see you at six!", date="26,12,24,15,2,11,+8", tag="1"), dict(id="3", number="0400000001", content="Shall we meet today?", date="26,12,24,14,55,0,+8", tag="2"),
        dict(id="2", number="Example", content="You have used 80% of your data plan. \U0001F4F6", date="26,12,20,9,0,0,+8", tag="0"), dict(id="1", number="+358400000001", content="Hello! \u00c4iti says hi.", date="26,12,19,18,30,0,+8", tag="0")]

SIM = dict(sim_msisdn="+358400000009", sim_iccid="8900000000000001234", sim_imsi="001010000005678")
def enc(s):
    if not S.key: return ""
    iv = os.urandom(12); c = AESGCM(S.key).encrypt(iv, s.encode(), None)
    return base64.b64encode(iv + c[-16:] + c[:-16]).decode()
def dec(s):
    raw = base64.b64decode(s); return AESGCM(S.key).decrypt(raw[:12], raw[28:] + raw[12:28], None).decode()

def station(n, ip, i):
    mac = "02:00:00:00:00:%02d" % i
    return dict(hostname=n, ip_addr=ip, mac_addr=mac, mac_bind_flag="1" if mac in S.fixed else "2")

def read(cmd, q, ok):
    if cmd == "LD": S.ld = os.urandom(16).hex().upper(); return {"LD": S.ld}
    if cmd == "RD": S.rd = os.urandom(16).hex(); return {"RD": S.rd}
    if cmd == "loginfo": return {"loginfo": "ok" if ok else ""}
    if cmd == "psw_fail_num_str": return {cmd: str(S.fails)}
    if cmd in PUBLIC: return {cmd: PUBLIC[cmd]}
    if cmd == "station_list": return {cmd: [station("Phone", "192.168.0.102", 11), station("Laptop", "192.168.0.101", 12)]}
    if cmd == "lan_station_list": return {cmd: [station("Desktop", "192.168.0.103", 13)]}
    if not ok: return {cmd: ""}
    table = {
        "web_crt_get": lambda: {"result": PEM}, "ConnectionMode": lambda: dict(connectionMode=PRIVATE.get("ConnectionMode", "auto_dial"), autoConnectWhenRoaming=PRIVATE.get("dial_roam_setting_option", "off")),
        "hostNameList": lambda: {"devices": [dict(mac=m, hostname=n) for m, n in S.names.items()]},
        "queryWiFiModuleSwitch": lambda: {"WiFiModuleSwitch": S.module},
        "queryAccessPointInfo": lambda: {"ResponseList": [dict(S.wifi, Password=enc(b64(S.wifi["Password"])), ChipIndex=c, AccessPointIndex="0", QrImageUrl="/img/qr.png", AccessPointSwitchStatus="1" if S.band == "chip%d" % (int(c) + 1) else "0") for c in "01"]},
        "sms_data_total": lambda: {"messages": [dict(m, number=enc(b64(m["number"])), content=enc(b64(m["content"]))) for m in S.sms]},
        "sms_parameter_info": lambda: dict(sms_para_sca="+358400000000", sms_para_validity_period="255"), "sms_cmd_status_info": lambda: {"sms_cmd_status_result": "3"},
        "m_netselect_status": lambda: {cmd: "manual_selected"}, "m_netselect_result": lambda: {cmd: "manual_success"}, "network_m_netselect_contents": lambda: {cmd: '2,Example Mobile,24491,7;1,Other Net,24405,12;3,Third,24412,7'},
        "ussd_write_flag": lambda: {cmd: "16"}, "ussd_data_info": lambda: dict(ussd_data="Balance 5 e. 1: More".encode("utf-16-be").hex(), ussd_action="1", ussd_dcs="0"),
        "queryDeviceAccessControlList": lambda: S.acl, "child_mac_rule_info": lambda: {cmd: S.rules.get(q.get("mac_addr"), "")},
        "GetUpgAutoSetting": lambda: dict(UpgMode="1", UpgIntervalDay="15", UpgRoamPermission="0"), "frequency_support_4g": lambda: {cmd: [1, 3, 7, 8, 20, 28, 38]}, "frequency_support_5g": lambda: {cmd: [1, 3, 28, 78]},
        "network_information": lambda: dict(Lte_bands="3", Lte_fcn="1300", Lte_pci="101", Lte_cell_id="A1B2C3", lte_rsrp="-91", lte_rsrq="-10", lte_rssi="-62", Lte_snr="14.2", lte_tac="1F40", Nr_bands="78", Nr_signal_strength="-95", Nr_pci="55", Nr_snr="11", Nr_fcn="636666", Nr_cell_id=""),
        "neighbor_cell_info": lambda: {cmd: [dict(band="3", earfcn="1300", pci="204", rsrp="-101", rsrq="-14", sinr="3", type="4G")]}, "locked_cell_info": lambda: {cmd: S.locked}}
    if cmd in SIM: return {cmd: enc(SIM[cmd])}
    if cmd in table: return table[cmd]()
    if cmd.startswith("APN_config") or cmd.startswith("ipv6_APN_config"):
        i = int(cmd.split("config")[1])
        if i >= len(S.apns): return {cmd: ""}
        n, a, auth, user, pw, t = S.apns[i]
        return {cmd: enc("($)".join([n, a, "manual", "*99#", auth, user, pw, t, "auto", ""]))}
    return {cmd: PRIVATE.get(cmd, "")}

def write(g, p, ok):
    if g == "LOGIN":
        if p["password"] != sha(sha(S.password) + S.ld): S.fails -= 1; return {"result": "3"}, None
        S.fails = 5; S.cookie = os.urandom(8).hex(); S.key = None; return {"result": "0"}, S.cookie
    if p.pop("AD", "") != sha(sha(PUBLIC["wa_inner_version"] + PUBLIC["cr_version"]) + S.rd): return {"result": "failure", "why": "signature"}, None
    S.rd = "used"
    if not ok: return {"result": "failure", "why": "login"}, None
    if g == "web_http_enstr_set":
        S.key = bytes.fromhex(KEY.decrypt(base64.b64decode(p["web_enstr"]), padding.PKCS1v15()).decode()); return {"result": "success"}, None
    if g not in WRITES or set(p) - set(WRITES[g].split()): S.log.append(["REFUSED " + g, p]); return {"result": "failure"}, None
    try: p = {k: dec(v) if k in SECRET and v else v for k, v in p.items()}
    except Exception: S.log.append(["NOT ENCRYPTED " + g, sorted(p)]); return {"result": "failure"}, None
    S.log.append([g, p])
    if g == "CHANGE_PASSWORD":
        if p["oldPassword"] != sha(S.password): return {"result": "failure"}, None
        S.password = p["newPassword"]
    elif g in ("DISCONNECT_NETWORK", "CONNECT_NETWORK"): PUBLIC["ppp_status"] = "ppp_connected" if g[0] == "C" else "ppp_disconnected"
    elif g == "SET_BEARER_PREFERENCE": PRIVATE["network_net_select"] = p["BearerPreference"]
    elif g in ("ENABLE_PIN", "DISABLE_PIN", "ENTER_PIN") and (p.get("OldPinNumber") or p.get("PinNumber")) != "1234": return {"result": "failure"}, None
    elif g == "ENABLE_PIN": PRIVATE["sim_pin_status"] = "1"
    elif g == "DISABLE_PIN": PRIVATE["sim_pin_status"] = "0"
    elif g == "setAccessPointInfo": S.wifi.update({k: v for k, v in p.items() if k in S.wifi}); S.wifi["Password"] = base64.b64decode(p["Password"]).decode()
    elif g == "switchWiFiChip": S.band = p["ChipEnum"]; S.module = "1"
    elif g == "switchWiFiModule": S.module = p["SwitchOption"]
    elif g == "setDeviceAccessControlList": S.acl = p
    elif g == "DHCP_RESERVATION_TO_STATIC": S.fixed.add(p["mac_addr_web"])
    elif g == "DHCP_RESERVATION_DEL": S.fixed.discard(p["mac_addr"].rstrip(";"))
    elif g == "EDIT_HOSTNAME": S.names[p["mac"]] = p["hostname"]
    elif g in ("CHILD_MAC_RULE_ADD", "CHILD_MAC_RULE_UPDATE"): S.rules[p["child_mac_rule_info"].split(";")[0]] = p["child_mac_rule_info"]
    elif g == "CHILD_MAC_RULE_CLEAR": S.rules.pop(p["mac_addr"], None)
    elif g == "DELETE_SMS": S.sms = [m for m in S.sms if m["id"] not in p["msg_id"].split(";")]
    elif g == "SET_MSG_READ":
        for m in S.sms: m["tag"] = "0" if m["id"] in p["msg_id"].split(";") else m["tag"]
    elif g == "IF_UPGRADE" and p["select_op"] == "check": PUBLIC["new_version_state"] = "1"
    elif g == "APN_PROC_EX":
        if p.get("apn_action") == "save":
            row = [p["profile_name"], p.get("apn_wan_apn") or p.get("apn_ipv6_wan_apn"), p.get("apn_ppp_auth_mode", "none"), p.get("apn_ppp_username", ""), p.get("apn_ppp_passwd", ""), p["apn_pdp_type"]]
            i = int(p["index"]); S.apns[i:i + 1] = [row]
        elif p.get("apn_action") == "delete": S.apns.pop(int(p["index"]))
        else: PRIVATE["apn_mode"] = p["apn_mode"]; PRIVATE["profile_name_ui"] = S.apns[int(p["index"])][0] if "index" in p else "Example"
    elif g == "LOGOUT": S.cookie = None
    else:
        for k, v in p.items(): (PUBLIC if k in PUBLIC else PRIVATE)[k] = v
    return {"result": "success"}, None

class H(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    def log_message(self, *a): pass
    def answer(self, data, cookie=None, kind="application/json"):
        body = data if isinstance(data, bytes) else json.dumps(data).encode()
        self.send_response(200); self.send_header("Content-Type", kind); self.send_header("Content-Length", str(len(body)))
        if cookie: self.send_header("Set-Cookie", "JSESSIONID=%s; path=/goform" % cookie)
        self.end_headers(); self.wfile.write(body)
    def ok(self): return S.cookie is not None and "JSESSIONID=" + S.cookie in self.headers.get("Cookie", "")
    def do_GET(self):
        u = urlparse(self.path); q = dict(parse_qsl(u.query))
        if u.path == "/_log": self.answer(S.log); S.log = []; return
        if u.path == "/_release": return self.answer({"tag_name": "v9.8.7", "html_url": "http://example.invalid/"})
        if u.path == "/_expire": S.cookie = None; return self.answer({})
        if u.path == "/img/qr.png": return self.answer(base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACAQAAAABazTCJAAAADElEQVR4nGNgaGAAAAGEAIFBf+qRAAAAAElFTkSuQmCC"), kind="image/png")
        if "index.html" not in self.headers.get("Referer", ""): return self.answer({})
        out = {}
        for c in q["cmd"].split(","): out.update(read(c, q, self.ok()))
        self.answer(out)
    def do_POST(self):
        p = dict(parse_qsl(self.rfile.read(int(self.headers["Content-Length"])).decode(), keep_blank_values=True))
        if "index.html" not in self.headers.get("Referer", ""): return self.answer({"result": "failure"})
        p.pop("isTest"); r, c = write(p.pop("goformId"), p, self.ok()); self.answer(r, c)

if __name__ == "__main__": ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), H).serve_forever()
