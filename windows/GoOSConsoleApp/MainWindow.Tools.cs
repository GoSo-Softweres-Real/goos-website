using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    // ===================== power controls + quick view =====================
    private void GoOS_Sleep()
    {
        if (MessageBox.Show("Put this PC to sleep?", "GoOS Power", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0") { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception ex) { MessageBox.Show("Sleep failed: " + ex.Message, "GoOS Power"); }
    }

    private void GoOS_Restart()
    {
        if (MessageBox.Show("Restart this PC now?", "GoOS Power", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception ex) { MessageBox.Show("Restart failed: " + ex.Message, "GoOS Power"); }
    }

    private void GoOS_Shutdown()
    {
        if (MessageBox.Show("Shut down this PC now?", "GoOS Power", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception ex) { MessageBox.Show("Shutdown failed: " + ex.Message, "GoOS Power"); }
    }

    private void ShowQuickView()
    {
        SetPage("Quick View", "Quick settings, storage, CloudSoft and power controls");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "⚡  Quick View", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Fast controls for your GoOS console.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14) });

        long dataSize = DirBytes(_dataDir);
        var cloud = CloudSoftFolderPath();
        long cloudSize = DirBytes(cloud);
        string battery = "Unknown";
        try
        {
            var bat = Sys.PowerShell("$b=Get-CimInstance Win32_Battery | Select-Object -First 1; if($b){ [string]$b.EstimatedChargeRemaining }");
            if (!string.IsNullOrWhiteSpace(bat)) battery = bat.Trim() + "%";
        }
        catch { }

        sp.Children.Add(new TextBlock { Text = "Sound: " + (_extras.SoundEnabled ? "ON" : "OFF") + "   •   GoOS data: " + FmtBytes(dataSize) + "   •   CloudSoft: " + FmtBytes(cloudSize) + "   •   Battery: " + battery, Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 0, 0, 12) });

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton(_extras.SoundEnabled ? "🔊 Sound: ON" : "🔇 Sound: OFF", (_, _) => { _extras.SoundEnabled = !_extras.SoundEnabled; SoundService.Enabled = _extras.SoundEnabled; SaveExtras(); ShowQuickView(); }, _extras.SoundEnabled ? "#2563EB" : "#5566F0"));
        row.Children.Add(ActionButton("☁ Sync CloudSoft", (_, _) => CloudSoftSync(false), "#0EA5E9"));
        row.Children.Add(ActionButton("🧹 Clean Up for Space", (_, _) => ShowStorageCleanup(), "#16A34A"));
        row.Children.Add(ActionButton("🔐 Lock", (_, _) => LockGoOS(), "#5566F0"));
        row.Children.Add(ActionButton("🌙 Sleep", (_, _) => GoOS_Sleep(), "#5566F0"));
        row.Children.Add(ActionButton("🔄 Restart", (_, _) => GoOS_Restart(), "#D97706"));
        row.Children.Add(ActionButton("⏻ Shut Down", (_, _) => GoOS_Shutdown(), "#DC2626"));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock { Text = "Quick links", Foreground = Brush("#EEF2FF"), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) });
        var links = new WrapPanel();
        links.Children.Add(ActionButton("🔄 GoOS Updates", (_, _) => ShowSoftwareUpdate(), "#5566F0"));
        links.Children.Add(ActionButton("🖥 Device Manager", (_, _) => ShowDeviceManager(), "#5566F0"));
        links.Children.Add(ActionButton("📊 Task Manager", (_, _) => ShowTaskManager(), "#5566F0"));
        links.Children.Add(ActionButton("❤ GoOS Health", (_, _) => ShowGoOSHealth(), "#16A34A"));
        links.Children.Add(ActionButton("⌨ Command Prompt", (_, _) => ShowCommandPrompt(), "#334155"));
        links.Children.Add(ActionButton("🛡 AntiSoft", (_, _) => ShowAntiSoft(), "#0EA5E9"));
        sp.Children.Add(links);
        ContentPanel.Children.Add(sp);
    }

    // ===================== device manager =====================
    private void ShowDeviceManager()
    {
        SetPage("Device Manager", "Hardware devices on this PC (read-only list)");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "🖥  Device Manager", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Detected Plug and Play devices.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 10) });
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("🔄 Refresh", (_, _) => ShowDeviceManager(), "#2563EB"));
        row.Children.Add(ActionButton("🪟 Open Windows Device Manager", (_, _) => { try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message, "Device Manager"); } }));
        sp.Children.Add(row);

        try
        {
            var raw = Sys.PowerShell("Get-PnpDevice -PresentOnly | Sort-Object Class,FriendlyName | Select-Object -First 150 Status,Class,FriendlyName | ConvertTo-Json -Compress", 20000);
            if (string.IsNullOrWhiteSpace(raw)) sp.Children.Add(new TextBlock { Text = "No devices returned.", Foreground = Brush("#9AA6D4") });
            else
            {
                using var doc = JsonDocument.Parse(raw);
                var list = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
                foreach (var el in list)
                {
                    string st = el.TryGetProperty("Status", out var s) ? (s.GetString() ?? "") : "";
                    string cls = el.TryGetProperty("Class", out var c) ? (c.GetString() ?? "") : "";
                    string name = el.TryGetProperty("FriendlyName", out var n) ? (n.GetString() ?? "") : (el.TryGetProperty("Name", out var n2) ? (n2.GetString() ?? "") : "");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var ok = string.Equals(st, "OK", StringComparison.OrdinalIgnoreCase);
                    sp.Children.Add(new TextBlock { Text = (ok ? "🟢 " : "🔴 ") + "[" + cls + "]  " + name + "  —  " + st, Foreground = ok ? Brush("#D7E2FF") : Brush("#FCA5A5"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap });
                }
            }
        }
        catch (Exception ex) { sp.Children.Add(new TextBlock { Text = "Device scan failed: " + ex.Message, Foreground = Brush("#FCA5A5") }); }
        ContentPanel.Children.Add(sp);
    }

    // ===================== task manager =====================
    private void ShowTaskManager()
    {
        SetPage("Task Manager", "Running processes — memory usage and end task");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "📊  Task Manager", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Top processes by memory. Ending system processes can destabilise Windows — use carefully.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("🔄 Refresh", (_, _) => ShowTaskManager(), "#2563EB"));
        sp.Children.Add(row);

        try
        {
            var procs = Process.GetProcesses().Select(p => { long mem = 0; string nm = ""; try { mem = p.WorkingSet64; nm = p.ProcessName; } catch { } return new { p, mem, nm }; })
                .Where(x => !string.IsNullOrEmpty(x.nm)).OrderByDescending(x => x.mem).Take(40).ToList();
            foreach (var x in procs)
            {
                var pid = x.p.Id; var nm = x.nm; var mem = x.mem;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                line.Children.Add(new TextBlock { Text = nm, Foreground = Brush("#EEF2FF"), FontSize = 13.5, Width = 240, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new TextBlock { Text = "PID " + pid, Foreground = Brush("#9AA6D4"), FontSize = 13, Width = 110, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new TextBlock { Text = FmtBytes(mem), Foreground = Brush("#67E8F9"), FontSize = 13, Width = 110, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(ActionButton("End Task", (_, _) =>
                {
                    if (MessageBox.Show("End process " + nm + " (PID " + pid + ")?", "Task Manager", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    try { Process.GetProcessById(pid).Kill(); Notify("Task Manager", "Ended " + nm + ".", "📊", GoSound.Notify); }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "Task Manager"); }
                    ShowTaskManager();
                }, "#DC2626"));
                sp.Children.Add(line);
            }
        }
        catch (Exception ex) { sp.Children.Add(new TextBlock { Text = "Process list failed: " + ex.Message, Foreground = Brush("#FCA5A5") }); }
        ContentPanel.Children.Add(sp);
    }

    // ===================== GoOS health =====================
    private void ShowGoOSHealth()
    {
        SetPage("GoOS Health", "Console health, memory, storage and system status");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "❤  GoOS Health", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Status of your portable GoOS console and this PC.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14) });

        string cpu = Sys.PowerShell("(Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average", 10000).Trim();
        long totalRam = 0, freeRam = 0, diskTotal = 0, diskFree = 0;
        try { var raw = Sys.PowerShell("$o=Get-CimInstance Win32_OperatingSystem; [string]$o.TotalVisibleMemorySize + '|' + [string]$o.FreePhysicalMemory", 10000).Trim(); var parts = raw.Split('|'); if (parts.Length == 2) { totalRam = long.Parse(parts[0]) * 1024; freeRam = long.Parse(parts[1]) * 1024; } } catch { }
        try { var rootDrive = Path.GetPathRoot(_root); if (!string.IsNullOrEmpty(rootDrive)) { var di = new DriveInfo(rootDrive); diskTotal = di.TotalSize; diskFree = di.AvailableFreeSpace; } } catch { }
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        long dataSize = DirBytes(_dataDir), gamesSize = DirBytes(Path.Combine(_root, "games"));

        void Line(string t, string color = "#D7E2FF") => sp.Children.Add(new TextBlock { Text = t, Foreground = Brush(color), FontSize = 15, Margin = new Thickness(0, 3, 0, 3), TextWrapping = TextWrapping.Wrap });
        Line("GoOS version: " + AppVersion + "  •  " + RuntimeInformation.OSDescription);
        Line("CPU load: " + (string.IsNullOrWhiteSpace(cpu) ? "n/a" : cpu + "%"), "#67E8F9");
        Line("Memory: " + FmtBytes(totalRam - freeRam) + " used of " + FmtBytes(totalRam) + " (" + (totalRam > 0 ? ((totalRam - freeRam) * 100 / totalRam) + "%" : "n/a") + ")", "#67E8F9");
        Line("Storage: " + FmtBytes(diskTotal - diskFree) + " used of " + FmtBytes(diskTotal) + " (" + (diskTotal > 0 ? ((diskTotal - diskFree) * 100 / diskTotal) + "%" : "n/a") + ")", "#67E8F9");
        Line("GoOS data: " + FmtBytes(dataSize) + "  •  Games: " + FmtBytes(gamesSize) + "  •  CloudSoft: " + FmtBytes(DirBytes(CloudSoftFolderPath())));
        Line("Uptime: " + (int)uptime.TotalHours + "h " + uptime.Minutes + "m  •  AntiSoft: " + (string.IsNullOrWhiteSpace(_extras.AntiSoftLastScan) ? "not scanned" : "last scan " + _extras.AntiSoftLastScan), "#A7F3D0");

        var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(ActionButton("🔄 Refresh", (_, _) => ShowGoOSHealth(), "#2563EB"));
        row.Children.Add(ActionButton("🧹 Clean Up for Space", (_, _) => ShowStorageCleanup(), "#16A34A"));
        row.Children.Add(ActionButton("🛡 Run AntiSoft Scan", (_, _) => ShowAntiSoft(), "#0EA5E9"));
        row.Children.Add(ActionButton("🖥 Device Manager", (_, _) => ShowDeviceManager(), "#5566F0"));
        row.Children.Add(ActionButton("📊 Task Manager", (_, _) => ShowTaskManager(), "#5566F0"));
        sp.Children.Add(row);
        ContentPanel.Children.Add(sp);
    }

    // ===================== command prompt =====================
    private string _cmdCwd = "";

    private void ShowCommandPrompt()
    {
        SetPage("Command Prompt", "GoOS Command Prompt — run Windows commands");
        if (string.IsNullOrWhiteSpace(_cmdCwd)) _cmdCwd = _root;
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "⌨  Command Prompt", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Working folder: " + _cmdCwd, Foreground = Brush("#9AA6D4"), FontSize = 13, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap });
        var output = new TextBox { AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 360, FontFamily = new FontFamily("Consolas"), FontSize = 13, Background = Brush("#080D20"), Foreground = Brush("#D7E2FF"), BorderBrush = Brush("#334175"), Padding = new Thickness(8), Text = "GoOS Command Prompt — type a command and press Enter.\n" };
        var input = new TextBox { Height = 38, FontFamily = new FontFamily("Consolas"), FontSize = 14, Background = Brush("#0E1630"), Foreground = Brush("#EEF2FF"), BorderBrush = Brush("#334175"), Margin = new Thickness(0, 8, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        async Task RunAsync()
        {
            var cmd = (input.Text ?? "").Trim();
            if (cmd.Length == 0) return;
            input.Text = "";
            output.AppendText("\n> " + cmd + "\n");
            if (cmd.Equals("cls", StringComparison.OrdinalIgnoreCase) || cmd.Equals("clear", StringComparison.OrdinalIgnoreCase)) { output.Text = "GoOS Command Prompt\n"; return; }
            if (cmd.StartsWith("cd ", StringComparison.OrdinalIgnoreCase) || cmd.Equals("cd", StringComparison.OrdinalIgnoreCase))
            {
                var target = cmd.Length > 2 ? cmd.Substring(3).Trim().Trim('"') : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                try { var full = Path.GetFullPath(Path.Combine(_cmdCwd, target)); if (Directory.Exists(full)) _cmdCwd = full; else output.AppendText("Directory not found: " + target + "\n"); } catch (Exception ex) { output.AppendText(ex.Message + "\n"); }
                return;
            }
            try
            {
                var res = await Task.Run(() =>
                {
                    var psi = new ProcessStartInfo("cmd.exe", "/c " + cmd) { WorkingDirectory = _cmdCwd, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                    using var p = Process.Start(psi);
                    if (p == null) return "";
                    var o = p.StandardOutput.ReadToEnd(); var e = p.StandardError.ReadToEnd(); p.WaitForExit(20000);
                    return o + (string.IsNullOrEmpty(e) ? "" : "\n" + e);
                });
                output.AppendText(res + "\n"); output.ScrollToEnd();
            }
            catch (Exception ex) { output.AppendText("Error: " + ex.Message + "\n"); }
        }
        input.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await RunAsync(); } };
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(ActionButton("▶ Run", async (_, _) => await RunAsync(), "#2563EB"));
        row.Children.Add(ActionButton("Clear", (_, _) => { output.Text = "GoOS Command Prompt\n"; }));
        row.Children.Add(ActionButton("📂 Go to GoOS root", (_, _) => { _cmdCwd = _root; ShowCommandPrompt(); }));
        row.Children.Add(ActionButton("👤 Go to User folder", (_, _) => { _cmdCwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); ShowCommandPrompt(); }));
        sp.Children.Add(output);
        sp.Children.Add(input);
        sp.Children.Add(row);
        ContentPanel.Children.Add(sp);
    }

    // ===================== AntiSoft anti-virus =====================
    private class AntiThreat { public string Path { get; set; } = ""; public string Reason { get; set; } = ""; }
    private readonly List<AntiThreat> _antiThreats = new();

    private void ShowAntiSoft()
    {
        SetPage("AntiSoft", "AntiSoft anti-virus — protects GoOS from spyware and viruses");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "🛡  AntiSoft", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Anti-virus by GoSo Softwares — detects spyware, viruses, keyloggers and malicious files in your GoOS folders.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Status: " + (_antiThreats.Count == 0 ? "Protected — no threats found" : _antiThreats.Count + " threat(s) detected") + "  •  Last scan: " + (string.IsNullOrWhiteSpace(_extras.AntiSoftLastScan) ? "Never" : _extras.AntiSoftLastScan), Foreground = _antiThreats.Count == 0 ? Brush("#A7F3D0") : Brush("#FCA5A5"), FontSize = 15, Margin = new Thickness(0, 0, 0, 10) });

        var threatsPanel = new StackPanel();
        void RenderThreats()
        {
            threatsPanel.Children.Clear();
            foreach (var t in _antiThreats)
            {
                var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                r.Children.Add(new TextBlock { Text = "⚠ " + t.Path + "  —  " + t.Reason, Foreground = Brush("#FCA5A5"), FontSize = 13, Width = 700, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                threatsPanel.Children.Add(r);
            }
        }
        RenderThreats();

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton("🔍 Scan Now", (_, _) =>
        {
            _antiThreats.Clear();
            var scanRoots = new List<string> { _dataDir, Path.Combine(_root, "games"), _root };
            try { var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); if (Directory.Exists(dl)) scanRoots.Add(dl); } catch { }
            int scanned = 0;
            var eicar = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR";
            var badNames = new[] { "spyware", "keylog", "trojan", "stealer", "ratclient", "cryptominer", "malware", "virus" };
            var badExt = new[] { ".pdf.exe", ".jpg.exe", ".png.exe", ".doc.exe", ".docx.exe", ".xls.exe", ".scr", ".pif" };
            foreach (var root in scanRoots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories); } catch { continue; }
                foreach (var f in files)
                {
                    if (++scanned > 6000) break;
                    var name = Path.GetFileName(f).ToLowerInvariant();
                    var reason = "";
                    if (badNames.Any(x => name.Contains(x))) reason = "Suspicious name";
                    else if (badExt.Any(x => name.EndsWith(x))) reason = "Suspicious double extension";
                    if (reason == "")
                    {
                        try
                        {
                            var fi = new FileInfo(f);
                            if (fi.Length > 0 && fi.Length < 500000)
                            {
                                var head = new byte[256];
                                using var fs = File.OpenRead(f);
                                var n = fs.Read(head, 0, head.Length);
                                var txt = Encoding.ASCII.GetString(head, 0, n);
                                if (txt.StartsWith(eicar, StringComparison.Ordinal)) { reason = "EICAR test virus signature"; }
                            }
                        }
                        catch { }
                    }
                    if (reason != "") _antiThreats.Add(new AntiThreat { Path = f, Reason = reason });
                }
            }
            _extras.AntiSoftLastScan = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            SaveExtras();
            Notify("AntiSoft", "Scan complete — " + scanned + " files checked, " + _antiThreats.Count + " threat(s).", "🛡", GoSound.Notify);
            ShowAntiSoft();
        }, "#2563EB"));
        row.Children.Add(ActionButton("🧹 Quarantine Threats", (_, _) =>
        {
            if (_antiThreats.Count == 0) { MessageBox.Show("No threats to quarantine.", "AntiSoft"); return; }
            var qdir = Path.Combine(_dataDir, "AntiSoft", "quarantine");
            try { Directory.CreateDirectory(qdir); } catch { }
            int moved = 0;
            foreach (var t in _antiThreats.ToList())
            {
                try { var dest = Path.Combine(qdir, Path.GetFileName(t.Path) + "." + DateTime.Now.Ticks + ".quarantined"); File.Move(t.Path, dest); moved++; }
                catch { }
            }
            _antiThreats.Clear();
            Notify("AntiSoft", "Quarantined " + moved + " threat(s) to AntiSoft quarantine.", "🛡", GoSound.Notify);
            ShowAntiSoft();
        }, "#DC2626"));
        row.Children.Add(ActionButton("📂 Open Quarantine", (_, _) => { var q = Path.Combine(_dataDir, "AntiSoft", "quarantine"); Directory.CreateDirectory(q); OpenFolder(q); }));
        row.Children.Add(ActionButton("🔄 Refresh", (_, _) => ShowAntiSoft()));
        sp.Children.Add(row);
        sp.Children.Add(threatsPanel);
        ContentPanel.Children.Add(sp);
    }

    // ===================== GoSo Store community API =====================
    private async void ShowGoSoStoreCommunity()
    {
        SetPage("GoSo Store Community", "Apps and games submitted by developers to the GoSo Store API");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "🌐  GoSo Store Community", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Developers can push their apps and games to GoSo Store via the website. Approved submissions appear here.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton("🔄 Refresh", (_, _) => ShowGoSoStoreCommunity(), "#2563EB"));
        row.Children.Add(ActionButton("📤 Submit App/Game on Website", (_, _) => Sys.Open("https://goso-softweres-real.github.io/goos-website/#submit"), "#7C3AED"));
        sp.Children.Add(row);
        var listPanel = new StackPanel();
        listPanel.Children.Add(new TextBlock { Text = "Loading community items...", Foreground = Brush("#9AA6D4") });
        sp.Children.Add(listPanel);
        ContentPanel.Children.Add(sp);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var json = await http.GetStringAsync("https://goso-pay.goso-pay.workers.dev/store/list");
            using var doc = JsonDocument.Parse(json);
            listPanel.Children.Clear();
            if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array && items.GetArrayLength() > 0)
            {
                foreach (var it in items.EnumerateArray())
                {
                    string name = it.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    string desc = it.TryGetProperty("description", out var d) ? (d.GetString() ?? "") : "";
                    string type = it.TryGetProperty("type", out var t) ? (t.GetString() ?? "") : "";
                    string author = it.TryGetProperty("author", out var a) ? (a.GetString() ?? "") : "";
                    string url = it.TryGetProperty("url", out var u) ? (u.GetString() ?? "") : "";
                    var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 4, 0, 4), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
                    var cs = new StackPanel();
                    cs.Children.Add(new TextBlock { Text = (type == "app" ? "📱 " : "🎮 ") + name + "  —  by " + author, Foreground = Brush("#EEF2FF"), FontSize = 16, FontWeight = FontWeights.SemiBold });
                    cs.Children.Add(new TextBlock { Text = desc, Foreground = Brush("#B4C0F0"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) });
                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        var ucopy = url;
                        cs.Children.Add(ActionButton("⬇ Open / Install page", (_, _) => Sys.Open(ucopy), "#2563EB"));
                    }
                    card.Child = cs; listPanel.Children.Add(card);
                }
            }
            else listPanel.Children.Add(new TextBlock { Text = "No community submissions yet. Be the first to submit an app/game from the website!", Foreground = Brush("#9AA6D4") });
        }
        catch (Exception ex) { listPanel.Children.Clear(); listPanel.Children.Add(new TextBlock { Text = "Could not load GoSo Store API: " + ex.Message, Foreground = Brush("#FCA5A5"), TextWrapping = TextWrapping.Wrap }); }
    }
}
