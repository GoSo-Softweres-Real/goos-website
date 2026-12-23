using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace GoOSEditions;

public partial class MainWindow : Window
{
    private CoreWebView2? _core;
    private const string EditionId = "clock";
    private const string EditionName = "GoOS 1™ Smart Clock OS";

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    public MainWindow()
    {
        InitializeComponent();
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/goos.ico")); } catch { }
        Loaded += async (_, _) => await InitAsync();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F11)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }
        };
    }

    private async Task InitAsync()
    {
        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoOS", "editions", EditionId, "webview2");
            Directory.CreateDirectory(dataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await EditionWeb.EnsureCoreWebView2Async(env);
            _core = EditionWeb.CoreWebView2;
            _core.Settings.IsStatusBarEnabled = false;
            _core.Settings.AreDefaultContextMenusEnabled = false;
            _core.Settings.IsZoomControlEnabled = false;
            _core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            _core.Settings.IsSwipeNavigationEnabled = false;
            _core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Allow; };
            _core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
            _core.NavigationStarting += (_, e) =>
            {
                var uri = e.Uri ?? string.Empty;
                if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
                    uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                    uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase))
                    return;
                e.Cancel = true;
                OpenExternal(uri);
            };
            _core.WebMessageReceived += async (_, e) =>
            {
                try
                {
                    string msg;
                    try { msg = e.TryGetWebMessageAsString(); } catch { msg = e.WebMessageAsJson; }
                    if (string.Equals(msg, "sysinfo", StringComparison.OrdinalIgnoreCase))
                    {
                        var json = await BuildSysInfoAsync();
                        _core.PostWebMessageAsJson(json);
                        return;
                    }
                    if (!string.IsNullOrEmpty(msg) && msg.TrimStart().StartsWith("{"))
                    {
                        using var doc = JsonDocument.Parse(msg);
                        if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "control" &&
                            doc.RootElement.TryGetProperty("action", out var act))
                        {
                            RunControl(act.GetString() ?? string.Empty);
                        }
                    }
                    if (!string.IsNullOrEmpty(msg) && msg.TrimStart().StartsWith("{"))
                    {
                        using var doc = JsonDocument.Parse(msg);
                        if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "launch" &&
                            doc.RootElement.TryGetProperty("target", out var tg))
                        {
                            OpenExternal(tg.GetString() ?? string.Empty);
                        }
                    }
                }
                catch { }
            };
            var uiPath = Path.Combine(dataDir, "ui.html");
            File.WriteAllText(uiPath, LoadUiHtml(), new UTF8Encoding(false));
            _core.SetVirtualHostNameToFolderMapping("goos.local", dataDir, CoreWebView2HostResourceAccessKind.Allow);
            _core.Navigate("https://goos.local/ui.html");
        }
        catch (Exception ex)
        {
            MessageBox.Show(EditionName + " could not start the UI.\n\n" + ex.Message,
                EditionName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void OpenExternal(string uri)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(uri)) return;
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch { }
    }

    private static string LoadUiHtml()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("ui.html", StringComparison.OrdinalIgnoreCase));
        if (name != null)
        {
            using var s = asm.GetManifestResourceStream(name);
            if (s != null)
            {
                using var r = new StreamReader(s, Encoding.UTF8);
                return r.ReadToEnd();
            }
        }
        var p = Path.Combine(AppContext.BaseDirectory, "ui.html");
        if (File.Exists(p)) return File.ReadAllText(p, Encoding.UTF8);
        return "<html><body style='font-family:Segoe UI;padding:24px'>" + EditionName + "</body></html>";
    }


    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    private static void RunControl(string action)
    {
        try
        {
            switch (action)
            {
                case "lock": LockWorkStation(); break;
                case "notepad": Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true }); break;
                case "calc": Process.Start(new ProcessStartInfo("calc.exe") { UseShellExecute = true }); break;
                case "explorer": Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); break;
                case "settings": Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true }); break;
                case "taskmgr": Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); break;
                case "paint": Process.Start(new ProcessStartInfo("mspaint.exe") { UseShellExecute = true }); break;
                case "snipping": Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); break;
            }
        }
        catch { }
    }

    private static string RunProcess(string file, string args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return string.Empty;
            var outp = p.StandardOutput.ReadToEndAsync();
            var err = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(true); } catch { }
                return string.Empty;
            }
            return outp.GetAwaiter().GetResult();
        }
        catch { return string.Empty; }
    }

    private static string ParseNetshValue(string output, string key)
    {
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
            var idx = line.IndexOf(':');
            if (idx >= 0) return line.Substring(idx + 1).Trim();
        }
        return string.Empty;
    }

    private static async Task<string> BuildSysInfoAsync()
    {
        return await Task.Run(() =>
        {
            int? percent = null;
            bool charging = false;
            try
            {
                if (GetSystemPowerStatus(out var ps))
                {
                    if (ps.BatteryLifePercent != 255) percent = ps.BatteryLifePercent;
                    charging = ps.ACLineStatus == 1;
                }
            }
            catch { }

            string ssid = string.Empty, signal = string.Empty, state = string.Empty;
            try
            {
                var netsh = RunProcess("netsh", "wlan show interfaces", 3500);
                ssid = ParseNetshValue(netsh, "SSID");
                signal = ParseNetshValue(netsh, "Signal");
                state = ParseNetshValue(netsh, "State");
            }
            catch { }

            var adapters = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    adapters.Add(ni.Name + " (" + ni.NetworkInterfaceType + ")");
                }
            }
            catch { }

            var bluetooth = new List<string>();
            try
            {
                var ps = RunProcess("powershell", "-NoProfile -ExecutionPolicy Bypass -Command \"Get-PnpDevice -Class Bluetooth -Status OK | Select-Object -ExpandProperty FriendlyName\"", 5000);
                foreach (var raw in ps.Split('\n'))
                {
                    var line = raw.Trim();
                    if (line.Length > 0) bluetooth.Add(line);
                }
            }
            catch { }

            string os = string.Empty, machine = string.Empty;
            try { os = RuntimeInformation.OSDescription; } catch { }
            try { machine = Environment.MachineName; } catch { }

            var payload = new
            {
                type = "sysinfo",
                edition = EditionName,
                battery = new { percent, charging },
                wifi = new { ssid, signal, state, adapters },
                bluetooth,
                os,
                machine
            };
            return JsonSerializer.Serialize(payload);
        });
    }
}
