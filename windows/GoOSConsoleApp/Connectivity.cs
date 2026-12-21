using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GoOSConsoleApp;

// ===================== Wi-Fi / Bluetooth / Controller battery service =====================
public class WifiNetworkInfo
{
    public string Ssid { get; set; } = "";
    public int Signal { get; set; }
    public string Security { get; set; } = "";
    public bool Connected { get; set; }
}

public class WifiStatusInfo
{
    public bool AdapterPresent { get; set; }
    public bool AdapterEnabled { get; set; }
    public bool Connected { get; set; }
    public string Ssid { get; set; } = "";
    public int Signal { get; set; }
    public string Interface { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Summary { get; set; } = "";
    public List<WifiNetworkInfo> Networks { get; set; } = new();
}

public class BtDeviceInfo
{
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string InstanceId { get; set; } = "";
    public bool IsRadio { get; set; }
    public bool IsController { get; set; }
}

public class BluetoothStatusInfo
{
    public bool Available { get; set; }
    public bool RadioOn { get; set; }
    public List<BtDeviceInfo> Devices { get; set; } = new();
    public string Summary { get; set; } = "";
    public List<BtDeviceInfo> Controllers => Devices.Where(d => d.IsController).ToList();
}

public class ControllerBatteryInfo
{
    public bool Connected { get; set; }
    public int Index { get; set; } = -1;
    public int BatteryType { get; set; }        // 0 disconnected, 1 wired, 2 alkaline, 3 nimh, 4 lithium
    public int BatteryLevel { get; set; }       // 0 empty, 1 low, 2 medium, 3 full
    public int Percent { get; set; } = -1;
    public bool Charging { get; set; }
    public string LevelText { get; set; } = "";
    public string Connection { get; set; } = "";
    public string ControllerName { get; set; } = "";
}

public static class ConnectivityService
{
    // ---------------- process helper ----------------
    private static string Run(string file, string args, int timeoutMs = 8000)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            var so = p.StandardOutput.ReadToEndAsync();
            var se = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return ""; }
            var output = so.GetAwaiter().GetResult();
            var err = se.GetAwaiter().GetResult();
            return string.IsNullOrWhiteSpace(output) ? err : output + (string.IsNullOrWhiteSpace(err) ? "" : "\n" + err);
        }
        catch { return ""; }
    }

    private static string RunPowerShell(string script, int timeoutMs = 12000)
        => Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"", timeoutMs);

    // ---------------- Wi-Fi ----------------
    public static WifiStatusInfo GetWifiStatus()
    {
        var st = new WifiStatusInfo();
        try
        {
            var nics = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211).ToList();
            st.AdapterPresent = nics.Count > 0;
            foreach (var n in nics)
            {
                var op = n.OperationalStatus;
                if (op == OperationalStatus.Up) { st.AdapterEnabled = true; if (string.IsNullOrEmpty(st.Interface)) st.Interface = n.Name; }
                var ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (ip != null && op == OperationalStatus.Up) st.IpAddress = ip.Address.ToString();
            }
            if (string.IsNullOrEmpty(st.Interface) && nics.Count > 0) st.Interface = nics[0].Name;
        }
        catch { }

        var raw = Run("netsh", "wlan show interfaces");
        string state = "", ssid = "";
        int signal = 0;
        foreach (var line0 in raw.Split('\n'))
        {
            var line = line0.TrimEnd('\r');
            int idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var key = line.Substring(0, idx).Trim().ToLowerInvariant();
            var val = line.Substring(idx + 1).Trim();
            var keyNorm = Regex.Replace(key, @"\s+", " ");
            if (keyNorm == "state") state = val;
            else if (keyNorm == "ssid") ssid = val;
            else if (keyNorm == "signal")
            {
                var m = Regex.Match(val, @"(\d+)");
                if (m.Success) int.TryParse(m.Groups[1].Value, out signal);
            }
        }
        if (!string.IsNullOrEmpty(ssid) && !state.Contains("disconnect", StringComparison.OrdinalIgnoreCase))
        {
            st.Connected = true;
            st.Ssid = ssid;
            st.Signal = signal;
            st.AdapterEnabled = true;
        }
        else if (raw.Contains("wlansvc", StringComparison.OrdinalIgnoreCase) || raw.Contains("Wireless AutoConfig", StringComparison.OrdinalIgnoreCase))
        {
            st.Summary = "Wi-Fi service (WLAN AutoConfig) is not running or Wi-Fi is disabled.";
        }
        if (string.IsNullOrEmpty(st.Summary))
        {
            if (!st.AdapterPresent) st.Summary = "No Wi-Fi adapter detected on this PC.";
            else if (st.Connected) st.Summary = "Connected to " + st.Ssid + " (" + st.Signal + "% signal)";
            else if (!st.AdapterEnabled) st.Summary = "Wi-Fi adapter is disabled.";
            else st.Summary = "Wi-Fi adapter is on - not connected to a network.";
        }
        return st;
    }

    public static List<WifiNetworkInfo> GetWifiNetworks(string connectedSsid = "")
    {
        var list = new List<WifiNetworkInfo>();
        var raw = Run("netsh", "wlan show networks mode=bssid", 12000);
        WifiNetworkInfo? cur = null;
        foreach (var line0 in raw.Split('\n'))
        {
            var line = line0.TrimEnd('\r');
            var mSsid = Regex.Match(line, @"^\s*SSID\s+\d+\s*:\s*(.*)$");
            if (mSsid.Success)
            {
                var name = mSsid.Groups[1].Value.Trim();
                cur = string.IsNullOrEmpty(name) ? null : new WifiNetworkInfo { Ssid = name };
                if (cur != null)
                {
                    cur.Connected = !string.IsNullOrEmpty(connectedSsid) && cur.Ssid.Equals(connectedSsid, StringComparison.OrdinalIgnoreCase);
                    var existing = list.FirstOrDefault(x => x.Ssid.Equals(cur.Ssid, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) { cur = existing; continue; }
                    list.Add(cur);
                }
                continue;
            }
            if (cur == null) continue;
            int idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var key = line.Substring(0, idx).Trim().ToLowerInvariant();
            var val = line.Substring(idx + 1).Trim();
            if (key == "authentication" && string.IsNullOrEmpty(cur.Security)) cur.Security = val;
            else if (key == "signal")
            {
                var m = Regex.Match(val, @"(\d+)");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var sig) && sig > cur.Signal) cur.Signal = sig;
            }
        }
        return list.OrderByDescending(n => n.Connected).ThenByDescending(n => n.Signal).ToList();
    }

    public static List<string> GetWifiProfiles()
    {
        var profiles = new List<string>();
        var raw = Run("netsh", "wlan show profiles");
        foreach (var line0 in raw.Split('\n'))
        {
            var line = line0.TrimEnd('\r');
            if (!line.Contains("Profile", StringComparison.OrdinalIgnoreCase)) continue;
            int idx = line.LastIndexOf(':');
            if (idx <= 0) continue;
            var name = line.Substring(idx + 1).Trim();
            if (name.Length > 0 && !profiles.Contains(name, StringComparer.OrdinalIgnoreCase)) profiles.Add(name);
        }
        return profiles;
    }

    public static (bool Ok, string Message) ConnectWifi(string ssid)
    {
        var escaped = ssid.Replace("\"", "");
        var output = Run("netsh", "wlan connect name=\"" + escaped + "\" ssid=\"" + escaped + "\"", 12000);
        var ok = !output.Contains("failed", StringComparison.OrdinalIgnoreCase)
                 && !output.Contains("not", StringComparison.OrdinalIgnoreCase) || output.Contains("completed", StringComparison.OrdinalIgnoreCase);
        ok = output.Contains("Connection request was completed", StringComparison.OrdinalIgnoreCase)
             || output.Contains("completed successfully", StringComparison.OrdinalIgnoreCase);
        return (ok, ok ? "Connection request sent for \"" + ssid + "\". GoOS will show it connected in a few seconds."
                        : "Could not connect to \"" + ssid + "\". " + (string.IsNullOrWhiteSpace(output) ? "No saved Wi-Fi profile for this network - connect once from Windows Wi-Fi settings." : output.Trim()));
    }

    public static (bool Ok, string Message) SetWifiAdapter(bool enable)
    {
        string iface = "";
        try
        {
            iface = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .Select(n => n.Name).FirstOrDefault() ?? "";
        }
        catch { }
        if (string.IsNullOrEmpty(iface)) return (false, "No Wi-Fi adapter detected on this PC.");
        var output = Run("netsh", "interface set interface name=\"" + iface + "\" admin=" + (enable ? "enabled" : "disabled"), 10000);
        var ok = !output.Contains("error", StringComparison.OrdinalIgnoreCase)
                 && !output.Contains("elevation", StringComparison.OrdinalIgnoreCase)
                 && !output.Contains("requires", StringComparison.OrdinalIgnoreCase)
                 && !output.Contains("failed", StringComparison.OrdinalIgnoreCase)
                 && !output.Contains("The request is not supported", StringComparison.OrdinalIgnoreCase);
        if (ok) return (true, "Wi-Fi adapter \"" + iface + "\" " + (enable ? "enabled" : "disabled") + ".");
        var hint = output.Contains("elevation", StringComparison.OrdinalIgnoreCase) || output.Contains("requires", StringComparison.OrdinalIgnoreCase) || output.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)
            ? " GoOS needs to run as administrator to toggle the adapter."
            : "";
        return (false, "Could not " + (enable ? "enable" : "disable") + " Wi-Fi." + hint + (string.IsNullOrWhiteSpace(output) ? "" : " " + output.Trim()));
    }

    public static void OpenWindowsWifiSettings() => OpenSettings("ms-settings:network-wifi");
    public static void OpenWindowsBluetoothSettings() => OpenSettings("ms-settings:bluetooth");
    public static void OpenWindowsNetworkSettings() => OpenSettings("ms-settings:network");
    public static void OpenGameControllers() => OpenSettings("joy.cpl");

    private static void OpenSettings(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
    }

    // ---------------- Bluetooth ----------------
    public static BluetoothStatusInfo GetBluetoothStatus(ControllerBatteryInfo? battery = null)
    {
        var st = new BluetoothStatusInfo();
        var script = "$ErrorActionPreference='SilentlyContinue'; Get-PnpDevice -Class Bluetooth -PresentOnly | ForEach-Object { [pscustomobject]@{ Name=[string]$_.FriendlyName; Status=[string]$_.Status; Id=[string]$_.InstanceId } } | ConvertTo-Json -Compress";
        var raw = RunPowerShell(script);
        try
        {
            if (!string.IsNullOrWhiteSpace(raw) && raw.TrimStart().StartsWith("["))
            {
                using var doc = JsonDocument.Parse(raw.Trim());
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    var name = GetStr(el, "Name"); var status = GetStr(el, "Status"); var id = GetStr(el, "Id");
                    if (name.Length == 0) continue;
                    var d = new BtDeviceInfo { Name = name, Status = status, InstanceId = id };
                    d.IsRadio = Regex.IsMatch(name, @"(radio|wireless bluetooth|bluetooth adapter|bluetooth usb|bluetooth module|bluetooth\(r\)|802\.11)", RegexOptions.IgnoreCase);
                    d.IsController = Regex.IsMatch(name, @"(xbox|controller|gamepad|dualsense|dualshock|joy-con|pro controller|8bitdo|steam controller)", RegexOptions.IgnoreCase);
                    st.Devices.Add(d);
                }
            }
            else if (!string.IsNullOrWhiteSpace(raw) && raw.TrimStart().StartsWith("{"))
            {
                using var doc = JsonDocument.Parse(raw.Trim());
                var el = doc.RootElement;
                var name = GetStr(el, "Name"); var status = GetStr(el, "Status"); var id = GetStr(el, "Id");
                if (name.Length > 0) st.Devices.Add(new BtDeviceInfo { Name = name, Status = status, InstanceId = id, IsRadio = Regex.IsMatch(name, @"(radio|wireless bluetooth|bluetooth adapter|bluetooth usb|bluetooth module)", RegexOptions.IgnoreCase), IsController = Regex.IsMatch(name, @"(xbox|controller|gamepad|dualsense|dualshock|joy-con|pro controller)", RegexOptions.IgnoreCase) });
            }
        }
        catch { }
        st.Available = st.Devices.Count > 0;
        var radios = st.Devices.Where(d => d.IsRadio).ToList();
        if (radios.Count > 0) st.RadioOn = radios.Any(d => d.Status.Equals("OK", StringComparison.OrdinalIgnoreCase));
        else st.RadioOn = st.Devices.Any(d => d.Status.Equals("OK", StringComparison.OrdinalIgnoreCase));
        st.Summary = !st.Available ? "No Bluetooth radio detected on this PC."
                    : st.RadioOn ? "Bluetooth is on" + (st.Controllers.Count > 0 ? " - controller connected: " + st.Controllers[0].Name : "")
                    : "Bluetooth is off or no Bluetooth devices are active.";
        return st;
    }

    private static string GetStr(JsonElement el, string prop)
    {
        foreach (var p in el.EnumerateObject())
            if (string.Equals(p.Name, prop, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        return "";
    }

    public static (bool Ok, string Message) SetBluetoothRadio(bool enable)
    {
        var verb = enable ? "Enable-PnpDevice" : "Disable-PnpDevice";
        var script = "$ErrorActionPreference='Stop'; $r = Get-PnpDevice -Class Bluetooth -PresentOnly | Where-Object { $_.FriendlyName -match 'Radio|Adapter|Wireless Bluetooth|Bluetooth USB|Bluetooth Module|802\\.11' }; if(-not $r){ 'No Bluetooth radio found'; exit 2 }; try { $r | ForEach-Object { " + verb + " -InstanceId $_.InstanceId -Confirm:$false -ErrorAction Stop }; 'OK' } catch { 'ERR: ' + $_.Exception.Message }";
        var raw = RunPowerShell(script, 15000);
        var ok = raw.Contains("OK", StringComparison.OrdinalIgnoreCase) && !raw.Contains("ERR", StringComparison.OrdinalIgnoreCase);
        if (ok) return (true, "Bluetooth radio " + (enable ? "turned on" : "turned off") + ".");
        var hint = raw.Contains("denied", StringComparison.OrdinalIgnoreCase) || raw.Contains("privilege", StringComparison.OrdinalIgnoreCase) || raw.Contains("administrator", StringComparison.OrdinalIgnoreCase)
            ? " GoOS needs to run as administrator to toggle Bluetooth."
            : "";
        return (false, "Could not turn Bluetooth " + (enable ? "on" : "off") + "." + hint + (string.IsNullOrWhiteSpace(raw) ? "" : " " + raw.Trim()));
    }

    // ---------------- Controller battery (XInput + Bluetooth gamepads) ----------------
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_BATTERY_INFORMATION
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState", SetLastError = false)]
    private static extern uint XInputGetState14(uint dwUserIndex, out XINPUT_STATE pState);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation", SetLastError = false)]
    private static extern uint XInputGetBatteryInformation14(uint dwUserIndex, byte devType, out XINPUT_BATTERY_INFORMATION pBatteryInformation);

    public static ControllerBatteryInfo GetControllerBattery(string controllerNameHint = "")
    {
        var res = new ControllerBatteryInfo();
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState14(i, out _) != 0) continue;
                res.Connected = true;
                res.Index = (int)i;
                break;
            }
            if (!res.Connected) return res;
            if (XInputGetBatteryInformation14((uint)res.Index, 0 /* BATTERY_DEVTYPE_GAMEPAD */, out var batt) == 0)
            {
                res.BatteryType = batt.BatteryType;
                res.BatteryLevel = batt.BatteryLevel;
                res.Charging = batt.BatteryType == 1;
                switch (batt.BatteryLevel)
                {
                    case 3: res.Percent = 100; res.LevelText = "Full"; break;
                    case 2: res.Percent = 60; res.LevelText = "Medium"; break;
                    case 1: res.Percent = 20; res.LevelText = "Low"; break;
                    case 0: res.Percent = 5; res.LevelText = "Empty"; break;
                    default: res.Percent = -1; res.LevelText = "Unknown"; break;
                }
                switch (batt.BatteryType)
                {
                    case 1: res.Percent = 100; res.LevelText = "Wired (charging)"; res.Connection = "USB / wired"; break;
                    case 2: res.Connection = "Wireless (Bluetooth / adapter) - alkaline"; break;
                    case 3: res.Connection = "Wireless (Bluetooth / adapter) - NiMH"; break;
                    case 4: res.Connection = "Wireless (Bluetooth / adapter) - Lithium"; break;
                    case 0: res.Connection = "Disconnected"; break;
                    default: res.Connection = "Unknown"; break;
                }
            }
            res.ControllerName = !string.IsNullOrWhiteSpace(controllerNameHint) ? controllerNameHint : "Xbox Controller";
        }
        catch { }
        return res;
    }
}
