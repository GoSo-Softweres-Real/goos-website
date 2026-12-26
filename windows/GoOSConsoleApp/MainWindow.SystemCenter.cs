using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    private void ShowSystemCenter()
    {
        SetPage("GoOS 1 System Center", "Unified 26G03 baseline - Family, Parental, Updates, Recovery, Safe Mode, Task Manager, Startup, Drivers, Developer, VMs, Remote Desktop, Restore, Diagnostics, OEM");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "GoOS 1 System Center", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "GoOS 1 Trademark - GoSo Softwere's Inc. - Build 26G03. All unified features in one place.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });
        var grid = TileGrid();
        grid.Children.Add(Tile("Family Settings", "Family group, roles, shared Store/Pay rule", "#34D399", ShowFamilySettings));
        grid.Children.Add(Tile("Parental Controls", "PIN, age limit, screen time, purchase lock", "#F59E0B", ShowParentalControlsPage));
        grid.Children.Add(Tile("Updates & Recovery", "Software update, Safe mode, Recovery mode", "#2563EB", ShowUpdatesRecoveryPage));
        grid.Children.Add(Tile("Task Manager", "Processes, memory, end task", "#DC2626", ShowTaskManager));
        grid.Children.Add(Tile("Startup Apps", "Manage apps/services started with GoOS", "#7C3AED", ShowStartupAppsManager));
        grid.Children.Add(Tile("Drivers & Devices", "Device and driver inventory", "#0EA5E9", ShowDeviceManager));
        grid.Children.Add(Tile("Developer Mode", "Logs, Dev Kit, local sideload toggle", "#334155", ShowDeveloperModePage));
        grid.Children.Add(Tile("Virtual Machines", "VM launcher and remote VM viewer", "#8B5CF6", ShowVirtualMachinesPage));
        grid.Children.Add(Tile("Remote Desktop", "Connect to a remote PC/VM", "#0284C7", ShowRemoteDesktop));
        grid.Children.Add(Tile("System Restore", "Backup and restore GoOS data", "#16A34A", ShowSystemRestorePage));
        grid.Children.Add(Tile("Diagnostics", "Device info, network, storage, logs", "#64748B", ShowDiagnosticsPage));
        grid.Children.Add(Tile("OEM Customization", "Brand, defaults, SKU, support URL", "#EC4899", ShowOemCustomizationPage));
        sp.Children.Add(grid);

        var themeRow = new WrapPanel { Margin = new Thickness(0, 14, 0, 6) };
        themeRow.Children.Add(new TextBlock { Text = "GoOS 1 Themes: ", Foreground = Brush("#B4C0F0"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        foreach (var theme in new[] { "Light Blue", "Dark Blue", "Light Purple", "Dark Purple", "GoOS Wave" })
        {
            var t = theme;
            themeRow.Children.Add(ActionButton(t, (_, _) => { _extras.WallpaperName = t; SaveExtras(); ApplyWallpaper(); Notify("Theme", t + " applied.", "OK"); ShowSystemCenter(); }, _extras.WallpaperName == t ? "#2563EB" : null));
        }
        sp.Children.Add(themeRow);

        var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        links.Children.Add(ActionButton("GoOS Hub", (_, _) => OpenUrl("https://goso-softweres-real.github.io/goos-website/hub/"), "#5566F0"));
        links.Children.Add(ActionButton("GoSo Store", (_, _) => ShowGoSoStore(true), "#5566F0"));
        links.Children.Add(ActionButton("GoSo Pay", (_, _) => ShowGoSoPay(), "#16A34A"));
        links.Children.Add(ActionButton("Support Center", (_, _) => OpenUrl("https://goso-softweres-real.github.io/goos-website/release-support-center.html"), "#0EA5E9"));
        links.Children.Add(ActionButton("About / Device", (_, _) => ShowSettings(), "#64748B"));
        sp.Children.Add(links);
        ContentPanel.Children.Add(sp);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static string SimpleHash(string value)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? ""));
        return Convert.ToHexString(bytes).Substring(0, 16);
    }

    public class ParentalPolicy
    {
        public bool Enabled { get; set; } = true;
        public string ParentPinHash { get; set; } = "";
        public string AgeRating { get; set; } = "E";
        public int ScreenMinutes { get; set; } = 0;
        public bool PinForPurchase { get; set; } = true;
        public bool BlockUnknown { get; set; } = false;
        public bool AllowPlayForge { get; set; } = true;
    }

    private void ShowParentalControlsPage()
    {
        SetPage("Parental Controls", "GoOS 1 Parental controls - PIN, age ratings, screen time and purchase protection");
        var policy = LoadJson(Path.Combine(_dataDir, "parental.json"), new ParentalPolicy()) ?? new ParentalPolicy();
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "Parental Controls", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Local policy saved on this GoOS device. Parental controls are enforced in GoOS store/redeem/purchase flows.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) });

        sp.Children.Add(new TextBlock { Text = "Parent PIN (leave empty to keep current)", Foreground = Brush("#B4C0F0") });
        var pinBox = new PasswordBox { Width = 300, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        sp.Children.Add(pinBox);

        sp.Children.Add(new TextBlock { Text = "Age rating limit: " + policy.AgeRating, Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 6, 0, 4) });
        var ageRow = new WrapPanel();
        foreach (var a in new[] { "E", "T", "M" })
        {
            var age = a;
            ageRow.Children.Add(ActionButton(age, (_, _) => { policy.AgeRating = age; SaveJson(Path.Combine(_dataDir, "parental.json"), policy); ShowParentalControlsPage(); }, policy.AgeRating == age ? "#2563EB" : null));
        }
        sp.Children.Add(ageRow);

        var limitRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        limitRow.Children.Add(new TextBlock { Text = "Daily screen time (minutes, 0 = off): ", Foreground = Brush("#B4C0F0"), VerticalAlignment = VerticalAlignment.Center });
        var timeBox = new TextBox { Text = policy.ScreenMinutes.ToString(), Width = 90, Height = 32, Margin = new Thickness(6, 0, 6, 0) };
        WireTextBox(timeBox);
        limitRow.Children.Add(timeBox);
        limitRow.Children.Add(ActionButton("Save limit", (_, _) => { if (int.TryParse(timeBox.Text.Trim(), out var m) && m >= 0) { policy.ScreenMinutes = m; SaveJson(Path.Combine(_dataDir, "parental.json"), policy); Notify("Parental", "Screen time limit saved.", "OK"); } }, "#16A34A"));
        sp.Children.Add(limitRow);

        void Toggle(string label, bool current, Action<bool> set)
        {
            sp.Children.Add(ActionButton(label + ": " + (current ? "ON" : "OFF"), (_, _) => { set(!current); SaveJson(Path.Combine(_dataDir, "parental.json"), policy); ShowParentalControlsPage(); }, current ? "#16A34A" : "#64748B"));
        }
        Toggle("Parental controls enabled", policy.Enabled, v => policy.Enabled = v);
        Toggle("Require PIN for A$5.60 AUD OS redeem/purchase", policy.PinForPurchase, v => policy.PinForPurchase = v);
        Toggle("Block unknown web/store categories", policy.BlockUnknown, v => policy.BlockUnknown = v);
        Toggle("Allow PlayForge", policy.AllowPlayForge, v => policy.AllowPlayForge = v);

        var save = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        save.Children.Add(ActionButton("Save PIN", (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(pinBox.Password)) { policy.ParentPinHash = SimpleHash(pinBox.Password); SaveJson(Path.Combine(_dataDir, "parental.json"), policy); pinBox.Password = ""; Notify("Parental", "Parent PIN saved (hashed locally).", "OK"); }
            else Notify("Parental", "PIN not changed.", "INFO");
            ShowParentalControlsPage();
        }, "#5566F0"));
        save.Children.Add(ActionButton("Reset Parental policy", (_, _) => { if (MessageBox.Show("Reset parental controls to defaults?", "Parental Controls", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { SaveJson(Path.Combine(_dataDir, "parental.json"), new ParentalPolicy()); ShowParentalControlsPage(); } }, "#DC2626"));
        sp.Children.Add(save);
        ContentPanel.Children.Add(sp);
    }

    private void ShowUpdatesRecoveryPage()
    {
        SetPage("Updates & Recovery", "System updates, Recovery mode and Safe mode");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 950, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "System Updates / Recovery / Safe Mode", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "GoOS build " + GoOsVersion + " - signed update flow uses Software Update; Safe mode starts GoOS with defaults and startup apps disabled.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
        bool safe = File.Exists(Path.Combine(_dataDir, "safemode.flag"));
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Software Update", (_, _) => ShowSoftwareUpdate(), "#5566F0"));
        row.Children.Add(ActionButton(safe ? "Exit Safe Mode" : "Enter Safe Mode (GoOS scope)", (_, _) =>
        {
            var flag = Path.Combine(_dataDir, "safemode.flag");
            if (File.Exists(flag)) File.Delete(flag); else File.WriteAllText(flag, DateTime.Now.ToString("o"));
            Notify("Safe Mode", File.Exists(flag) ? "Safe mode enabled: defaults + startup apps disabled." : "Safe mode disabled.", "OK");
            ShowUpdatesRecoveryPage();
        }, safe ? "#F59E0B" : "#7C3AED"));
        row.Children.Add(ActionButton("Recovery: repair/reset GoOS settings", (_, _) =>
        {
            if (MessageBox.Show("Recovery mode: reset GoOS settings (keeps library/account data)?", "Recovery Mode", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try { SaveJson(_settingsFile, new AppSettings()); _settings = new AppSettings(); SaveSettings(); Notify("Recovery", "GoOS settings reset to defaults.", "OK"); } catch (Exception ex) { MessageBox.Show(ex.Message, "Recovery"); }
            ShowUpdatesRecoveryPage();
        }, "#DC2626"));
        row.Children.Add(ActionButton("System Restore", (_, _) => ShowSystemRestorePage(), "#16A34A"));
        sp.Children.Add(row);
        var info = new TextBlock { Text = "ISO format: boot-menu Recovery mode, Safe mode and snapshots. EXE/APK: GoOS-scope recovery/safe mode and local backup/restore. Startup apps are skipped while Safe mode is on.", Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        sp.Children.Add(info);
        ContentPanel.Children.Add(sp);
    }

    public class StartupPrefs
    {
        public bool HubOnLaunch { get; set; } = false;
        public bool PlayForgePrompt { get; set; } = true;
        public bool AutoWatch { get; set; } = true;
        public bool UpdateOnLaunch { get; set; } = true;
    }

    private void ShowStartupAppsManager()
    {
        SetPage("Startup Apps", "Manage GoOS startup apps and services");
        var prefs = LoadJson(Path.Combine(_dataDir, "startup.json"), new StartupPrefs()) ?? new StartupPrefs();
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "Startup App Management", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Safe mode skips all startup items. Changes saved locally.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 12) });
        void Toggle(string label, bool val, Action<bool> set)
        {
            sp.Children.Add(ActionButton(label + ": " + (val ? "ON" : "OFF"), (_, _) => { set(!val); SaveJson(Path.Combine(_dataDir, "startup.json"), prefs); ShowStartupAppsManager(); }, val ? "#16A34A" : "#64748B"));
        }
        Toggle("Open GoOS Hub on launch", prefs.HubOnLaunch, v => prefs.HubOnLaunch = v);
        Toggle("PlayForge first-run prompt", prefs.PlayForgePrompt, v => prefs.PlayForgePrompt = v);
        Toggle("AutoWatch / companion services on launch", prefs.AutoWatch, v => prefs.AutoWatch = v);
        Toggle("Check updates on launch", prefs.UpdateOnLaunch, v => { prefs.UpdateOnLaunch = v; _settings.AutoUpdateCheck = v; SaveSettings(); });
        ContentPanel.Children.Add(sp);
    }

    public class DeveloperPrefs
    {
        public bool Enabled { get; set; } = false;
        public bool VerboseLogs { get; set; } = false;
        public bool LocalSideload { get; set; } = false;
        public string TestApi { get; set; } = "https://goso-pay.goso-pay.workers.dev";
    }

    private void ShowDeveloperModePage()
    {
        SetPage("Developer Mode", "Developer mode, logs and local testing");
        var prefs = LoadJson(Path.Combine(_dataDir, "devmode.json"), new DeveloperPrefs()) ?? new DeveloperPrefs();
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "Developer Mode", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "No secrets embedded. Test endpoint is non-secret configuration only.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 12) });
        void Toggle(string label, bool val, Action<bool> set)
        {
            sp.Children.Add(ActionButton(label + ": " + (val ? "ON" : "OFF"), (_, _) => { set(!val); SaveJson(Path.Combine(_dataDir, "devmode.json"), prefs); ShowDeveloperModePage(); }, val ? "#16A34A" : "#64748B"));
        }
        Toggle("Developer mode", prefs.Enabled, v => prefs.Enabled = v);
        Toggle("Verbose debug logging", prefs.VerboseLogs, v => prefs.VerboseLogs = v);
        Toggle("Allow user-confirmed local package sideload", prefs.LocalSideload, v => prefs.LocalSideload = v);
        sp.Children.Add(new TextBlock { Text = "Test API endpoint (non-secret)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 10, 0, 4) });
        var apiBox = new TextBox { Text = prefs.TestApi, Width = 620, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
        WireTextBox(apiBox);
        sp.Children.Add(apiBox);
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(ActionButton("Save", (_, _) => { prefs.TestApi = apiBox.Text.Trim(); SaveJson(Path.Combine(_dataDir, "devmode.json"), prefs); Notify("Developer", "Developer settings saved.", "OK"); }, "#5566F0"));
        row.Children.Add(ActionButton("Open GoOS Dev Kit", (_, _) => ShowDevKit(), "#7C3AED"));
        row.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir), "#64748B"));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock { Text = "Data folder: " + _dataDir, Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap });
        ContentPanel.Children.Add(sp);
    }

    private void ShowVirtualMachinesPage()
    {
        SetPage("Virtual Machines", "VM launcher and remote VM viewer");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 950, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "Virtual Machines", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Windows/ISO: detect Hyper-V, VirtualBox, WSL and QEMU. APK: remote/cloud VM viewer only.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
        var vmAddrFile = Path.Combine(_dataDir, "vm.txt");
        var vmBox = new TextBox { Text = File.Exists(vmAddrFile) ? File.ReadAllText(vmAddrFile) : "", Width = 620, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
        WireTextBox(vmBox);
        sp.Children.Add(new TextBlock { Text = "VM / Remote VM address (host:port or https URL)", Foreground = Brush("#B4C0F0") });
        sp.Children.Add(vmBox);
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(ActionButton("Save", (_, _) => { File.WriteAllText(vmAddrFile, vmBox.Text.Trim()); Notify("VMs", "VM address saved.", "OK"); }, "#5566F0"));
        row.Children.Add(ActionButton("Open VM / Remote VM", (_, _) =>
        {
            var addr = vmBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(addr)) { MessageBox.Show("Enter a VM or remote VM address.", "Virtual Machines"); return; }
            File.WriteAllText(vmAddrFile, addr);
            if (addr.StartsWith("http", StringComparison.OrdinalIgnoreCase)) { OpenUrl(addr); return; }
            try { Process.Start(new ProcessStartInfo("vmconnect.exe", "localhost " + addr) { UseShellExecute = true }); }
            catch { MessageBox.Show("No local VM connector for '" + addr + "'. Use a remote URL or Hyper-V vmconnect.", "Virtual Machines"); }
        }, "#8B5CF6"));
        row.Children.Add(ActionButton("Detect VM capability", (_, _) =>
        {
            var found = new List<string>();
            foreach (var exe in new[] { "vmconnect.exe", "VBoxManage.exe", "wsl.exe", "qemu-system-x86_64.exe" })
            {
                try { var o = Sys.PowerShell("(Get-Command '" + exe + "' -ErrorAction SilentlyContinue).Source", 5000); if (!string.IsNullOrWhiteSpace(o)) found.Add(exe + ": " + o.Trim()); } catch { }
            }
            MessageBox.Show(found.Count > 0 ? string.Join("\n", found) : "No local VM host tools detected. Use remote/cloud VM viewer URL.", "Virtual Machines");
        }, "#0EA5E9"));
        sp.Children.Add(row);
        ContentPanel.Children.Add(sp);
    }

    private void ShowSystemRestorePage()
    {
        SetPage("System Restore", "Backup and restore GoOS local data");
        var backupDir = Path.Combine(_root, "backup", "system-restore");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 950, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "System Restore", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Local GoOS data folder: " + _dataDir + "\nBackup folder: " + backupDir, Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Create restore point", (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(backupDir);
                int n = 0;
                foreach (var f in Directory.GetFiles(_dataDir)) { File.Copy(f, Path.Combine(backupDir, Path.GetFileName(f)), true); n++; }
                File.WriteAllText(Path.Combine(backupDir, "restore-point.txt"), DateTime.Now.ToString("o"));
                Notify("System Restore", "Restore point created (" + n + " files).", "OK");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "System Restore"); }
            ShowSystemRestorePage();
        }, "#16A34A"));
        row.Children.Add(ActionButton("Restore last restore point", (_, _) =>
        {
            if (!Directory.Exists(backupDir)) { MessageBox.Show("No restore point found. Create one first.", "System Restore"); return; }
            if (MessageBox.Show("Restore GoOS data from the last restore point?", "System Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try { int n = 0; foreach (var f in Directory.GetFiles(backupDir)) { if (Path.GetFileName(f) == "restore-point.txt") continue; File.Copy(f, Path.Combine(_dataDir, Path.GetFileName(f)), true); n++; } Notify("System Restore", "Restored " + n + " files. Restart GoOS to apply.", "OK"); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "System Restore"); }
            ShowSystemRestorePage();
        }, "#F59E0B"));
        row.Children.Add(ActionButton("Open data folder", (_, _) => OpenFolder(_dataDir), "#64748B"));
        row.Children.Add(ActionButton("Open backup folder", (_, _) => { Directory.CreateDirectory(backupDir); OpenFolder(backupDir); }, "#64748B"));
        sp.Children.Add(row);
        ContentPanel.Children.Add(sp);
    }

    private void ShowDiagnosticsPage()
    {
        SetPage("Diagnostics", "GoOS diagnostic tools - real device and runtime info");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "Diagnostic Tools", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        var lines = new List<string>();
        try
        {
            lines.Add("GoOS build: " + GoOsVersion + " (26G03)");
            lines.Add("Device: " + Environment.MachineName);
            lines.Add("OS: " + Environment.OSVersion);
            lines.Add("Architecture: " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
            lines.Add("CPU logical processors: " + Environment.ProcessorCount);
            lines.Add("Process memory: " + (Environment.WorkingSet / 1024 / 1024) + " MB");
            lines.Add("Network available: " + NetworkInterface.GetIsNetworkAvailable());
            lines.Add("Mode: " + (File.Exists(Path.Combine(_dataDir, "safemode.flag")) ? "Safe Mode" : "Normal"));
            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady))
                lines.Add("Drive " + d.Name + " free " + (d.AvailableFreeSpace / 1024 / 1024 / 1024) + " GB / total " + (d.TotalSize / 1024 / 1024 / 1024) + " GB");
        }
        catch (Exception ex) { lines.Add("Diagnostics error: " + ex.Message); }
        foreach (var line in lines) sp.Children.Add(new TextBlock { Text = line, Foreground = Brush("#D7E2FF"), FontSize = 13.5, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(ActionButton("Refresh", (_, _) => ShowDiagnosticsPage(), "#2563EB"));
        row.Children.Add(ActionButton("Copy diagnostics", (_, _) => { try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); Notify("Diagnostics", "Diagnostics copied.", "OK"); } catch (Exception ex) { MessageBox.Show(ex.Message, "Diagnostics"); } }, "#5566F0"));
        row.Children.Add(ActionButton("Open logs folder", (_, _) => OpenFolder(_dataDir), "#64748B"));
        row.Children.Add(ActionButton("GoOS Health", (_, _) => ShowGoOSHealth(), "#16A34A"));
        sp.Children.Add(row);
        ContentPanel.Children.Add(sp);
    }

    private void ShowOemCustomizationPage()
    {
        SetPage("OEM Customization", "OEM profile - branding, defaults, SKU, support links (signed profile, no code forks)");
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20), MaxWidth = 950, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(new TextBlock { Text = "OEM Customization", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Set OEM brand, device name and support URL locally. In release builds the OEM profile is signed.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
        sp.Children.Add(new TextBlock { Text = "OEM brand", Foreground = Brush("#B4C0F0") });
        var brandBox = new TextBox { Text = _extras.OemBrand, Width = 500, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        WireTextBox(brandBox);
        sp.Children.Add(brandBox);
        sp.Children.Add(new TextBlock { Text = "Device name", Foreground = Brush("#B4C0F0") });
        var nameBox = new TextBox { Text = _extras.DeviceName, Width = 500, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        WireTextBox(nameBox);
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock { Text = "Update channel", Foreground = Brush("#B4C0F0") });
        var chRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        foreach (var ch in new[] { "Stable", "Beta", "Nightly" })
        {
            var c = ch;
            chRow.Children.Add(ActionButton(c, (_, _) => { _extras.BuildChannel = c; _settings.UpdateChannel = c.ToLowerInvariant(); SaveExtras(); SaveSettings(); ShowOemCustomizationPage(); }, _extras.BuildChannel == c ? "#2563EB" : null));
        }
        sp.Children.Add(chRow);
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(ActionButton("Save OEM profile", (_, _) =>
        {
            _extras.OemBrand = string.IsNullOrWhiteSpace(brandBox.Text) ? "GoSo Softwere's" : brandBox.Text.Trim();
            _extras.DeviceName = string.IsNullOrWhiteSpace(nameBox.Text) ? Environment.MachineName : nameBox.Text.Trim();
            SaveExtras();
            Notify("OEM", "OEM profile saved. Brand: " + _extras.OemBrand, "OK");
            ShowOemCustomizationPage();
        }, "#5566F0"));
        row.Children.Add(ActionButton("Open GoOS Hub", (_, _) => OpenUrl("https://goso-softweres-real.github.io/goos-website/hub/"), "#0EA5E9"));
        row.Children.Add(ActionButton("Support Center", (_, _) => OpenUrl("https://goso-softweres-real.github.io/goos-website/release-support-center.html"), "#16A34A"));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock { Text = "Profile defaults: brand/logo/splash/wallpapers, default theme, preinstalled apps/games, links, SKU/model, feature toggles, legal/about, update channel.", Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
        ContentPanel.Children.Add(sp);
    }
}
