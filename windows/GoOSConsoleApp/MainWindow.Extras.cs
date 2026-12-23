using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    public const string AppVersion = "26G02";
    public const string ProjectCodeName = "Project Go1";

    private string _extrasFile = "";
    private ExtrasState _extras = new();
    private readonly List<WindowTab> _tabs = new();
    private string _activeTabKey = "";
    private string _dragTabKey = "";
    private Point _dragStart;
    private bool _suppressTabClick;
    private bool _gamingMode;
    private bool _volumeSyncing;
    private bool _locked;
    private DispatcherTimer? _lockTimer;
    private DispatcherTimer? _gamingTimer;
    private DispatcherTimer? _bootTimer;
    private DispatcherTimer? _bootStatusTimer;
    private readonly List<(string Title, string Message, string Icon)> _notifHistory = new();
    private int _devicesLoading; // 0 = none, 1 = busy, 2 = loaded
    private List<PrinterInfo> _printers = new();
    private List<UsbDeviceInfo> _usbDevices = new();
    private List<GpuInfo> _gpus = new();
    private List<ProblemDeviceInfo> _problemDevices = new();
    private List<WindowsAppInfo>? _winApps;
    private AndroidSupportInfo? _androidInfo;
    private int _androidLoading;

    private class WindowTab
    {
        public string Key = "";
        public string Title = "";
        public string Icon = "📄";
        public string Group = "";
        public string Target = "";
        public bool Minimized;
        public bool Maximized;
        public Action? Show;
    }

    // ===================== init / persistence =====================
    private void InitExtras()
    {
        _extrasFile = Path.Combine(_dataDir, "extras.json");
        _extras = LoadJson(_extrasFile, new ExtrasState()) ?? new ExtrasState();
        if (_extras.Groups == null) _extras.Groups = new();
        if (_extras.Tabs == null) _extras.Tabs = new();
        if (_extras.WalletHistory == null) _extras.WalletHistory = new();
        if (_extras.OwnedPremium == null) _extras.OwnedPremium = new();
        SoundService.Enabled = _extras.SoundEnabled;

        // Do not restore old tabs on startup (keeps Home clean). Tabs appear when opening apps.
        _extras.Tabs.Clear();
        EnsureGoxAppsInLibrary();

        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            try
            {
                if (e.OriginalSource is DependencyObject d && Window.GetWindow(d) == this)
                    SoundService.Play(GoSound.Click);
            }
            catch { }
        }), true);
    }

    private void SaveExtras()
    {
        try
        {
            _extras.Tabs = _tabs.Select(t => new WindowTabState { Key = t.Key, Title = t.Title, Icon = t.Icon, Group = t.Group, Minimized = t.Minimized, Maximized = t.Maximized, Target = t.Target }).ToList();
            SaveJson(_extrasFile, _extras);
        }
        catch { }
    }

    private void StartupExtras(string? externalFile)
    {
        try
        {
            SoundService.Enabled = _extras.SoundEnabled;
            if (_extras.LastSeenVersion != AppVersion)
            {
                _extras.LastSeenVersion = AppVersion;
                SaveExtras();
                SoundService.Play(GoSound.Startup);
                Dispatcher.BeginInvoke(new Action(() => Notify("Welcome to GoOS " + AppVersion, "GoGaming Mode, window tabs, GoSo Pay, installer assistant, ISO, notifications and more are ready.", "âœ¨", GoSound.Notify)), DispatcherPriority.ApplicationIdle);
            }
            if (!string.IsNullOrWhiteSpace(externalFile)) Dispatcher.BeginInvoke(new Action(() => HandleExternalFile(externalFile)), DispatcherPriority.ApplicationIdle);
            RefreshTabStrip();
        }
        catch { }
    }

    private void PlaySnd(GoSound s) => SoundService.Play(s);

    // ===================== navigation / handlers =====================
    private void ShowGamingMode_Click(object sender, RoutedEventArgs e) => ShowGamingMode();

    private void DesktopIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b) return;
        var tag = (b.Tag?.ToString() ?? "").ToLowerInvariant();
        switch (tag)
        {
            case "goso-store": ShowGoSoStore(true); break;
            case "games": ShowGamesDashboard(); break;
            case "playforge": ShowPlayForge(); break;
            case "youtube": OpenYouTubeApp(); break;
            case "chatgpt": OpenChatGptApp(); break;
            case "settings": ShowSettings(); break;
            case "outlook": OpenOutlookApp(); break;
            case "copilot": OpenCopilotApp(); break;
            case "files": ShowGoSoFileManager(); break;
        }
    }
    private void ShowPlayForge() => ShowFrame("https://goso-softweres-real.github.io/PlayForge/", "PlayForge");
    private void OpenOutlookApp() => ShowFrame("https://outlook.office.com/mail/", "Microsoft Outlook");
    private void OpenCopilotApp() => ShowFrame("https://copilot.microsoft.com/", "Microsoft Copilot");

    private static string DefaultGroupFor(string title)
    {
        var t = (title ?? "").ToLowerInvariant();
        if (t.Contains("chat") || t.Contains("friend") || t.Contains("voice")) return "Social";
        if (t.Contains("game") || t.Contains("store") || t.Contains("library") || t.Contains("apps") || t.Contains("playforge")) return "Games";
        if (t.Contains("settings") || t.Contains("update") || t.Contains("dev") || t.Contains("installer") || t.Contains("data") || t.Contains("device") || t.Contains("notification") || t.Contains("profile") || t.Contains("sign") || t.Contains("account") || t.Contains("pay") || t.Contains("organize")) return "Work";
        return "";
    }

    // ===================== boot splash (GoOS logo, progress and startup sound) =====================
    private void RunBootSplash()
    {
        try
        {
            BootVersionText.Text = "GoOS 1™ Laptop OS " + AppVersion + "  -  GoSo Softwere's Copyright";
            BootStatusText.Text = "Starting GoOS " + AppVersion + "...";
            BootOverlay.Opacity = 1;
            BootOverlay.Visibility = Visibility.Visible;
            if (_extras.SoundEnabled) SoundService.Play(GoSound.Startup);
            BootProgress.Width = 30;
            var grow = new DoubleAnimation(30, 300, TimeSpan.FromMilliseconds(2350)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
            BootProgress.BeginAnimation(FrameworkElement.WidthProperty, grow);
            _bootTimer?.Stop();
            _bootTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2650) };
            _bootTimer.Tick += (_, _) => { _bootTimer?.Stop(); DismissBootSplash(); };
            _bootTimer.Start();
            _bootStatusTimer?.Stop();
            _bootStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _bootStatusTimer.Tick += (_, _) => { _bootStatusTimer?.Stop(); try { BootStatusText.Text = "Loading dashboard, GoSo Store and connectivity..."; } catch { } };
            _bootStatusTimer.Start();
        }
        catch { try { BootOverlay.Visibility = Visibility.Collapsed; } catch { } }
    }

    private bool _bootFlowDone;

    private void DismissBootSplash()
    {
        try
        {
            _bootTimer?.Stop();
            if (BootOverlay.Visibility != Visibility.Visible) { RunStartupAfterBoot(); return; }
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280));
            fade.Completed += (_, _) =>
            {
                try { BootOverlay.Visibility = Visibility.Collapsed; BootOverlay.Opacity = 1; BootOverlay.BeginAnimation(UIElement.OpacityProperty, null); } catch { }
                RunStartupAfterBoot();
            };
            BootOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        catch { try { BootOverlay.Visibility = Visibility.Collapsed; } catch { } RunStartupAfterBoot(); }
    }

    private void RunStartupAfterBoot()
    {
        if (_bootFlowDone) return;
        _bootFlowDone = true;
        try { StartupAfterLoad(); } catch { }
        try { if (_settings.SetupComplete && _settings.AutoUpdateCheck) StartupUpdateCheck(); } catch { }
    }

    private void BootOverlay_Click(object sender, MouseButtonEventArgs e) => DismissBootSplash();

    // ===================== global back / lock guard (controller + keyboard) =====================
    private bool TryGlobalBack()
    {
        if (_locked) { return true; }
        if (_gamingMode) { ExitGamingMode(); return true; }
        if (VolumePopup.Visibility == Visibility.Visible) { VolumePopup.Visibility = Visibility.Collapsed; return true; }
        if (LockOverlay.Visibility == Visibility.Visible) return true;
        return false;
    }

    // ===================== notifications =====================
    private void Notify(string title, string message, string icon = "🔔", GoSound? sound = GoSound.Notify)
    {
        try
        {
            if (sound.HasValue) SoundService.Play(sound.Value);
            _notifHistory.Insert(0, (title, message, icon));
            while (_notifHistory.Count > 40) _notifHistory.RemoveAt(_notifHistory.Count - 1);
            while (NotifyPanel.Children.Count >= 4) NotifyPanel.Children.RemoveAt(NotifyPanel.Children.Count - 1);

            var card = new Border
            {
                Width = 360, Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 14, 10),
                Background = Brush("#F2121B3C"), BorderBrush = Brush("#66FFFFFF"), BorderThickness = new Thickness(1), Opacity = 0,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.35, Color = (Color)ColorConverter.ConvertFromString("#0B1230") }
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icBox = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#38BDF8"), (Color)ColorConverter.ConvertFromString("#7C3AED"), 45), VerticalAlignment = VerticalAlignment.Center };
            icBox.Child = new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(icBox);
            var sp = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = message, Foreground = Brush("#C7D2FE"), FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 46, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            card.Child = g;
            NotifyPanel.Children.Insert(0, card);

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
            card.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                var fadeOut = new DoubleAnimation(card.Opacity, 0, TimeSpan.FromMilliseconds(350));
                fadeOut.Completed += (_, _) => { try { NotifyPanel.Children.Remove(card); } catch { } };
                card.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            };
            timer.Start();
        }
        catch { }
    }

    private void Bell_Click(object sender, RoutedEventArgs e) => ShowNotifications();

    private void ShowNotifications()
    {
        SetPage("Notifications", "GoOS notification centre - alerts from Wi-Fi, Bluetooth, battery, store and updates");
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("🔔 Test Notification", (_, _) => Notify("GoOS notifications", "This is a test notification from GoOS " + AppVersion + ".", "ðŸ””"), "#5566F0"));
        row.Children.Add(ActionButton("ðŸ”Š Test Sound", (_, _) => SoundService.Play(GoSound.Notify), "#7C3AED"));
        row.Children.Add(ActionButton("ðŸ§¹ Clear History", (_, _) => { _notifHistory.Clear(); ShowNotifications(); }));
        ContentPanel.Children.Add(row);
        if (_notifHistory.Count == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "No notifications yet.", Foreground = Brush("#9AA6D4"), FontSize = 14 });
        foreach (var n in _notifHistory.Take(30))
        {
            var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = n.Icon + "  " + n.Title, Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = n.Message, Foreground = Brush("#B4C0F0"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            card.Child = sp;
            ContentPanel.Children.Add(card);
        }
    }

    // ===================== window tabs (drag, groups, − □ ×) =====================
    private WindowTab? TabByKey(string key) => _tabs.FirstOrDefault(t => t.Key == key);
    private WindowTab? CurrentTab() => string.IsNullOrEmpty(_activeTabKey) ? null : TabByKey(_activeTabKey);

    private void OnPageShown(string title)
    {
        try
        {
            if (_gamingMode) return;
            if (title != "Wi-Fi & Bluetooth") _connectivityPageLoaded = false;
            if (title == "Home" || title == "Search")
            {
                _activeTabKey = "";
                RefreshTabStrip();
                ApplyTabWindowState();
                return;
            }
            var active = CurrentTab();
            if (active != null && !FrameHost.IsVisible && active.Title == title) { RefreshTabStrip(); return; }
            RegisterTab("page:" + title, title, IconForApp(title), () => OpenPageByTitle(title), target: title);
        }
        catch { }
    }

    private void RegisterTab(string key, string title, string icon, Action show, string target = "", string? group = null)
    {
        var t = TabByKey(key);
        if (t == null)
        {
            t = new WindowTab { Key = key, Title = title, Icon = icon, Target = target, Group = group ?? DefaultGroupFor(title) };
            _tabs.Add(t);
        }
        else
        {
            t.Title = title; t.Icon = string.IsNullOrEmpty(icon) ? t.Icon : icon; t.Target = target;
            if (group != null) t.Group = group;
            t.Show = show;
        }
        t.Minimized = false;
        _activeTabKey = key;
        // if the same tab was already the active and is already shown, keep its window state
        SaveExtras();
        RefreshTabStrip();
        ApplyTabWindowState();
    }

    private void OpenPageByTitle(string title)
    {
        try
        {
            switch (title)
            {
                case "Home": ShowHome(); break;
                case "Pins": ShowPins(); break;
                case "Games": ShowGamesDashboard(); break;
                case "Library": ShowLibrary(); break;
                case "Store": ShowStore(); break;
                case "GoSo Store": ShowGoSoStore(true); break;
                case "GoSo Store - Classic": ShowStore(); break;
                case "Apps": ShowApps(); break;
                case "Music": ShowMusic(); break;
                case "Settings": ShowSettings(); break;
                case "Chat": ShowChat(); break;
                case "Voice Chat": ShowVoiceChat(); break;
                case "Friends": ShowFriends(); break;
                case "Tracker / Map": Tracker_Click(this, new RoutedEventArgs()); break;
                case "AI Assistant": ShowAiAssistant(); break;
                case "Software Update": ShowSoftwareUpdate(); break;
                case "Data Store": ShowDataStore(); break;
                case "GoOS Dev Kit": ShowDevKit(); break;
                case "Organize Library": ShowOrganizeLibrary(); break;
                case "Sign In / Sign Up": ShowAuthPage("signin"); break;
                case "Profile & GoSo Account": ShowProfile(); break;
                case "Wi-Fi & Bluetooth": ShowConnectivity(); break;
                case "GoSo Pay": ShowGoSoPay(); break;
                case "GoOS Installer Assistant": ShowInstaller(); break;
                case "Devices, Drivers & Printers": ShowDevices(); break;
                case "Windows Apps & Games": ShowWindowsApps(); break;
                case "Android Apps & Games": ShowAndroidApps(); break;
                case "Notifications": ShowNotifications(); break;
                case "Open .gox / .gos App": OpenGoxDialog(); break;
                case "GoGaming Mode": ShowGamingMode(); break;
                case "PlayForge": ShowPlayForge(); break;
                case "Lock Screen": LockGoOS(); break;
                default: ShowHome(); break;
            }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); }
    }

    private void ActivateTab(WindowTab t)
    {
        if (_suppressTabClick) return;
        if (_gamingMode) ExitGamingMode();
        t.Minimized = false;
        _activeTabKey = t.Key;
        try
        {
            if (t.Show == null)
            {
                if (t.Key.StartsWith("frame:"))
                {
                    var target = t.Target;
                    var title = t.Title;
                    if (string.IsNullOrWhiteSpace(target)) { CloseTab(t); return; }
                    t.Show = () => ShowFrame(target, title);
                }
                else t.Show = () => OpenPageByTitle(t.Title);
            }
            t.Show();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); }
        SaveExtras();
        RefreshTabStrip();
        ApplyTabWindowState();
    }

    private void CloseTab(WindowTab t)
    {
        int idx = _tabs.IndexOf(t);
        _tabs.Remove(t);
        if (_activeTabKey == t.Key)
        {
            _activeTabKey = "";
            var next = _tabs.Skip(Math.Max(0, idx - 1)).FirstOrDefault(x => !x.Minimized) ?? _tabs.FirstOrDefault(x => !x.Minimized);
            SaveExtras();
            if (next != null) ActivateTab(next);
            else { HideFrame(); ShowHome(); }
        }
        SaveExtras();
        RefreshTabStrip();
        ApplyTabWindowState();
    }

    private void ToggleMinimizeTab(WindowTab t)
    {
        // "-" minimizes the window: hide it and return to dashboard; tab disappears from strip.
        _tabs.Remove(t);
        if (_activeTabKey == t.Key)
        {
            _activeTabKey = "";
            var next = _tabs.LastOrDefault();
            SaveExtras();
            if (next != null) { ActivateTab(next); return; }
            HideFrame(); ShowHome();
        }
        else
        {
            SaveExtras();
            RefreshTabStrip();
            ApplyTabWindowState();
        }
    }

    private void ToggleMaximizeTab(WindowTab t)
    {
        t.Maximized = !t.Maximized;
        if (_activeTabKey != t.Key) { ActivateTab(t); return; }
        ApplyTabWindowState();
        SaveExtras();
        RefreshTabStrip();
        Notify(t.Title, t.Maximized ? "Window maximized. Press □ to restore." : "Window restored.", t.Maximized ? "□" : "❐", null);
    }

    private void ApplyTabWindowState()
    {
        try
        {
            if (_gamingMode) return;
            var active = CurrentTab();
            bool max = active?.Maximized == true;
            TopSearchBar.Visibility = Visibility.Visible;
            if (max)
            {
                PageGlass.Width = 1584;
                PageGlass.Margin = new Thickness(0, 4, 0, 76);
            }
            else
            {
                PageGlass.Margin = new Thickness(0, 6, 0, 88);
                ApplyResponsiveLayout();
            }
        }
        catch { }
    }

    private void MoveTab(string dragKey, string targetKey)
    {
        var drag = TabByKey(dragKey); var target = TabByKey(targetKey);
        if (drag == null || target == null || drag == target) return;
        int from = _tabs.IndexOf(drag), to = _tabs.IndexOf(target);
        _tabs.RemoveAt(from);
        to = _tabs.IndexOf(target);
        _tabs.Insert(from < to ? to + 1 : to, drag);
        SaveExtras();
        RefreshTabStrip();
    }

    private void AssignGroup(string key, string group)
    {
        var t = TabByKey(key);
        if (t == null) return;
        t.Group = group ?? "";
        SaveExtras();
        RefreshTabStrip();
    }

    private string GroupColor(string group)
    {
        if (string.IsNullOrEmpty(group)) return "#94A3B8";
        var g = _extras.Groups.FirstOrDefault(x => x.Name.Equals(group, StringComparison.OrdinalIgnoreCase));
        return g?.Color ?? "#2563EB";
    }

    private void RefreshTabStrip()
    {
        try
        {
            if (TabStripPanel == null) return;
            TabStripPanel.Children.Clear();
            bool show = _extras.ShowTabBar && _tabs.Count > 0 && !_gamingMode && _currentPage != "Home" && _currentPage != "Search";
            TabStripHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;

            // ---- group chips (drop targets) ----
            StackPanel chipStack = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
            void AddChip(string group, string color, string label, string tip)
            {
                var chip = new Border
                {
                    AllowDrop = true, CornerRadius = new CornerRadius(10), Background = Brush("#77000000"), BorderBrush = Brush(color), BorderThickness = new Thickness(1.5),
                    Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
                };
                var cg = new StackPanel { Orientation = Orientation.Horizontal };
                cg.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brush(color), VerticalAlignment = VerticalAlignment.Center });
                cg.Children.Add(new TextBlock { Text = " " + label, Foreground = Brush("#EEF2FF"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                chip.Child = cg;
                chip.DragOver += (_, e) => { if (e.Data.GetDataPresent("GoOSTab")) { e.Effects = DragDropEffects.Move; e.Handled = true; } };
                chip.Drop += (_, e) =>
                {
                    if (!e.Data.GetDataPresent("GoOSTab")) return;
                    var key = e.Data.GetData("GoOSTab") as string ?? "";
                    AssignGroup(key, group);
                    e.Handled = true;
                };
                chipStack.Children.Add(chip);
            }
            AddChip("", "#94A3B8", "All", "Drop a tab here to remove it from its group");
            foreach (var g in _extras.Groups)
            {
                var grp = g;
                AddChip(grp.Name, grp.Color, grp.Name, "Drop a tab here to put it in the \"" + grp.Name + "\" group");
            }
            var addChip = new Button
            {
                Content = "+", ToolTip = "Create a new tab group", Width = 26, Height = 24, Padding = new Thickness(0), Margin = new Thickness(2, 0, 0, 0),
                Background = Brush("#77000000"), Foreground = Brush("#EEF2FF"), BorderBrush = Brush("#66FFFFFF"), BorderThickness = new Thickness(1), FontSize = 13, VerticalAlignment = VerticalAlignment.Center
            };
            addChip.Click += (_, _) =>
            {
                var name = Prompt("New tab group", "Group name:", "My Group");
                if (string.IsNullOrWhiteSpace(name)) return;
                name = name.Trim();
                if (_extras.Groups.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
                var palette = new[] { "#2563EB", "#9333EA", "#EC4899", "#0EA5E9", "#16A34A", "#F59E0B", "#EF4444" };
                _extras.Groups.Add(new TabGroupDef { Name = name, Color = palette[_extras.Groups.Count % palette.Length] });
                SaveExtras();
                RefreshTabStrip();
            };
            chipStack.Children.Add(addChip);
            TabStripPanel.Children.Add(chipStack);
            TabStripPanel.Children.Add(new Border { Width = 1, Height = 22, Background = Brush("#55FFFFFF"), Margin = new Thickness(2, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });

            // ---- tabs ----
            foreach (var tab in _tabs)
            {
                var t = tab;
                bool active = t.Key == _activeTabKey;
                var border = new Border
                {
                    AllowDrop = true, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 5, 0), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center,
                    Background = active ? Brush("#E62563EB") : Brush("#77000000"), BorderBrush = active ? Brush("#FFFFFF") : Brush("#44FFFFFF"), BorderThickness = new Thickness(active ? 1.5 : 1),
                    Opacity = t.Minimized ? 0.5 : 1.0,
                    ToolTip = t.Title + (string.IsNullOrEmpty(t.Group) ? "" : "   -   Group: " + t.Group) + "\nDrag the tab to reorder it, or drop it on a group chip to group it.\n−  minimize      □  maximize / restore      ×  close"
                };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                if (!string.IsNullOrEmpty(t.Group))
                {
                    var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Brush(GroupColor(t.Group)), Margin = new Thickness(4, 5, 0, 5) };
                    g.Children.Add(bar);
                }

                // title (drag handle + activate)
                var titleBtn = new Button
                {
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(7, 4, 6, 4), Cursor = Cursors.Hand,
                    ToolTip = border.ToolTip, FocusVisualStyle = null
                };
                var tsp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                tsp.Children.Add(new TextBlock { Text = t.Icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                tsp.Children.Add(new TextBlock { Text = t.Title, Foreground = Brush("#EEF2FF"), FontSize = 12.5, FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis });
                titleBtn.Content = tsp;
                Grid.SetColumn(titleBtn, 1);
                titleBtn.Click += (_, _) => ActivateTab(t);
                titleBtn.PreviewMouseLeftButtonDown += (_, e) => { _dragTabKey = t.Key; _dragStart = e.GetPosition(this); };
                titleBtn.PreviewMouseMove += (_, e) =>
                {
                    if (e.LeftButton != MouseButtonState.Pressed || _dragTabKey != t.Key) return;
                    var pos = e.GetPosition(this);
                    if (Math.Abs(pos.X - _dragStart.X) < 8 && Math.Abs(pos.Y - _dragStart.Y) < 8) return;
                    _dragTabKey = "";
                    _suppressTabClick = true;
                    var data = new DataObject("GoOSTab", t.Key);
                    try { DragDrop.DoDragDrop(titleBtn, data, DragDropEffects.Move); } catch { }
                    Dispatcher.BeginInvoke(new Action(() => _suppressTabClick = false), DispatcherPriority.Input);
                };
                g.Children.Add(titleBtn);

                Button SmallBtn(string glyph, string tip, Action act)
                {
                    var b = new Button { Content = glyph, ToolTip = tip, Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(0, 0, 2, 0), FontSize = 11, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brush("#EEF2FF"), FocusVisualStyle = null, VerticalAlignment = VerticalAlignment.Center };
                    b.Click += (_, _) => { act(); };
                    return b;
                }
                var minBtn = SmallBtn("−", "Minimize window", () => ToggleMinimizeTab(t));
                Grid.SetColumn(minBtn, 2); g.Children.Add(minBtn);
                var maxBtn = SmallBtn(t.Maximized ? "❐" : "□", "Maximize / restore window", () => ToggleMaximizeTab(t));
                Grid.SetColumn(maxBtn, 3); g.Children.Add(maxBtn);
                var closeBtn = SmallBtn("×", "Close window", () => CloseTab(t));
                Grid.SetColumn(closeBtn, 4); g.Children.Add(closeBtn);

                border.Child = g;
                border.DragOver += (_, e) => { if (e.Data.GetDataPresent("GoOSTab")) { e.Effects = DragDropEffects.Move; e.Handled = true; } };
                border.Drop += (_, e) =>
                {
                    if (!e.Data.GetDataPresent("GoOSTab")) return;
                    var key = e.Data.GetData("GoOSTab") as string ?? "";
                    MoveTab(key, t.Key);
                    e.Handled = true;
                };
                TabStripPanel.Children.Add(border);
            }
        }
        catch { }
    }

    // ===================== GoGaming Mode (fullscreen) =====================
    private void ShowGamingMode()
    {
        _activeTabKey = "";
        EnterGamingMode();
    }

    private void EnterGamingMode()
    {
        if (_gamingMode) return;
        _gamingMode = true;
        try
        {
            if (LockOverlay.Visibility == Visibility.Visible) return;
            GuideOverlay.Visibility = Visibility.Collapsed;
            OskOverlay.Visibility = Visibility.Collapsed; _oskOpen = false;
            VolumePopup.Visibility = Visibility.Collapsed;
            TopSearchBar.Visibility = Visibility.Collapsed;
            PageGlass.Visibility = Visibility.Collapsed;
            Taskbar.Visibility = Visibility.Collapsed;
            NotifyPanel.Visibility = Visibility.Collapsed;
            GamingOverlay.Visibility = Visibility.Visible;
            if (_extras.GamingPerfMode)
            {
                Wallpaper.Visibility = Visibility.Collapsed; // dark flat background, save GPU/CPU
                try { _netTimer?.Stop(); } catch { }
            }
            BuildGamingPanel();
            _gamingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _gamingTimer.Tick += (_, _) => { GamingClockText.Text = DateTime.Now.ToString("h:mm tt"); };
            _gamingTimer.Start();
            GamingClockText.Text = DateTime.Now.ToString("h:mm tt");
            SoundService.Enabled = _extras.SoundEnabled;
            PlaySnd(GoSound.Toggle);
        }
        catch { }
    }

    private void ExitGamingMode()
    {
        if (!_gamingMode) return;
        _gamingMode = false;
        try
        {
            _gamingTimer?.Stop();
            GamingOverlay.Visibility = Visibility.Collapsed;
            Wallpaper.Visibility = Visibility.Visible;
            Taskbar.Visibility = Visibility.Visible;
            PageGlass.Visibility = Visibility.Visible;
            NotifyPanel.Visibility = Visibility.Visible;
            TopSearchBar.Visibility = Visibility.Visible;
            try { if (_netTimer != null && !_netTimer.IsEnabled) _netTimer.Start(); } catch { }
            ApplyPageChrome(_currentPage == "Home");
            ApplyTabWindowState();
            RefreshTabStrip();
            PlaySnd(GoSound.Unlock);
        }
        catch { }
    }

    private void GamingExit_Click(object sender, RoutedEventArgs e) => ExitGamingMode();

    private void BuildGamingPanel()
    {
        GamingPanel.Children.Clear();
        var games = new List<(string Name, string Sub, string Icon, Action Act)>();
        foreach (var g in PreinstalledGames()) games.Add((g.Name, "Preinstalled 3D", g.Name.Contains("Neon") ? "ðŸŽ" : g.Name.Contains("Cube") ? "ðŸƒ" : "ðŸš€", () => LaunchGame(g)));
        foreach (var g0 in _library)
        {
            var g = g0;
            if (games.Any(x => x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase))) continue;
            games.Add((g.Name, g.Kind, string.IsNullOrEmpty(g.Icon) ? "🎮" : g.Icon, () => LaunchGame(g)));
        }
        var colors = new[] { "#1D4ED8", "#6D28D9", "#0E7490", "#BE185D", "#4338CA", "#0F766E", "#7C3AED", "#B91C1C" };
        int ci = 0;
        var res = new Border { Width = 270, Height = 150, CornerRadius = new CornerRadius(18), Margin = new Thickness(10), Cursor = Cursors.Hand, Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#F59E0B"), (Color)ColorConverter.ConvertFromString("#DC2626"), 45), BorderBrush = Brush("#66FFFFFF"), BorderThickness = new Thickness(1.5), ToolTip = "Leave GoGaming Mode and return to the GoOS dashboard" };
        res.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0), Children = { new TextBlock { Text = "â»", FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 32, Foreground = Brushes.White }, new TextBlock { Text = "Exit GoGaming Mode", Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 0) }, new TextBlock { Text = "Back to dashboard (B / Esc)", Foreground = Brush("#FFE4E6"), FontSize = 12 } } };
        res.MouseLeftButtonUp += (_, _) => ExitGamingMode();
        GamingPanel.Children.Add(res);
        foreach (var gm in games)
        {
            var it = gm;
            var bg = colors[ci++ % colors.Length];
            var card = new Border
            {
                Width = 270, Height = 150, CornerRadius = new CornerRadius(18), Margin = new Thickness(10), Cursor = Cursors.Hand,
                Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(bg), (Color)ColorConverter.ConvertFromString("#0B1030"), 35),
                BorderBrush = Brush("#55FFFFFF"), BorderThickness = new Thickness(1.5), ToolTip = "Play " + it.Name + " - full-size tile for controller, keyboard, mouse and touch"
            };
            var g = new Grid { Margin = new Thickness(20, 14, 16, 14) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = it.Icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 34 });
            var nm = new TextBlock { Text = it.Name, Foreground = Brushes.White, FontSize = 21, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(nm, 1); g.Children.Add(nm);
            var sb = new TextBlock { Text = it.Sub + "   -   Play ▶", Foreground = Brush("#C7D2FE"), FontSize = 12.5 };
            Grid.SetRow(sb, 2); g.Children.Add(sb);
            card.Child = g;
            card.MouseLeftButtonUp += (_, _) => { try { it.Act(); } catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); } };
            GamingPanel.Children.Add(card);
        }
        // quick actions
        foreach (var (name, sub, ic, act) in new (string, string, string, Action)[]
        {
            ("GoSo Store", "Install more games", "ðŸ›", () => { ExitGamingMode(); ShowGoSoStore(true); }),
            ("Library", "All games and apps", "ðŸ“š", () => { ExitGamingMode(); ShowLibrary(); }),
            ("Notifications", "Alerts and messages", "ðŸ””", () => { ExitGamingMode(); ShowNotifications(); }),
            ("Settings", "Console settings", "âš™", () => { ExitGamingMode(); ShowSettings(); }),
        })
        {
            var a = act;
            var card = new Border { Width = 150, Height = 150, CornerRadius = new CornerRadius(18), Margin = new Thickness(10), Cursor = Cursors.Hand, Background = Brush("#AA111A3A"), BorderBrush = Brush("#44FFFFFF"), BorderThickness = new Thickness(1.5), ToolTip = name };
            card.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { new TextBlock { Text = ic, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 30, HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) }, new TextBlock { Text = sub, Foreground = Brush("#A5B4FC"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) } } };
            card.MouseLeftButtonUp += (_, _) => a();
            GamingPanel.Children.Add(card);
        }
    }

    // ===================== lock screen =====================
    private void LockGoOS()
    {
        if (_gamingMode) ExitGamingMode();
        try
        {
            GuideOverlay.Visibility = Visibility.Collapsed; VolumePopup.Visibility = Visibility.Collapsed;
            if (_oskOpen) ToggleOsk();
            _locked = true;
            LockOverlay.Visibility = Visibility.Visible;
            LockClockText.Text = DateTime.Now.ToString("h:mm");
            LockDateText.Text = DateTime.Now.ToString("dddd, d MMMM yyyy");
            LockUserText.Text = string.IsNullOrWhiteSpace(_account.DisplayName) ? "Guest" : _account.DisplayName;
            bool pin = _extras.LockPinEnabled && !string.IsNullOrWhiteSpace(_extras.LockPin);
            LockPinBox.Visibility = pin ? Visibility.Visible : Visibility.Collapsed;
            LockPinBox.ToolTip = _extras.LockPinIsPassword ? "Enter your GoOS password" : "Enter your GoOS lock PIN";
            LockPinError.Text = _extras.LockPinIsPassword ? "Wrong password - try again." : "Wrong PIN - try again.";
            LockPinBox.Password = "";
            LockPinError.Visibility = Visibility.Collapsed;
            _lockTimer?.Stop();
            _lockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _lockTimer.Tick += (_, _) => { LockClockText.Text = DateTime.Now.ToString("h:mm"); LockDateText.Text = DateTime.Now.ToString("dddd, d MMMM yyyy"); };
            _lockTimer.Start();
            PlaySnd(GoSound.Lock);
            try { InitPhoneLink(); LoadLockQr(); } catch { }
            if (pin) Dispatcher.BeginInvoke(new Action(() => { try { LockPinBox.Focus(); } catch { } }), DispatcherPriority.Input);
        }
        catch { }
    }

    private void Lock_Click(object sender, RoutedEventArgs e) => LockGoOS();

    private void UnlockLock_Click(object sender, RoutedEventArgs e)
    {
        if (!_locked) return;
        bool pin = _extras.LockPinEnabled && !string.IsNullOrWhiteSpace(_extras.LockPin);
        if (pin && LockPinBox.Password != _extras.LockPin)
        {
            LockPinError.Visibility = Visibility.Visible;
            PlaySnd(GoSound.Error);
            LockPinBox.Password = "";
            return;
        }
        _locked = false;
        _lockTimer?.Stop();
        LockOverlay.Visibility = Visibility.Collapsed;
        PlaySnd(GoSound.Unlock);
        Notify("Lock screen", "Welcome back, " + (string.IsNullOrWhiteSpace(_account.DisplayName) ? "Guest" : _account.DisplayName) + ".", "ðŸ”“", null);
        RefreshTabStrip();
    }

    private void LockPinBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { UnlockLock_Click(sender, e); e.Handled = true; }
    }

    // ===================== volume popup =====================
    private void OpenVolumePopup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (VolumePopup.Visibility == Visibility.Visible) { VolumePopup.Visibility = Visibility.Collapsed; return; }
            _volumeSyncing = true;
            var (pct, muted) = VolumeService.GetState();
            VolumeSlider.Value = pct;
            VolumeMuteGlyph.Text = muted ? "ðŸ”‡" : pct == 0 ? "ðŸ”‡" : pct < 40 ? "ðŸ”‰" : "ðŸ”Š";
            VolumeLabel.Text = muted ? "Muted" : pct + "%";
            _volumeSyncing = false;
            VolumePopup.Visibility = Visibility.Visible;
            UpdateTrayVolume(pct, muted);
            VolumeSlider.Focus();
        }
        catch { }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        try
        {
            if (VolumeLabel == null) return;
            if (_volumeSyncing) return;
            int pct = (int)Math.Round(VolumeSlider.Value);
            VolumeService.SetPercent(pct);
            VolumeLabel.Text = pct + "%";
            VolumeMuteGlyph.Text = pct == 0 ? "ðŸ”‡" : pct < 40 ? "ðŸ”‰" : "ðŸ”Š";
            UpdateTrayVolume(pct, false);
        }
        catch { }
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var (pct, muted) = VolumeService.GetState();
            VolumeService.SetMuted(!muted);
            SoundService.Play(GoSound.Toggle);
            var now = VolumeService.GetState();
            VolumeLabel.Text = now.Muted ? "Muted" : now.Percent + "%";
            VolumeMuteGlyph.Text = now.Muted || now.Percent == 0 ? "ðŸ”‡" : now.Percent < 40 ? "ðŸ”‰" : "ðŸ”Š";
            UpdateTrayVolume(now.Percent, now.Muted);
        }
        catch { }
    }

    private void UpdateTrayVolume(int pct, bool muted)
    {
        try
        {
            TrayVolumeGlyph.Text = muted || pct == 0 ? "ðŸ”‡" : pct < 40 ? "ðŸ”‰" : "ðŸ”Š";
            TrayVolumeButton.ToolTip = "Volume: " + (muted ? "muted" : pct + "%") + "\nClick for the volume slider";
        }
        catch { }
    }

    // ===================== Go to Desktop =====================
    private void GoToDesktop_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_gamingMode) ExitGamingMode();
            WindowState = WindowState.Minimized;
        }
        catch { }
    }

    // ===================== GoSo Pay (store payment system, test mode) =====================
    private string _payNo = "", _payExp = "", _payCvc = "", _payName = "";

    private static string CardBrand(string digits)
    {
        if (digits.StartsWith("4")) return "Visa";
        if (Regex.IsMatch(digits, "^5[1-5]")) return "Mastercard";
        if (Regex.IsMatch(digits, "^3[47]")) return "Amex";
        if (digits.StartsWith("6")) return "Discover";
        return "Card";
    }

    private static bool LuhnOk(string digits)
    {
        int sum = 0; bool alt = false;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            int n = digits[i] - '0';
            if (alt) { n *= 2; if (n > 9) n -= 9; }
            sum += n; alt = !alt;
        }
        return digits.Length >= 13 && sum % 10 == 0;
    }

    private (bool Ok, string Message, string Last4, string Brand) ValidateCard()
    {
        var digits = new string((_payNo ?? "").Where(char.IsDigit).ToArray());
        if (!LuhnOk(digits)) return (false, "Card number is not valid. Use a test card such as 4242 4242 4242 4242.", "", "");
        var exp = (_payExp ?? "").Trim();
        var m = Regex.Match(exp, @"^(\d{1,2})\s*/\s*(\d{2,4})$");
        if (!m.Success) return (false, "Expiry must be in MM/YY format.", "", "");
        int mm = int.Parse(m.Groups[1].Value);
        int yy = m.Groups[2].Value.Length == 4 ? int.Parse(m.Groups[2].Value) : 2000 + int.Parse(m.Groups[2].Value);
        if (mm < 1 || mm > 12) return (false, "Expiry month must be 01-12.", "", "");
        var now = DateTime.Now;
        if (yy < now.Year || (yy == now.Year && mm < now.Month)) return (false, "This card has expired.", "", "");
        if (!Regex.IsMatch((_payCvc ?? "").Trim(), @"^\d{3,4}$")) return (false, "CVC must be 3 or 4 digits.", "", "");
        if (string.IsNullOrWhiteSpace(_payName)) return (false, "Enter the name on the card.", "", "");
        return (true, "", digits.Substring(digits.Length - 4), CardBrand(digits));
    }

    private async Task BuyWithStripeAsync(PremiumItem it)
    {
        try
        {
            var link = (it.PaymentLink ?? "").Trim();
            if (string.IsNullOrWhiteSpace(link)) link = (_extras.StripePaymentLink ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(link))
            {
                _extras.WalletHistory.Insert(0, new WalletTx { Id = "PL" + DateTime.Now.Ticks, Description = "Stripe Payment Link opened: " + it.Name, Amount = -it.Price, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "stripe", Method = "Stripe Payment Link" });
                SaveExtras();
                ShowFrame(link, "Stripe Checkout");
                Notify("Stripe Payment Link", "Payment page opened in GoOS for " + it.Name + ". Complete payment in the Stripe checkout.", "💳", GoSound.Notify);
                return;
            }
            var api = (_extras.PaymentApiUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(api)) api = "https://goso-pay.goso-pay.workers.dev";
            _extras.PaymentApiUrl = api;
            using var http = new System.Net.Http.HttpClient();
            var payload = new
            {
                name = it.Name,
                amountCents = (int)Math.Round(it.Price * 100),
                currency = string.IsNullOrWhiteSpace(it.Currency) ? "usd" : it.Currency.ToLowerInvariant(),
                quantity = 1,
                itemId = it.Id,
                accountId = _account?.AccountId ?? "",
                successUrl = "https://goso-softweres-real.github.io/goos-website/?payment=success",
                cancelUrl = "https://goso-softweres-real.github.io/goos-website/?payment=cancel"
            };
            var json = System.Text.Json.JsonSerializer.Serialize(payload);
            var res = await http.PostAsync(api + "/create-checkout-session", new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json"));
            var body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode) { MessageBox.Show("Stripe checkout could not be created: " + body, "Stripe Checkout"); return; }
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var url = doc.RootElement.TryGetProperty("url", out var u) ? u.GetString() : null;
            var sessionId = doc.RootElement.TryGetProperty("id", out var sid) ? sid.GetString() : null;
            _extras.LastStripeSessionId = sessionId ?? "";
            _extras.LastStripeSessionItemId = it.Id ?? "";
            if (string.IsNullOrWhiteSpace(url)) { MessageBox.Show("No checkout URL returned: " + body, "Stripe Checkout"); return; }
            _extras.WalletHistory.Insert(0, new WalletTx { Id = "CS" + DateTime.Now.Ticks, Description = "Stripe Checkout started: " + it.Name, Amount = -it.Price, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "stripe", Method = "Stripe Checkout" });
            SaveExtras();
            ShowFrame(url, "Stripe Checkout");
            Notify("Stripe Checkout", "Checkout opened in GoOS for " + it.Name + ". After payment completes, your Stripe dashboard/webhook can fulfill the item.", "💳", GoSound.Notify);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Stripe checkout failed: " + ex.Message, "Stripe Checkout");
        }
    }

    private void ShowGoSoPay()
    {
        SetPage("GoSo Pay", "GoSo Pay - GoOS store wallet, top-ups, premium purchases and receipts (safe test mode)");
        var head = new Border { Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#2563EB"), (Color)ColorConverter.ConvertFromString("#7C3AED"), 45), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left };
        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hsp = new StackPanel();
        hsp.Children.Add(new TextBlock { Text = "GoSo Wallet", Foreground = Brush("#DBEAFE"), FontSize = 13, FontWeight = FontWeights.SemiBold });
        hsp.Children.Add(new TextBlock { Text = "$" + _extras.WalletBalance.ToString("0.00"), Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeights.Bold });
        hsp.Children.Add(new TextBlock { Text = "GoOS Credits  -  " + _extras.OwnedPremium.Count + " premium purchase(s)  -  demo wallet; Stripe Checkout handles real card payments", Foreground = Brush("#E0E7FF"), FontSize = 12 });
        Grid.SetColumn(hsp, 0); hg.Children.Add(hsp);
        var badge = new Border { Background = Brush("#33000000"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), VerticalAlignment = VerticalAlignment.Center };
        badge.Child = new TextBlock { Text = "ðŸ’³  GoSo Pay", Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold };
        Grid.SetColumn(badge, 1); hg.Children.Add(badge);
        head.Child = hg;
        ContentPanel.Children.Add(head);

        var note = new TextBlock { Text = "Use Stripe Checkout for real payments (card details handled by Stripe). The local GoSo Credits wallet is optional/demo; Stripe payments are verified before digital goods are granted.", Foreground = Brush("#67E8F9"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        ContentPanel.Children.Add(note);

        // ---- card form ----
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(12), Padding = new Thickness(18), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
        var csp = new StackPanel();
        csp.Children.Add(new TextBlock { Text = "ðŸ’³  Card details", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        var form = new WrapPanel();
        TextBox Field(string label, string value, double width, Action<string> set)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 8) };
            sp.Children.Add(new TextBlock { Text = label, Foreground = Brush("#A9B6E6"), FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
            var tb = new TextBox { Width = width, Text = value, FontSize = 14 };
            tb.TextChanged += (_, _) => set(tb.Text);
            sp.Children.Add(tb);
            form.Children.Add(sp);
            return tb;
        }
        Field("Name on card", _payName, 220, v => _payName = v);
        Field("Card number (try 4242 4242 4242 4242)", _payNo, 290, v => _payNo = v);
        Field("Expiry MM/YY", _payExp, 100, v => _payExp = v);
        Field("CVC", _payCvc, 80, v => _payCvc = v);
        csp.Children.Add(form);
        var payRow = new WrapPanel();
        void TopUp(double amount)
        {
            var v = ValidateCard();
            if (!v.Ok) { PlaySnd(GoSound.Error); MessageBox.Show(v.Message, "GoSo Pay"); return; }
            _extras.WalletBalance += amount;
            _extras.WalletHistory.Insert(0, new WalletTx { Id = "TX" + DateTime.Now.Ticks, Description = "Wallet top-up", Amount = amount, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "topup", Method = v.Brand + " •••• " + v.Last4 });
            SaveExtras();
            PlaySnd(GoSound.Purchase);
            Notify("GoSo Pay", "$" + amount.ToString("0.00") + " added using " + v.Brand + " •••• " + v.Last4 + ". New balance: $" + _extras.WalletBalance.ToString("0.00"), "ðŸ’³", null);
            _payCvc = "";
            ShowGoSoPay();
        }
        foreach (var amt in new[] { 10.0, 25.0, 50.0 })
        {
            var a = amt;
            payRow.Children.Add(ActionButton("+ Add $" + a.ToString("0"), (_, _) => TopUp(a), "#16A34A"));
        }
        payRow.Children.Add(ActionButton("ðŸ§ª Fill test card", (_, _) => { _payName = "Alex Console"; _payNo = "4242 4242 4242 4242"; _payExp = "12/29"; _payCvc = "123"; ShowGoSoPay(); }, "#64748B"));
        csp.Children.Add(payRow);
        card.Child = csp;
        ContentPanel.Children.Add(card);

        // ---- Stripe (real Checkout via Worker) ----
        AddSection("Stripe Checkout (real payments)");
        var stripeCard = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16), Margin = new Thickness(0,0,0,12), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
        var ssp = new StackPanel();
        ssp.Children.Add(new TextBlock { Text = "Real payments use Stripe Checkout through your GoOS Payments Worker (Cloudflare). Secret key stays in Worker secrets (never in app). Payments are verified server-side before granting digital goods.", Foreground = Brush("#B4C0F0"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,8) });
        var srow = new WrapPanel();
        var apiBox = new TextBox { Width = 420, Text = _extras.PaymentApiUrl ?? "", Margin = new Thickness(0,0,8,8) };
        var pkBox = new TextBox { Width = 420, Text = _extras.StripePublishableKey ?? "", Margin = new Thickness(0,0,8,8) };
        var apiLbl = new StackPanel(); apiLbl.Children.Add(new TextBlock{Text="Payments Worker URL (https://...workers.dev)", Foreground=Brush("#A9B6E6"), FontSize=12}); apiLbl.Children.Add(apiBox);
        var pkLbl = new StackPanel(); pkLbl.Children.Add(new TextBlock{Text="Stripe publishable key (pk_test... / pk_live...)", Foreground=Brush("#A9B6E6"), FontSize=12}); pkLbl.Children.Add(pkBox);
        srow.Children.Add(apiLbl); srow.Children.Add(pkLbl);
        ssp.Children.Add(srow);
        var sbtn = new WrapPanel();
        sbtn.Children.Add(ActionButton("Save Stripe settings", (_,_) => { _extras.PaymentApiUrl = apiBox.Text.Trim(); _extras.StripePublishableKey = pkBox.Text.Trim(); SaveExtras(); Notify("Stripe", "Payment settings saved locally.", "ðŸ’³"); }, "#5566F0"));
        sbtn.Children.Add(ActionButton("Open payments worker docs", (_,_) => { var p = System.IO.Path.Combine(_root, "cloudflare", "payments-worker", "README.md"); if(System.IO.File.Exists(p)) Sys.Open(p); else Sys.Open("https://dashboard.stripe.com/test/apikeys"); }));
        sbtn.Children.Add(ActionButton("Open Stripe dashboard", (_,_) => Sys.Open("https://dashboard.stripe.com/test/payments")));
        ssp.Children.Add(sbtn);
        stripeCard.Child = ssp;
        ContentPanel.Children.Add(stripeCard);

        // ---- premium store ----
        AddSection("Premium Store");
        var grid = new WrapPanel();
        foreach (var item in PremiumStore.Items)
        {
            var it = item;
            bool owned = _extras.OwnedPremium.Contains(it.Id);
            var pc = new Border { Width = 360, Background = Brush("#141D42"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(0, 0, 12, 12), BorderBrush = owned ? Brush("#22C55E") : Brush("#334175"), BorderThickness = new Thickness(1) };
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(11), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#38BDF8"), (Color)ColorConverter.ConvertFromString("#7C3AED"), 45), Child = new TextBlock { Text = it.Icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            var tsp = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tsp.Children.Add(new TextBlock { Text = it.Name, Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 });
            var sym = string.Equals(it.Currency, "aud", StringComparison.OrdinalIgnoreCase) ? "A$" : "$";
            tsp.Children.Add(new TextBlock { Text = sym + it.Price.ToString("0.00") + " " + (it.Currency ?? "usd").ToUpperInvariant(), Foreground = Brush("#FDE68A"), FontSize = 12.5 });
            top.Children.Add(tsp);
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = it.Desc, Foreground = Brush("#B4C0F0"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) });
            if (owned)
                sp.Children.Add(new TextBlock { Text = "âœ” Owned - receipt in your wallet history", Foreground = Brush("#4ADE80"), FontSize = 13, FontWeight = FontWeights.SemiBold });
            else
            {
                var buy = ActionButton("ðŸ’³ Buy with Stripe Checkout", async (_, _) => await BuyWithStripeAsync(it), "#635BFF");
                sp.Children.Add(buy);
                var buyLocal = ActionButton("Use GoSo Credits (demo wallet)", (_, _) =>
                {
                    if (_extras.WalletBalance < it.Price)
                    {
                        PlaySnd(GoSound.Error);
                        MessageBox.Show("Not enough GoSo Credits. Add funds with the card form above (you need $" + (it.Price - _extras.WalletBalance).ToString("0.00") + " more).", "GoSo Pay");
                        return;
                    }
                    _extras.WalletBalance -= it.Price;
                    _extras.OwnedPremium.Add(it.Id);
                    _extras.WalletHistory.Insert(0, new WalletTx { Id = "TX" + DateTime.Now.Ticks, Description = "Purchase: " + it.Name, Amount = -it.Price, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "debit", Method = "GoSo Wallet" });
                    SaveExtras();
                    PlaySnd(GoSound.Purchase);
                    Notify("Purchase complete", it.Name + " added to your GoOS account. Balance: $" + _extras.WalletBalance.ToString("0.00"), "ðŸ§¾", null);
                    ShowGoSoPay();
                }, "#334175");
                sp.Children.Add(buyLocal);
            }
            pc.Child = sp;
            grid.Children.Add(pc);
        }
        ContentPanel.Children.Add(grid);

        // ---- receipts ----
        AddSection("Transactions");
        if (_extras.WalletHistory.Count == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "No transactions yet. Add funds or buy a premium title above.", Foreground = Brush("#9AA6D4"), FontSize = 13.5 });
        foreach (var tx in _extras.WalletHistory.Take(15))
        {
            var row = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left };
            var rg = new Grid();
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = tx.Description + "   -   " + tx.Method, Foreground = Brush("#EEF2FF"), FontSize = 13.5 });
            info.Children.Add(new TextBlock { Text = tx.Date + "   -   " + tx.Id, Foreground = Brush("#8A97C8"), FontSize = 11.5 });
            rg.Children.Add(info);
            var amt = new TextBlock { Text = (tx.Amount >= 0 ? "+" : "-") + "$" + Math.Abs(tx.Amount).ToString("0.00"), Foreground = Brush(tx.Amount >= 0 ? "#4ADE80" : "#FCA5A5"), FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(amt, 1); rg.Children.Add(amt);
            row.Child = rg;
            ContentPanel.Children.Add(row);
        }
    }

    // ===================== GoOS Installer Assistant =====================
    private static void CopyDir(string src, string dst)
    {
        if (!Directory.Exists(src)) return;
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
        {
            try { File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true); } catch { }
        }
        foreach (var d in Directory.GetDirectories(src))
        {
            var name = Path.GetFileName(d);
            if (name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase) || name.Equals("publish", StringComparison.OrdinalIgnoreCase)) continue;
            CopyDir(d, Path.Combine(dst, name));
        }
    }

    private string? FindWorkspaceRoot()
    {
        try
        {
            var cur = new DirectoryInfo(_root);
            for (int i = 0; i < 7 && cur != null; i++)
            {
                if (Directory.Exists(Path.Combine(cur.FullName, "devkits")) && File.Exists(Path.Combine(cur.FullName, "README-GoOS.txt"))) return cur.FullName;
                cur = cur.Parent;
            }
            if (Directory.Exists(Path.Combine(_root, "devkits"))) return _root;
        }
        catch { }
        return null;
    }

    private (int Copied, int Failed) CopyPayload(string targetRoot, bool includeDataSkeleton = true)
    {
        int copied = 0, failed = 0;
        Directory.CreateDirectory(targetRoot);
        foreach (var f in new[] { "GoOS.exe", "GoOS-Watch.exe", "README-GoOS.txt", "START-GOOS.bat", "autorun.inf", "Install-AutoStart.ps1", "Remove-AutoStart.ps1" })
        {
            var src = Path.Combine(_root, f);
            if (!File.Exists(src)) continue;
            try { File.Copy(src, Path.Combine(targetRoot, f), true); copied++; } catch { failed++; }
        }
        foreach (var dir in new[] { "devkits", "drivers" })
        {
            var src = Path.Combine(_root, dir);
            if (!Directory.Exists(src))
            {
                var ws = FindWorkspaceRoot();
                if (ws != null) src = Path.Combine(ws, dir);
            }
            if (Directory.Exists(src))
            {
                try { CopyDir(src, Path.Combine(targetRoot, dir)); copied++; } catch { failed++; }
            }
        }
        if (includeDataSkeleton)
        {
            foreach (var d in new[] { "data", "games", "tracker" })
                try { Directory.CreateDirectory(Path.Combine(targetRoot, d)); } catch { failed++; }
        }
        return (copied, failed);
    }

    private void InstallToDrive(string root)
    {
        try
        {
            var (copied, failed) = CopyPayload(root);
            Notify("GoOS installed", "GoOS " + AppVersion + " copied to " + root + " (" + copied + " items). Plug in the drive and run GoOS.exe or START-GOOS.bat.", "🎮", GoSound.Purchase);
            MessageBox.Show("GoOS " + AppVersion + " is ready on " + root + "\n\nCopied: " + copied + " items" + (failed > 0 ? " (" + failed + " skipped)" : "") + "\n\nStart it from the drive with GoOS.exe (portable, no boot needed).", "GoOS Installer Assistant");
            ShowInstaller();
        }
        catch (Exception ex) { MessageBox.Show("Install failed: " + ex.Message, "GoOS Installer Assistant"); }
    }

    private void CreateShortcut(string lnkPath, string target, string args, string description)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            var shell = Activator.CreateInstance(shellType);
            if (shell == null) return;
            var lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (lnk == null) return;
            var t = lnk.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
            t.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { args ?? "" });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) ?? _root });
            t.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { description ?? "GoOS 1™" });
            t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }
        catch { }
    }

    private void InstallDesktopMode()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoOS");
            Directory.CreateDirectory(dir);
            foreach (var f in new[] { "GoOS.exe", "GoOS-Watch.exe", "README-GoOS.txt" })
            {
                var src = Path.Combine(_root, f);
                if (File.Exists(src) && !src.Equals(Path.Combine(dir, f), StringComparison.OrdinalIgnoreCase)) File.Copy(src, Path.Combine(dir, f), true);
            }
            var exe = Path.Combine(dir, "GoOS.exe");
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            CreateShortcut(Path.Combine(desktop, "GoOS.lnk"), exe, "", "GoOS 1™");
            CreateShortcut(Path.Combine(startMenu, "GoOS.lnk"), exe, "", "GoOS 1™");
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                key?.SetValue("GoOSConsole", "\"" + exe + "\"");
            }
            catch { }
            RegisterGoosFileTypes(exe);
            PlaySnd(GoSound.Purchase);
            Notify("GoOS Desktop Mode installed", "Installed to " + dir + " with Desktop and Start Menu shortcuts, autostart and .gox/.gos file types.", "ðŸ’»", null);
            MessageBox.Show("GoOS " + AppVersion + " is installed in Desktop Mode:\n\n" + dir + "\n\n+ Desktop shortcut\n+ Start Menu shortcut\n+ Starts with Windows\n+ .gox / .gos files open with GoOS", "GoOS Installer Assistant");
            ShowInstaller();
        }
        catch (Exception ex) { MessageBox.Show("Desktop install failed: " + ex.Message, "GoOS Installer Assistant"); }
    }

    private void UninstallDesktopMode()
    {
        try
        {
            try { using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true); key?.DeleteValue("GoOSConsole", false); } catch { }
            foreach (var lnk in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GoOS.lnk"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "GoOS.lnk") })
                try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }
            Notify("GoOS Desktop Mode removed", "Shortcuts and autostart were removed. Your data folder is kept.", "ðŸ—‘", GoSound.Unlock);
            ShowInstaller();
        }
        catch { }
    }

    private void RegisterGoosFileTypes(string exePath)
    {
        try
        {
            foreach (var (ext, progId, desc) in new[] { (".gox", "GoOS.GoxPackage", "GoOS App Package"), (".gos", "GoOS.GosScript", "GoOS Script"), (".goapp", "GoOS.GoxPackage", "GoOS App Package") })
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext)) k?.SetValue("", progId);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId)) k?.SetValue("", desc);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId + @"\DefaultIcon")) k?.SetValue("", exePath + ",0");
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId + @"\shell\open\command")) k?.SetValue("", "\"" + exePath + "\" \"%1\"");
            }
        }
        catch { }
    }

    private async void CreateIsoFromUi()
    {
        var dlg = new SaveFileDialog { Title = "Create GoOS ISO image", Filter = "Disc image (*.iso)|*.iso", FileName = "GoOS-" + AppVersion + ".iso", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (dlg.ShowDialog() != true) return;
        var outPath = dlg.FileName;
        Notify("Creating GoOS ISO", "Building " + Path.GetFileName(outPath) + " - this takes a few seconds...", "ðŸ’¿", GoSound.Toggle);
        try
        {
            var ws = FindWorkspaceRoot();
            await Task.Run(() => IsoBuilder.Build(outPath, _root, ws, "GOOS_" + AppVersion.Replace('.', '_')));
            PlaySnd(GoSound.Purchase);
            Notify("GoOS ISO created", Path.GetFileName(outPath) + " (" + Sys.FmtSize(new FileInfo(outPath).Length) + ") is ready. Mount it or share it!", "ðŸ’¿", null);
            MessageBox.Show("GoOS ISO image created:\n\n" + outPath + "\n\n" + Sys.FmtSize(new FileInfo(outPath).Length) + "\n\nDouble-click the .iso in Windows to mount it, then run GoOS.exe. The ISO edition skips the setup wizard and starts straight on the dashboard.", "GoOS Installer Assistant");
        }
        catch (Exception ex)
        {
            PlaySnd(GoSound.Error);
            MessageBox.Show("Could not create ISO: " + ex.Message, "GoOS Installer Assistant");
        }
    }

    private void ShowInstaller()
    {
        SetPage("GoOS Installer Assistant", "Install GoOS to a USB drive, install Desktop Mode, create an ISO or register GoOS apps");
        ContentPanel.Children.Add(new TextBlock { Text = "GoOS " + AppVersion + " Installer Assistant  -  portable USB (no boot needed), Desktop Mode, ISO image, file types and drivers.", Foreground = Brush("#67E8F9"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 12) });

        // ---- USB drives ----
        var usbCard = ConnCard("Install to a USB drive (portable GoOS)", "ðŸ”Œ", out var ub);
        var drives = DeviceExtras.GetRemovableDrives();
        if (drives.Count == 0)
            ub.Children.Add(new TextBlock { Text = "No removable USB drive detected. Plug in a USB flash drive and press Refresh. GoOS copies itself, the dev kit, drivers notes and a data skeleton - no formatting is needed.", Foreground = Brush("#B4C0F0"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var d in drives)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = "ðŸ’¾ " + (string.IsNullOrEmpty(d.Label) ? "USB Drive" : d.Label) + "  (" + d.Letter + ")", Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = d.FreeGb + " GB free of " + d.TotalGb + " GB", Foreground = Brush("#9AA6D4"), FontSize = 12 });
            row.Children.Add(sp);
            var driveRoot = d.Letter + "\\";
            var btn = ActionButton("â¬‡ Install GoOS here", (_, _) => InstallToDrive(driveRoot), "#16A34A");
            btn.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(btn, 1); row.Children.Add(btn);
            ub.Children.Add(row);
        }
        var ur = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        ur.Children.Add(ActionButton("ðŸ”„ Refresh drives", (_, _) => ShowInstaller(), "#5566F0"));
        ur.Children.Add(ActionButton("ðŸ—‚ Open GoOS folder", (_, _) => Sys.Open(_root)));
        ub.Children.Add(ur);
        ContentPanel.Children.Add(usbCard);

        // ---- Desktop mode ----
        var deskCard = ConnCard("Desktop Mode (install on this PC)", "ðŸ’»", out var db);
        db.Children.Add(new TextBlock { Text = "Installs GoOS to %LOCALAPPDATA%\\GoOS with Desktop and Start Menu shortcuts, starts it with Windows, registers .gox / .gos GoOS files and opens them with GoOS.", Foreground = Brush("#B4C0F0"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var dr = new WrapPanel();
        dr.Children.Add(ActionButton("â¬‡ Install GoOS on this PC", (_, _) => InstallDesktopMode(), "#16A34A"));
        dr.Children.Add(ActionButton("ðŸ”— Repair shortcuts & file types", (_, _) => { RegisterGoosFileTypes(Process.GetCurrentProcess().MainModule?.FileName ?? Path.Combine(_root, "GoOS.exe")); Notify("GoOS file types", ".gox, .gos and .goapp now open with GoOS.", "ðŸ”—"); MessageBox.Show("Registered .gox, .gos and .goapp so double-clicking a GoOS app opens it in GoOS.", "GoOS Installer Assistant"); }, "#5566F0"));
        dr.Children.Add(ActionButton("ðŸ—‘ Remove Desktop Mode", (_, _) => UninstallDesktopMode(), "#7F1D4D"));
        db.Children.Add(dr);
        ContentPanel.Children.Add(deskCard);

        // ---- ISO ----
        var isoCard = ConnCard("Disc image (.iso)", "ðŸ’¿", out var ib);
        ib.Children.Add(new TextBlock { Text = "Create a GoOS ISO with the same portable console as GoOS.exe (plus dev kit, drivers notes and ISO mode: setup/guide screens skipped so it opens straight to the dashboard). Mount it in Windows or share it.", Foreground = Brush("#B4C0F0"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var ir = new WrapPanel();
        ir.Children.Add(ActionButton("ðŸ’¿ Create GoOS ISO image...", (_, _) => CreateIsoFromUi(), "#5566F0"));
        ir.Children.Add(ActionButton("🌐 Download ISO from GitHub", (_, _) => Sys.Open("https://github.com/GoSo-Softweres-Real/goos-website/releases/latest"), "#7C3AED"));
        ib.Children.Add(ir);
        ContentPanel.Children.Add(isoCard);

        // ---- file types ----
        var ftCard = ConnCard("GoOS file formats & SDK", "ðŸ“¦", out var fb);
        fb.Children.Add(new TextBlock { Text = "GoOS Executable Package  .gox  -  ZIP with manifest.json (id, name, version, entry, icon) + HTML/CSS/JS files.\nGoOS Script  .gos  -  single-file HTML/JS app.\nGoOS App folder  .goapp  -  same as .gox (alias).\nInstalled apps live in data\\apps and appear in the launcher, Library and tabs.", Foreground = Brush("#B4C0F0"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var fr = new WrapPanel();
        fr.Children.Add(ActionButton("ðŸ“‚ Open .gox / .gos app...", (_, _) => OpenGoxDialog(), "#5566F0"));
        fr.Children.Add(ActionButton("ðŸ“¦ Pack .gox folder...", (_, _) => PackGoxDialog(), "#7C3AED"));
        fr.Children.Add(ActionButton("âœ¨ New GoOS SDK project...", (_, _) => CreateGoxTemplateDialog(), "#0E7490"));
        fb.Children.Add(fr);
        ContentPanel.Children.Add(ftCard);
    }

    // ===================== Devices, Drivers & Printers =====================
    private void ShowDevices()
    {
        SetPage("Devices, Drivers & Printers", "Printers, USB, HDMI / displays, Bluetooth, charger, drivers and device detector");
        ContentPanel.Children.Add(new TextBlock { Text = "GoOS device detector - live info from Windows. Use Scan for hardware changes after plugging in new hardware; driver packages can also be placed in the drivers folder next to GoOS.exe.", Foreground = Brush("#67E8F9"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 10) });

        // Power / charger
        var powerCard = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0,0,0,10) };
        var psp = new StackPanel();
        psp.Children.Add(new TextBlock { Text = "🔋 Power / Charger / Battery", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,6) });
        try {
            if (GetSystemPowerStatus(out var ps)) {
                bool onAc = ps.ACLineStatus == 1;
                bool hasBatt = ps.BatteryFlag != 128 && ps.BatteryFlag != 255;
                int pct = Math.Clamp((int)ps.BatteryLifePercent,0,100);
                string status = !hasBatt ? (onAc ? "AC power (no battery detected)" : "Power status unavailable") : (onAc ? (pct < 100 ? "Charging" : "Plugged in / fully charged") : "On battery");
                psp.Children.Add(new TextBlock { Text = status + (hasBatt ? "  •  " + pct + "%" : "") , Foreground = Brush("#D7E2FF"), FontSize = 14 });
                psp.Children.Add(new TextBlock { Text = hasBatt ? ("Battery flag: " + ps.BatteryFlag + "  •  AC line: " + (onAc?"Connected":"Not connected")) : "Connect a charger to see charging status on supported devices.", Foreground = Brush("#9AA6D4"), FontSize = 12, Margin = new Thickness(0,4,0,0) });
            } else psp.Children.Add(new TextBlock { Text = "Power status unavailable.", Foreground = Brush("#FCA5A5") });
        } catch { psp.Children.Add(new TextBlock { Text = "Power status unavailable.", Foreground = Brush("#FCA5A5") }); }
        var pRow = new WrapPanel { Margin = new Thickness(0,8,0,0) };
        pRow.Children.Add(ActionButton("Windows Power Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:powersleep") { UseShellExecute = true }); } catch {} }));
        pRow.Children.Add(ActionButton("Battery Saver Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true }); } catch {} }));
        psp.Children.Add(pRow);
        powerCard.Child = psp;
        ContentPanel.Children.Add(powerCard);

        // USB / removable drives
        var usbDrivesCard = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0,0,0,10) };
        var usp = new StackPanel();
        usp.Children.Add(new TextBlock { Text = "💾 USB / Removable Drives", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,6) });
        try {
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable || d.DriveType == DriveType.Fixed).ToList();
            foreach (var d in drives.Take(20)) {
                string label = d.Name;
                string details = d.DriveType.ToString();
                try { if (d.IsReady) { label = (string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Drive" : d.VolumeLabel) + " (" + d.Name.TrimEnd('\\') + ")"; details = d.DriveType + " • " + d.DriveFormat + " • " + FmtBytes(d.AvailableFreeSpace) + " free / " + FmtBytes(d.TotalSize); } } catch { }
                var row = new DockPanel { Margin = new Thickness(0,0,0,6) };
                var open = new Button { Content = "Open", Margin = new Thickness(8,0,0,0) };
                var dn = d.Name;
                open.Click += (_,_) => { try { Process.Start(new ProcessStartInfo("explorer.exe", dn) { UseShellExecute = true }); } catch {} };
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
                row.Children.Add(new TextBlock { Text = "• " + label + " — " + details, Foreground = Brush("#D7E2FF"), TextWrapping = TextWrapping.Wrap });
                usp.Children.Add(row);
            }
        } catch (Exception err) { usp.Children.Add(new TextBlock { Text = "USB scan failed: " + err.Message, Foreground = Brush("#FCA5A5") }); }
        var uRow = new WrapPanel { Margin = new Thickness(0,8,0,0) };
        uRow.Children.Add(ActionButton("Open This PC", (_,_) => { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:MyComputerFolder") { UseShellExecute = true }); } catch {} }));
        uRow.Children.Add(ActionButton("Safely Remove Hardware", (_,_) => { try { Process.Start(new ProcessStartInfo("rundll32.exe", "shell32.dll,Control_RunDLL hotplug.dll") { UseShellExecute = true }); } catch {} }));
        usp.Children.Add(uRow);
        usbDrivesCard.Child = usp;
        ContentPanel.Children.Add(usbDrivesCard);

        if (_devicesLoading == 0)
        {
            _devicesLoading = 1;
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    var t1 = Task.Run(() => DeviceExtras.GetPrinters());
                    var t2 = Task.Run(() => DeviceExtras.GetUsbDevices());
                    var t3 = Task.Run(() => DeviceExtras.GetDisplays());
                    var t4 = Task.Run(() => DeviceExtras.GetProblemDevices());
                    await Task.WhenAll(t1, t2, t3, t4);
                    _printers = t1.Result; _usbDevices = t2.Result; _gpus = t3.Result; _problemDevices = t4.Result;
                    _devicesLoading = 2;
                    if (_currentPage == "Devices, Drivers & Printers") ShowDevices();
                }
                catch { _devicesLoading = 2; }
            }), DispatcherPriority.Background);
        }

        // ---- Printers ----
        var pCard = ConnCard("Printers", "ðŸ–¨", out var pb);
        if (_devicesLoading == 1) pb.Children.Add(new TextBlock { Text = "Loading printers...", Foreground = Brush("#9AA6D4") });
        else if (_printers.Count == 0) pb.Children.Add(new TextBlock { Text = "No printers installed. Connect a USB / network printer, install its driver, then open Printers & scanners.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap });
        else
        {
            foreach (var p in _printers.Take(8))
                pb.Children.Add(new TextBlock { Text = "ðŸ–¨ " + p.Name + (p.Default ? "   âœ” default" : "") + "   -   " + p.Driver + "   -   " + p.Status, Foreground = Brush("#EEF2FF"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        }
        var pr = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        pr.Children.Add(ActionButton("ðŸ–¨ Print test page", (_, _) => { var r = DeviceExtras.PrintTestPage(); Notify("Printer", r, "ðŸ–¨"); MessageBox.Show(r, "GoOS Printers"); }, "#16A34A"));
        pr.Children.Add(ActionButton("âž• Add printer / Printers & scanners", (_, _) => Sys.Open("ms-settings:printers"), "#5566F0"));
        pr.Children.Add(ActionButton("ðŸ”„ Refresh devices", (_, _) => { _devicesLoading = 0; ShowDevices(); }, "#5566F0"));
        pb.Children.Add(pr);
        ContentPanel.Children.Add(pCard);

        // ---- USB & HDMI ----
        var uCard = ConnCard("USB & HDMI (displays)", "ðŸ”Œ", out var ub);
        ub.Children.Add(new TextBlock { Text = "Displays detected: " + DisplayExtras.MonitorCount() + (string.IsNullOrEmpty(string.Join("", _gpus.Select(g => g.Name))) ? "" : "\n" + string.Join("\n", _gpus.Select(g => "ðŸ–¥ " + g.Name + (g.Width > 0 ? "  -  " + g.Width + "x" + g.Height : "")))), Foreground = Brush("#EEF2FF"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var dr = new WrapPanel();
        foreach (var (label, mode) in new[] { ("ðŸ–¥ Extend (HDMI)", "extend"), ("ðŸ–¥ Duplicate", "duplicate"), ("ðŸ–¥ Second screen only", "second"), ("ðŸ–¥ PC screen only", "internal") })
        {
            var m = mode;
            dr.Children.Add(ActionButton(label, (_, _) => { var (ok, msg) = DeviceExtras.SwitchDisplay(m); Notify("Display", msg, "ðŸ–¥", ok ? GoSound.Toggle : GoSound.Error); }, "#5566F0"));
        }
        dr.Children.Add(ActionButton("ðŸªŸ Display settings", (_, _) => Sys.Open("ms-settings:display")));
        ub.Children.Add(dr);
        if (_usbDevices.Count > 0)
        {
            ub.Children.Add(new TextBlock { Text = "USB devices (" + _usbDevices.Count + " present):  " + string.Join(", ", _usbDevices.Take(10).Select(u => u.Name)), Foreground = Brush("#B4C0F0"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        }
        var rem = DeviceExtras.GetRemovableDrives();
        var remRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var d0 in rem)
        {
            var root = d0.Letter + "\\";
            remRow.Children.Add(ActionButton("ðŸ“‚ Open USB " + d0.Letter, (_, _) => Sys.Open(root), "#0E7490"));
        }
        if (remRow.Children.Count > 0) ub.Children.Add(remRow);
        ContentPanel.Children.Add(uCard);

        // ---- Drivers ----
        var dCard = ConnCard("Drivers support", "ðŸ§©", out var db);
        if (_devicesLoading == 1) db.Children.Add(new TextBlock { Text = "Scanning devices...", Foreground = Brush("#9AA6D4") });
        else if (_problemDevices.Count == 0) db.Children.Add(new TextBlock { Text = "âœ” No devices with missing or broken drivers were detected.", Foreground = Brush("#4ADE80"), FontSize = 14.5, FontWeight = FontWeights.SemiBold });
        else
        {
            db.Children.Add(new TextBlock { Text = "Devices needing attention (" + _problemDevices.Count + "):", Foreground = Brush("#FCA5A5"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var p in _problemDevices.Take(12))
                db.Children.Add(new TextBlock { Text = "âš  " + p.Name + (p.Class.Length > 0 ? "   (" + p.Class + ")" : ""), Foreground = Brush("#EEF2FF"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap });
        }
        var drvRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        drvRow.Children.Add(ActionButton("ðŸ” Scan for hardware changes", (_, _) => { DeviceExtras.ScanHardware(); Notify("Drivers", "Hardware scan started (pnputil /scan-devices).", "ðŸ”"); _devicesLoading = 0; ShowDevices(); }, "#16A34A"));
        drvRow.Children.Add(ActionButton("ðŸªŸ Device Manager", (_, _) => Sys.Open("devmgmt.msc")));
        drvRow.Children.Add(ActionButton("â¬† Optional driver updates", (_, _) => Sys.Open("ms-settings:windowsupdate-optionalupdates")));
        drvRow.Children.Add(ActionButton("ðŸ–¨ Windows Update", (_, _) => Sys.Open("ms-settings:windowsupdate")));
        db.Children.Add(drvRow);
        db.Children.Add(new TextBlock { Text = "Offline drivers: put the vendor .inf files in the drivers folder next to GoOS.exe (included in the ISO), right-click the .inf -> Install. GoOS needs administrator rights to install drivers.", Foreground = Brush("#9AA6D4"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        ContentPanel.Children.Add(dCard);
    }

    // ===================== Windows apps & games =====================
    private void ShowWindowsApps()
    {
        SetPage("Windows Apps & Games", "Launch the Windows 10/11 apps and games installed on this PC from GoOS");
        var head = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(ActionButton("ðŸªŸ Microsoft Store", (_, _) => Sys.Open("ms-windows-store:"), "#5566F0"));
        head.Children.Add(ActionButton("âš™ Windows Settings", (_, _) => Sys.Open("ms-settings:")));
        head.Children.Add(ActionButton("🌐 Windows Update", (_, _) => Sys.Open("ms-settings:windowsupdate")));
        head.Children.Add(ActionButton("ðŸ”„ Refresh list", (_, _) => { _winApps = null; ShowWindowsApps(); }));
        ContentPanel.Children.Add(head);
        if (_winApps == null)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "Scanning Start Menu shortcuts...", Foreground = Brush("#9AA6D4"), FontSize = 14 });
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    _winApps = await Task.Run(() => DeviceExtras.GetWindowsApps(240));
                    if (_currentPage == "Windows Apps & Games") ShowWindowsApps();
                }
                catch { _winApps = new List<WindowsAppInfo>(); }
            }), DispatcherPriority.Background);
            return;
        }
        ContentPanel.Children.Add(new TextBlock { Text = _winApps.Count + " Windows apps and games found in the Start Menu. Click any tile to launch it - Windows titles run alongside GoOS and appear in the Esc Guide window switcher.", Foreground = Brush("#67E8F9"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 10) });
        if (_winApps.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "No Start Menu shortcuts were found.", Foreground = Brush("#9AA6D4") });
            return;
        }
        var grid = TileGrid();
        var colors = new[] { "#1D4ED8", "#6D28D9", "#0E7490", "#BE185D", "#4338CA", "#0F766E", "#7C3AED", "#B45309" };
        int i = 0;
        foreach (var app in _winApps)
        {
            var a = app;
            grid.Children.Add(Tile(a.Name, a.Folder, colors[i++ % colors.Length], () =>
            {
                DeviceExtras.LaunchWindowsApp(a);
                Notify("Windows app", "Launching " + a.Name + "...", "ðŸªŸ", null);
            }, 224, 108, "ðŸªŸ", 16));
        }
        ContentPanel.Children.Add(grid);
    }

    // ===================== Android apps & games =====================
    private void ShowAndroidApps()
    {
        SetPage("Android Apps & Games", "Run Android apps and games on GoOS through your Android runtime, emulator or the GoDroid Connect APK");
        if (_androidInfo == null && _androidLoading == 0)
        {
            _androidLoading = 1;
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                try { _androidInfo = await Task.Run(() => AndroidExtras.Detect()); }
                catch { _androidInfo = new AndroidSupportInfo { Summary = "Android detection failed" }; }
                _androidLoading = 2;
                if (_currentPage == "Android Apps & Games") ShowAndroidApps();
            }), DispatcherPriority.Background);
        }
        var info = _androidInfo;
        var card = ConnCard("Android runtime", "ðŸ¤–", out var b);
        b.Children.Add(new TextBlock { Text = (info == null ? "Detecting Android support..." : info.Summary), Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        if (info != null)
        {
            b.Children.Add(new TextBlock { Text = "ADB: " + (info.AdbPath.Length > 0 ? info.AdbPath : "not found") + "\nWindows Subsystem for Android: " + (info.HasWsa ? "installed" : "not detected") + "\nEmulators: " + (info.Emulators.Count > 0 ? string.Join(", ", info.Emulators.Select(e => e.Name)) : "none detected"), Foreground = Brush("#B4C0F0"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        }
        var row = new WrapPanel();
        row.Children.Add(ActionButton("ðŸ“¦ Install APK from file...", (_, _) =>
        {
            var dlg = new OpenFileDialog { Title = "Choose an Android APK", Filter = "Android package (*.apk)|*.apk|All files|*.*" };
            if (dlg.ShowDialog() != true) return;
            var r = AndroidExtras.InstallApk(dlg.FileName, info ?? AndroidExtras.Detect());
            Notify("Android", r.Message, "ðŸ¤–", r.Ok ? GoSound.Purchase : GoSound.Error);
            MessageBox.Show(r.Message, "GoOS Android");
            ShowAndroidApps();
        }, "#16A34A"));
        row.Children.Add(ActionButton("ðŸ“± Get the GoDroid Connect APK", (_, _) => Sys.Open("https://github.com/GoSo-Softweres-Real/goos-website/releases/latest"), "#5566F0"));
        row.Children.Add(ActionButton("ðŸ”„ Detect again", (_, _) => { _androidInfo = null; _androidLoading = 0; ShowAndroidApps(); }));
        row.Children.Add(ActionButton("âš™ Android setup (Windows)", (_, _) => Sys.Open("ms-settings:appsfeatures")));
        b.Children.Add(row);
        b.Children.Add(new TextBlock { Text = "How it works: GoOS installs APKs with ADB when an Android runtime is available (Windows Subsystem for Android with developer ADB, Google Play Games on PC, BlueStacks, LDPlayer, Nox or MEmu) and otherwise hands the APK to the runtime registered in Windows. The GoDroid Connect APK lets Android phones connect to the GoOS 1™ over USB.", Foreground = Brush("#9AA6D4"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        ContentPanel.Children.Add(card);
        if (info != null && info.Emulators.Count > 0)
        {
            var eCard = ConnCard("Installed Android emulators", "ðŸ•¹", out var eb);
            foreach (var (name, exe) in info.Emulators)
            {
                var e = exe; var n = name;
                var er = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                er.Children.Add(ActionButton("▶ Launch " + n, (_, _) => { try { Process.Start(new ProcessStartInfo(e) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); } }, "#5566F0"));
                eb.Children.Add(er);
            }
            ContentPanel.Children.Add(eCard);
        }
    }

    // ===================== gox / gos app handling =====================
    private string GoxAppsDir => Path.Combine(_dataDir, "apps");

    private void EnsureGoxAppsInLibrary()
    {
        try
        {
            if (!Directory.Exists(GoxAppsDir)) return;
            bool changed = false;
            foreach (var dir in Directory.GetDirectories(GoxAppsDir))
            {
                var mf = Path.Combine(dir, "manifest.json");
                if (!File.Exists(mf)) continue;
                GoxManifest? m = null;
                try { m = System.Text.Json.JsonSerializer.Deserialize<GoxManifest>(File.ReadAllText(mf), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }); } catch { }
                if (m == null || string.IsNullOrWhiteSpace(m.Id)) continue;
                var entry = Path.Combine(dir, (string.IsNullOrWhiteSpace(m.Entry) ? "index.html" : m.Entry).Replace('/', '\\'));
                if (!File.Exists(entry)) continue;
                if (_library.Any(g => g.CatalogId == "gox:" + m.Id))
                {
                    var existing = _library.First(g => g.CatalogId == "gox:" + m.Id);
                    if (!File.Exists(existing.Path)) { existing.Path = entry; changed = true; }
                    continue;
                }
                _library.Add(new GameItem { Name = m.Name, Path = entry, Kind = "GoOS App (.gox)", Description = string.IsNullOrEmpty(m.Description) ? "GoOS SDK app v" + m.Version : m.Description, CatalogId = "gox:" + m.Id, Icon = string.IsNullOrEmpty(m.Icon) ? "ðŸ“¦" : m.Icon, Order = _library.Count });
                changed = true;
            }
            if (changed) SaveJson(_libraryFile, _library);
        }
        catch { }
    }

    private void OpenGoxFile(string path, string? displayName = null)
    {
        var (ok, msg, mf, entry) = GoxService.OpenAndExtract(path, GoxAppsDir, displayName ?? "");
        if (!ok || mf == null || entry == null) { PlaySnd(GoSound.Error); MessageBox.Show(msg, "GoOS App Package"); return; }
        EnsureGoxAppsInLibrary();
        PlaySnd(GoSound.Purchase);
        Notify("GoOS app installed", msg, "ðŸ“¦", null);
        ShowFrame(entry, mf.Name);
    }

    private void OpenGoxDialog()
    {
        var dlg = new OpenFileDialog { Title = "Open a GoOS app package", Filter = "GoOS apps (*.gox;*.gos;*.goapp)|*.gox;*.gos;*.goapp|All files|*.*" };
        if (dlg.ShowDialog() == true) OpenGoxFile(dlg.FileName);
    }

    private void PackGoxDialog()
    {
        var folder = new OpenFolderDialog { Title = "Choose the folder with manifest.json", Multiselect = false };
        if (folder.ShowDialog() != true) return;
        var save = new SaveFileDialog { Title = "Save GoOS package", Filter = "GoOS App Package (*.gox)|*.gox", FileName = Path.GetFileName(folder.FolderName.TrimEnd('\\')) + ".gox" };
        if (save.ShowDialog() != true) return;
        var (ok, msg, _) = GoxService.Pack(folder.FolderName, save.FileName);
        PlaySnd(ok ? GoSound.Purchase : GoSound.Error);
        Notify("GoOS SDK packager", msg, "ðŸ“¦", null);
        MessageBox.Show(msg, "GoOS Dev Kit");
    }

    private void CreateGoxTemplateDialog()
    {
        var folder = new OpenFolderDialog { Title = "Where should the SDK project be created?", Multiselect = false };
        if (folder.ShowDialog() != true) return;
        var name = Prompt("New GoOS SDK project", "Project name (a .gox app/game):", "My GoOS Game");
        if (string.IsNullOrWhiteSpace(name)) return;
        var (ok, msg, dir) = GoxService.CreateTemplate(folder.FolderName, name.Trim());
        PlaySnd(ok ? GoSound.Unlock : GoSound.Error);
        Notify("GoOS SDK", msg, "ðŸ› ", null);
        if (ok && dir != null) Sys.Open(dir);
        MessageBox.Show(msg, "GoOS Dev Kit");
    }

    private void HandleExternalFile(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".gox" || ext == ".gos" || ext == ".goapp") OpenGoxFile(path);
            else if (ext == ".apk") { var r = AndroidExtras.InstallApk(path, AndroidExtras.Detect()); Notify("Android", r.Message, "ðŸ¤–", r.Ok ? GoSound.Purchase : GoSound.Error); }
        }
        catch (Exception ex) { Notify("GoOS", "Could not open " + Path.GetFileName(path) + ": " + ex.Message, "âš ", GoSound.Error); }
    }

    // ===================== connectivity extras card (airplane mode, hotspot, rotation) =====================
    private Border BuildNetworkExtrasCard()
    {
        var card = ConnCard("Airplane Mode, Mobile Hotspot & Rotation", "âœˆ", out var b);
        b.Children.Add(new TextBlock
        {
            Text = "Airplane mode: " + (_extras.AirplaneMode ? "ON (Wi-Fi and Bluetooth are off)" : "off") + "   -   Mobile hotspot: " + (_extras.HotspotOn ? "ON (GoOS-Hotspot)" : "off") + "   -   Screen rotation: " + _extras.Rotation + "Â°   -   Auto-rotate: " + (_extras.AutoRotate ? "on" : "off"),
            Foreground = Brush("#DCE4FF"), FontSize = 14.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        var row = new WrapPanel();
        row.Children.Add(ActionButton(_extras.AirplaneMode ? "âœˆ Turn Airplane Mode Off" : "âœˆ Turn Airplane Mode On", async (_, _) => await ToggleAirplaneModeAsync(), _extras.AirplaneMode ? "#D97706" : "#5566F0"));
        row.Children.Add(ActionButton(_extras.HotspotOn ? "ðŸ“¡ Stop Mobile Hotspot" : "ðŸ“¡ Start Mobile Hotspot", async (_, _) => await ToggleHotspotAsync(), _extras.HotspotOn ? "#0E7490" : "#5566F0"));
        row.Children.Add(ActionButton("ðŸ”„ Rotate Screen 90Â°", (_, _) => RotateScreenNext(), "#5566F0"));
        row.Children.Add(ActionButton(_extras.AutoRotate ? "ðŸ” Auto-rotate: On" : "ðŸ” Auto-rotate: Off", (_, _) => ToggleAutoRotate(), _extras.AutoRotate ? "#16A34A" : null));
        b.Children.Add(row);
        var row2 = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        row2.Children.Add(ActionButton("ðŸ“¶ Reset rotation to 0Â°", (_, _) => { _extras.Rotation = 0; _extras.AutoRotate = false; SaveExtras(); var (ok, msg) = DisplayExtras.Rotate(0); Notify("Screen rotation", msg, "ðŸ”„", ok ? GoSound.Toggle : GoSound.Error); if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity(); }));
        row2.Children.Add(ActionButton("ðŸ“± Mobile data / Cellular settings", (_, _) => Sys.Open("ms-settings:network-cellular")));
        b.Children.Add(row2);
        b.Children.Add(new TextBlock { Text = "Airplane mode turns Wi-Fi and Bluetooth radios off/on together. Mobile hotspot uses the adapter's hosted network (falls back to Windows Mobile Hotspot settings). Rotation works on tablets, convertibles and drivers that support orientation changes. Turning radios on/off may need administrator rights.", Foreground = Brush("#9AA6D4"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        return card;
    }

    private async Task ToggleAirplaneModeAsync()
    {
        bool enable = !_extras.AirplaneMode;
        var msg = "";
        await Task.Run(() =>
        {
            ConnectivityService.SetWifiAdapter(!enable);
            ConnectivityService.SetBluetoothRadio(!enable);
        });
        _extras.AirplaneMode = enable;
        SaveExtras();
        await RefreshNetworkAsync();
        msg = enable ? "Airplane mode is ON - Wi-Fi and Bluetooth were turned off." : "Airplane mode is OFF - Wi-Fi and Bluetooth were turned back on.";
        PlaySnd(GoSound.Toggle);
        Notify("Airplane mode", msg, "âœˆ", null);
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private async Task ToggleHotspotAsync()
    {
        bool enable = !_extras.HotspotOn;
        var (ok, msg) = await Task.Run(() => NetworkExtras.SetHotspot(enable));
        if (ok) { _extras.HotspotOn = enable; SaveExtras(); }
        Notify("Mobile hotspot", msg, "ðŸ“¡", ok ? GoSound.Toggle : GoSound.Error);
        if (!ok) MessageBox.Show(msg, "GoOS Mobile Hotspot");
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private void RotateScreenNext()
    {
        int next = (_extras.Rotation + 90) % 360;
        var (ok, msg) = DisplayExtras.Rotate(next);
        _extras.Rotation = ok ? next : 0;
        SaveExtras();
        Notify("Screen rotation", msg, "ðŸ”„", ok ? GoSound.Toggle : GoSound.Error);
        if (!ok) MessageBox.Show(msg, "GoOS Rotation");
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private void ToggleAutoRotate()
    {
        _extras.AutoRotate = !_extras.AutoRotate;
        if (_extras.AutoRotate)
        {
            _extras.Rotation = 0;
            DisplayExtras.Rotate(0);
            Notify("Auto-rotate", "Auto-rotate is on. GoOS keeps the screen upright on tablets and convertibles.", "ðŸ”", GoSound.Toggle);
        }
        else Notify("Auto-rotate", "Auto-rotate is off. Use Rotate Screen 90Â° to set the orientation manually.", "ðŸ”", GoSound.Toggle);
        SaveExtras();
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    // ===================== prompt dialog helper =====================
    private string? Prompt(string title, string prompt, string initial = "", bool password = false)
    {
        var dlg = new PromptDialog(title, prompt, initial, password) { Owner = this };
        return dlg.ShowDialog() == true ? dlg.Result : null;
    }


    private record DesktopAppDef(string Id, string Name, string Icon, string Color, Action Open);

    private List<DesktopAppDef> DesktopApps()
    {
        var list = new List<DesktopAppDef>
        {
            new("goso-store","GoSo Store","🛍","#CC2563EB", () => ShowGoSoStore(true)),
            new("games","Games","🎮","#CC7C3AED", ShowGamesDashboard),
            new("playforge","PlayForge","🕹","#CC0EA5E9", ShowPlayForge),
            new("youtube","YouTube","📺","#CCEF4444", OpenYouTubeApp),
            new("chatgpt","ChatGPT","🤖","#CC10B981", OpenChatGptApp),
            new("settings","Settings","⚙","#CC64748B", ShowSettings),
            new("outlook","Outlook","📧","#CC0078D4", OpenOutlookApp),
            new("copilot","Copilot","✨","#CC9333EA", OpenCopilotApp),
            new("files","GoSo Files","📁","#CCF59E0B", () => ShowGoSoFileManager()),
            new("cloudsoft","CloudSoft","☁","#CC0EA5E9", () => ShowCloudSoft()),
            new("cleanup","Storage Cleanup","🧹","#CC16A34A", () => ShowStorageCleanup()),
            new("phonelink","Link To GoOS","📱","#CC0EA5E9", () => ShowPhoneLink()),
            new("remote","Connect to Desktop","🖥","#CC0284C7", () => ShowRemoteDesktop()),
            new("roblox","Roblox","🎮","#CCDC2626", () => OpenRobloxApp()),
            new("music","Music","🎵","#CC22C55E", ShowMusic),
            new("gamebar","Game Bar","🎯","#CC7C3AED", ToggleGameBar),
            new("pen","Pen","✏","#CC38BDF8", TogglePen),
            new("switchos","Switch OS","💿","#CC2563EB", ShowSwitchOs),
            new("gaminggo","GamingGo","🕹","#CCF59E0B", ShowGamingGo),
            new("family","Family","👨‍👩‍👧","#CC34D399", ShowFamilySettings),
            new("accounts","Switch Accounts","👤","#CC6366F1", ShowAccounts),
            new("quickview","Quick View","⚡","#CC0284C7", () => ShowQuickView()),
            new("antisof","AntiSoft","🛡","#CC0EA5E9", () => ShowAntiSoft()),
            new("cmd","Command Prompt","⌨","#CC334155", () => ShowCommandPrompt()),
            new("taskmgr","Task Manager","📊","#CC475569", () => ShowTaskManager()),
            new("devmgr","Device Manager","🖥","#CC475569", () => ShowDeviceManager()),
            new("health","GoOS Health","❤","#CC16A34A", () => ShowGoOSHealth()),
            new("rewards","GoSo Rewards","🏆","#CCF59E0B", ShowGoSoRewards),
            new("vr","VR Headset","🥽","#CC7C3AED", ShowVrHeadset),
            new("controller","Controller Guide","🎮","#CC2563EB", ShowControllerGuide),
            new("hub","GoSo Hub","🏢","#CC0F766E", () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/GoSo-Softweres-Real") { UseShellExecute = true }); } catch { } ShowGoSoRewards(); }),
            new("docs","Docs & Contact","📞","#CC334155", ShowDocsContact),
        };
        list.AddRange(InstalledDesktopApps());
        return list;
    }

    private IEnumerable<DesktopAppDef> InstalledDesktopApps()
    {
        if (_library == null) yield break;
        foreach (var g in _library.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name)))
        {
            // Show installed store/library apps on desktop background (wallpaper/desktop icons).
            var isStore = !string.IsNullOrWhiteSpace(g.CatalogId) || !string.IsNullOrWhiteSpace(g.Kind);
            if (!isStore) continue;
            var item = g;
            var icon = string.IsNullOrWhiteSpace(item.Icon) ? (string.Equals(item.Kind, "Game", StringComparison.OrdinalIgnoreCase) ? "🎮" : "📦") : item.Icon;
            var color = string.Equals(item.Kind, "Game", StringComparison.OrdinalIgnoreCase) ? "#CC7C3AED" : "#CC2563EB";
            yield return new DesktopAppDef("installed-" + (item.CatalogId ?? item.Name ?? Guid.NewGuid().ToString("N")), item.Name ?? "App", icon, color, () => LaunchGame(item));
        }
    }

    private string? _copiedDesktopAppId;

    private void AddDesktopShortcutForGame(GameItem g)
    {
        if (g == null) return;
        var name = string.IsNullOrWhiteSpace(g.Name) ? "Game" : g.Name.Trim();
        // Ensure there's a group/folder entry so installed apps/games are organized on desktop.
        var folder = _extras.DesktopFolders.FirstOrDefault(f => string.Equals(f.Name, "Installed Games", StringComparison.OrdinalIgnoreCase));
        if (folder == null) { folder = new DesktopFolder { Name = "Installed Games", AppIds = new List<string>() }; _extras.DesktopFolders.Add(folder); }
        var appGroups = _extras.AppGroups.FirstOrDefault(f => string.Equals(f.Name, "Installed Games", StringComparison.OrdinalIgnoreCase));
        if (appGroups == null) { appGroups = new AppFolderGroup { Name = "Installed Games", AppIds = new List<string>() }; _extras.AppGroups.Add(appGroups); }
        var gc = _extras.GameCollections.FirstOrDefault(x => string.Equals(x.Name, "Installed Games", StringComparison.OrdinalIgnoreCase));
        if (gc == null) { gc = new GameCollection { Name = "Installed Games", GameNames = new List<string>() }; _extras.GameCollections.Add(gc); }
        if (!gc.GameNames.Contains(name, StringComparer.OrdinalIgnoreCase)) gc.GameNames.Add(name);
        SaveExtras();
    }

    private void RenderDesktopIcons()
    {
        if (DesktopIconsPanel == null) return;
        DesktopIconsPanel.Children.Clear();
        DesktopIconsPanel.Background = Brushes.Transparent;
        DesktopIconsPanel.ContextMenu = BuildDesktopContextMenu();
        var apps = DesktopApps();
        var inFolder = new HashSet<string>(_extras.DesktopFolders.SelectMany(f => f.AppIds), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in _extras.DesktopFolders.ToList())
        {
            var f = folder;
            var btn = MakeDesktopIconButton("📂", f.Name, "#CC334155");
            btn.AllowDrop = true;
            btn.Click += (_,_) => OpenDesktopFolder(f);
            btn.Drop += (_, e) => { if (e.Data.GetData(DataFormats.StringFormat) is string id) { AddAppToFolder(f, id); e.Handled=true; } };
            btn.DragOver += (_, e) => { if (e.Data.GetDataPresent(DataFormats.StringFormat)) e.Effects = DragDropEffects.Move; e.Handled=true; };
            btn.ContextMenu = BuildFolderContextMenu(f);
            DesktopIconsPanel.Children.Add(btn);
        }
        foreach (var app in apps.Where(a => !inFolder.Contains(a.Id)))
        {
            var a = app;
            var btn = MakeDesktopIconButton(a.Icon, a.Name, a.Color);
            btn.Tag = a.Id;
            btn.Click += (_,_) => a.Open();
            btn.MouseMove += (s,e) => {
                if (e.LeftButton == MouseButtonState.Pressed && s is Button b && b.Tag is string id)
                    DragDrop.DoDragDrop(b, new DataObject(DataFormats.StringFormat, id), DragDropEffects.Move);
            };
            btn.AllowDrop = true;
            btn.Drop += (_, e) => {
                if (e.Data.GetData(DataFormats.StringFormat) is string draggedId && !string.Equals(draggedId, a.Id, StringComparison.OrdinalIgnoreCase))
                { CreateDesktopFolder(a.Id, draggedId); e.Handled = true; }
            };
            btn.DragOver += (_, e) => { if (e.Data.GetDataPresent(DataFormats.StringFormat)) e.Effects = DragDropEffects.Move; e.Handled=true; };
            btn.ContextMenu = BuildDesktopIconContextMenu(a);
            DesktopIconsPanel.Children.Add(btn);
        }
    }

    private ContextMenu BuildDesktopContextMenu()
    {
        var cm = new ContextMenu();
        var paste = new MenuItem { Header = "Paste", IsEnabled = !string.IsNullOrWhiteSpace(_copiedDesktopAppId) };
        paste.Click += (_,_) => PasteDesktopApp();
        var newFolder = new MenuItem { Header = "New folder" };
        newFolder.Click += (_,_) => { _extras.DesktopFolders.Add(new DesktopFolder { Name = "New Folder", AppIds = new List<string>() }); SaveExtras(); RenderDesktopIcons(); };
        var refresh = new MenuItem { Header = "Refresh" };
        refresh.Click += (_,_) => RenderDesktopIcons();
        cm.Items.Add(paste); cm.Items.Add(newFolder); cm.Items.Add(refresh);
        return cm;
    }

    private ContextMenu BuildDesktopIconContextMenu(DesktopAppDef app)
    {
        var cm = new ContextMenu();
        var open = new MenuItem { Header = "Open" }; open.Click += (_,_) => app.Open();
        var copy = new MenuItem { Header = "Copy" }; copy.Click += (_,_) => { _copiedDesktopAppId = app.Id; Notify("Desktop", app.Name + " copied.", "📋"); };
        var paste = new MenuItem { Header = "Paste", IsEnabled = !string.IsNullOrWhiteSpace(_copiedDesktopAppId) }; paste.Click += (_,_) => PasteDesktopApp();
        var createGroup = new MenuItem { Header = "Create group/folder (GUI)..." };
        createGroup.Click += (_,_) => {
            var name = PromptText("Create Group/Folder", "Name for game/app group or folder:", app.Name + " Group");
            if (string.IsNullOrWhiteSpace(name)) return;
            _extras.DesktopFolders.Add(new DesktopFolder { Name = name.Trim(), AppIds = new List<string>{ app.Id } });
            _extras.AppGroups.Add(new AppFolderGroup { Name = name.Trim(), AppIds = new List<string>{ app.Id } });
            _extras.GameCollections.Add(new GameCollection { Name = name.Trim(), GameNames = new List<string>{ app.Name } });
            SaveExtras(); RenderDesktopIcons();
            Notify("Desktop", "Created group/folder: " + name.Trim(), "📁");
        };
        var addToFolder = new MenuItem { Header = "Add to new folder" }; addToFolder.Click += (_,_) => { _extras.DesktopFolders.Add(new DesktopFolder { Name = "Folder", AppIds = new List<string>{ app.Id } }); SaveExtras(); RenderDesktopIcons(); };
        cm.Items.Add(open);
        cm.Items.Add(new Separator());
        cm.Items.Add(copy);
        cm.Items.Add(paste);
        cm.Items.Add(new Separator());
        cm.Items.Add(createGroup);
        cm.Items.Add(addToFolder);
        return cm;
    }

    private ContextMenu BuildFolderContextMenu(DesktopFolder folder)
    {
        var cm = new ContextMenu();
        var open = new MenuItem { Header = "Open folder" }; open.Click += (_,_) => OpenDesktopFolder(folder);
        var rename = new MenuItem { Header = "Rename" }; rename.Click += (_,_) => { var n = Prompt("Rename folder","Folder name:", folder.Name, false); if(!string.IsNullOrWhiteSpace(n)){ folder.Name=n.Trim(); SaveExtras(); RenderDesktopIcons(); } };
        var del = new MenuItem { Header = "Delete folder" }; del.Click += (_,_) => { _extras.DesktopFolders.Remove(folder); SaveExtras(); RenderDesktopIcons(); };
        cm.Items.Add(open); cm.Items.Add(rename); cm.Items.Add(del);
        return cm;
    }

    private void PasteDesktopApp()
    {
        if (string.IsNullOrWhiteSpace(_copiedDesktopAppId)) return;
        // if copied app is in a folder, copy it into a new folder (desktop "duplicate" shortcut)
        var folder = _extras.DesktopFolders.FirstOrDefault(f => f.AppIds.Contains(_copiedDesktopAppId, StringComparer.OrdinalIgnoreCase));
        if (folder != null)
        {
            // create new folder containing the copied app (visible duplicate)
            _extras.DesktopFolders.Add(new DesktopFolder { Name = "Folder", AppIds = new List<string>{ _copiedDesktopAppId } });
            SaveExtras(); RenderDesktopIcons();
            Notify("Desktop", "Pasted into a new folder.", "📋");
            return;
        }
        // not in folder: create a folder as a visible "paste" result
        _extras.DesktopFolders.Add(new DesktopFolder { Name = "Folder", AppIds = new List<string>{ _copiedDesktopAppId } });
        SaveExtras(); RenderDesktopIcons();
        Notify("Desktop", "Pasted as folder shortcut.", "📋");
    }

    private Button MakeDesktopIconButton(string icon, string name, string color)
    {
        var btn = new Button { Style = (Style)FindResource("TrayButton"), Width = 88, Height = 86, Margin = new Thickness(4), ToolTip = name, AllowDrop = true };
        var sp = new StackPanel();
        var border = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = Brush(color) };
        border.Child = new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(border);
        sp.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,6,0,0), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        btn.Content = sp;
        return btn;
    }

    private void CreateDesktopFolder(string targetId, string draggedId)
    {
        var apps = DesktopApps();
        var target = apps.FirstOrDefault(a => a.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase));
        var dragged = apps.FirstOrDefault(a => a.Id.Equals(draggedId, StringComparison.OrdinalIgnoreCase));
        if (target == null || dragged == null) return;
        var existing = _extras.DesktopFolders.FirstOrDefault(f => f.AppIds.Contains(targetId, StringComparer.OrdinalIgnoreCase));
        if (existing != null) { AddAppToFolder(existing, draggedId); return; }
        var folder = new DesktopFolder { Name = "Folder", AppIds = new List<string>{ targetId, draggedId } };
        _extras.DesktopFolders.Add(folder);
        SaveExtras();
        RenderDesktopIcons();
        Notify("Folder", "Created folder. Drag more apps onto it.", "📂");
    }

    private void AddAppToFolder(DesktopFolder folder, string appId)
    {
        if (folder.AppIds.Contains(appId, StringComparer.OrdinalIgnoreCase)) return;
        foreach (var f in _extras.DesktopFolders) f.AppIds.RemoveAll(x => x.Equals(appId, StringComparison.OrdinalIgnoreCase));
        folder.AppIds.Add(appId);
        _extras.DesktopFolders.RemoveAll(f => f.AppIds.Count == 0);
        SaveExtras();
        RenderDesktopIcons();
    }

    private void OpenDesktopFolder(DesktopFolder folder)
    {
        var apps = DesktopApps();
        var win = new Window { Title = folder.Name, Width = 420, Height = 320, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#0F1735") };
        var root = new StackPanel { Margin = new Thickness(16) };
        var nameBox = new TextBox { Text = folder.Name, Margin = new Thickness(0,0,0,10) };
        nameBox.TextChanged += (_,_) => { folder.Name = nameBox.Text; SaveExtras(); RenderDesktopIcons(); };
        root.Children.Add(new TextBlock { Text = "Folder name", Foreground = Brushes.White, Margin = new Thickness(0,0,0,4) });
        root.Children.Add(nameBox);
        var wrap = new WrapPanel();
        void RenderFolder()
        {
            wrap.Children.Clear();
            foreach (var id in folder.AppIds.ToList())
            {
                var app = apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (app == null) continue;
                var b = MakeDesktopIconButton(app.Icon, app.Name, app.Color);
                b.Click += (_,_) => app.Open();
                b.MouseRightButtonUp += (_,_) => { folder.AppIds.RemoveAll(x=>x.Equals(id,StringComparison.OrdinalIgnoreCase)); if(folder.AppIds.Count==0){ _extras.DesktopFolders.Remove(folder); SaveExtras(); RenderDesktopIcons(); win.Close(); return; } SaveExtras(); RenderDesktopIcons(); RenderFolder(); };
                wrap.Children.Add(b);
            }
        }
        RenderFolder();
        root.Children.Add(wrap);
        root.Children.Add(new TextBlock { Text = "Tip: drag an app icon onto another app/folder on desktop to group. Right-click an app here to remove from folder.", Foreground = Brush("#A9B6E6"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,12,0,0) });
        win.Content = root;
        win.Show();
    }

    private void ApplyWallpaper()
    {
        var name = _extras.WallpaperName ?? "GoOS Wave";
        Brush bg = name switch
        {
            "Light Blue" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#E0F2FE"), (Color)ColorConverter.ConvertFromString("#38BDF8"), 45),
            "Dark Blue" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#050B1C"), (Color)ColorConverter.ConvertFromString("#1D4ED8"), 45),
            "Light Purple" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#F3E8FF"), (Color)ColorConverter.ConvertFromString("#A855F7"), 45),
            "Dark Purple" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#14062B"), (Color)ColorConverter.ConvertFromString("#6D28D9"), 45),
            "Midnight" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#0B1020"), (Color)ColorConverter.ConvertFromString("#1E293B"), 45),
            "Sunset" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#3B0764"), (Color)ColorConverter.ConvertFromString("#EA580C"), 45),
            "Ocean" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#082F49"), (Color)ColorConverter.ConvertFromString("#0EA5E9"), 45),
            "Forest" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#052E16"), (Color)ColorConverter.ConvertFromString("#22C55E"), 45),
            "Neon" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#111827"), (Color)ColorConverter.ConvertFromString("#DB2777"), 45),
            "Light" => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"), (Color)ColorConverter.ConvertFromString("#93C5FD"), 45),
            _ => new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#173A9A"), (Color)ColorConverter.ConvertFromString("#6D28D9"), 45)
        };
        if (bg is LinearGradientBrush lgb) lgb.Freeze();
        Wallpaper.Background = bg;
        var flat = name == "Light Blue" || name == "Dark Blue" || name == "Light Purple" || name == "Dark Purple";
        foreach (UIElement child in Wallpaper.Children) { try { child.Opacity = flat ? 0 : 1; } catch { } }
    }
    // ===================== CloudSoft cloud storage =====================
    private string CloudSoftFolderPath()
    {
        var p = (_extras.CloudSoftFolder ?? "").Trim();
        if (string.IsNullOrWhiteSpace(p)) p = Path.Combine(_root, "CloudSoft");
        return p;
    }

    private string CloudSoftBackupFolder() => Path.Combine(CloudSoftFolderPath(), "GoOS-Backup");

    private static long DirBytes(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => { try { return f.Length; } catch { return 0; } });
        }
        catch { return 0; }
    }

    private static string FmtBytes(long b)
    {
        if (b >= 1024L * 1024 * 1024) return (b / 1024.0 / 1024 / 1024).ToString("0.00") + " GB";
        if (b >= 1024L * 1024) return (b / 1024.0 / 1024).ToString("0.0") + " MB";
        if (b >= 1024) return (b / 1024.0).ToString("0.0") + " KB";
        return b + " B";
    }

    private void CloudSoftSync(bool restore)
    {
        try
        {
            var cloud = CloudSoftFolderPath();
            var backup = CloudSoftBackupFolder();
            if (restore)
            {
                if (!Directory.Exists(backup) || Directory.GetFiles(backup).Length == 0)
                {
                    MessageBox.Show("No CloudSoft backup found at:\n" + backup, "CloudSoft");
                    return;
                }
                if (MessageBox.Show("Restore GoOS data from CloudSoft?\nThis overwrites your current local data files.", "CloudSoft", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            Directory.CreateDirectory(restore ? _dataDir : backup);
            int copied = 0; long bytes = 0;
            var src = restore ? backup : _dataDir;
            var dst = restore ? _dataDir : backup;
            foreach (var f in Directory.GetFiles(src))
            {
                var name = Path.GetFileName(f);
                if (!restore && name.Equals("extras.json", StringComparison.OrdinalIgnoreCase)) { /* include extras too */ }
                var target = Path.Combine(dst, name);
                File.Copy(f, target, true);
                copied++; try { bytes += new FileInfo(target).Length; } catch { }
            }
            if (!restore) { _extras.CloudSoftLastSync = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); SaveExtras(); }
            Notify("CloudSoft", (restore ? "Restored " : "Synced ") + copied + " files (" + FmtBytes(bytes) + ").", "☁", GoSound.Notify);
            ShowCloudSoft();
        }
        catch (Exception ex) { MessageBox.Show("CloudSoft sync failed: " + ex.Message, "CloudSoft"); }
    }

    private void ShowCloudSoft()
    {
        SetPage("CloudSoft", "Cloud storage by GoSo - sync your GoOS data to your CloudSoft folder");
        var cloud = CloudSoftFolderPath();
        try { Directory.CreateDirectory(cloud); } catch { }
        long used = DirBytes(cloud);
        int fileCount = 0;
        try { if (Directory.Exists(cloud)) fileCount = Directory.GetFiles(cloud, "*", SearchOption.AllDirectories).Length; } catch { }

        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "☁  CloudSoft Storage", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Cloud storage for GoOS saves, settings and library backups.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Cloud folder: " + cloud, Foreground = Brush("#EEF2FF"), FontSize = 14, TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Used: " + FmtBytes(used) + "   •   Files: " + fileCount + "   •   Last sync: " + (string.IsNullOrWhiteSpace(_extras.CloudSoftLastSync) ? "Never" : _extras.CloudSoftLastSync), Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 6, 0, 12) });

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton("🔄 Sync GoOS to CloudSoft", (_, _) => CloudSoftSync(false), "#2563EB"));
        row.Children.Add(ActionButton("⬇ Restore from CloudSoft", (_, _) => CloudSoftSync(true), "#5566F0"));
        row.Children.Add(ActionButton("📂 Open Cloud Folder", (_, _) => { try { Directory.CreateDirectory(cloud); OpenFolder(cloud); } catch (Exception ex) { MessageBox.Show(ex.Message, "CloudSoft"); } }));
        row.Children.Add(ActionButton("✏ Change Folder", (_, _) =>
        {
            try
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose CloudSoft folder" };
                if (dlg.ShowDialog() == true) { _extras.CloudSoftFolder = dlg.FolderName; SaveExtras(); ShowCloudSoft(); }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "CloudSoft"); }
        }));
        row.Children.Add(ActionButton("🧹 Clean Cloud Temp", (_, _) =>
        {
            long freed = 0; int n = 0;
            try
            {
                if (Directory.Exists(cloud))
                    foreach (var f in Directory.GetFiles(cloud, "*", SearchOption.AllDirectories))
                    {
                        var e = Path.GetExtension(f).ToLowerInvariant();
                        if (e == ".tmp" || e == ".log" || e == ".part")
                        {
                            try { var len = new FileInfo(f).Length; File.Delete(f); freed += len; n++; } catch { }
                        }
                    }
            }
            catch { }
            Notify("CloudSoft", "Cleaned " + n + " temp files, freed " + FmtBytes(freed) + ".", "🧹", GoSound.Notify);
            ShowCloudSoft();
        }));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock { Text = "CloudSoft files", Foreground = Brush("#EEF2FF"), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 6) });
        if (!Directory.Exists(cloud) || Directory.GetFiles(cloud, "*", SearchOption.AllDirectories).Length == 0)
            sp.Children.Add(new TextBlock { Text = "No CloudSoft files yet. Click Sync to upload your GoOS data.", Foreground = Brush("#9AA6D4"), FontSize = 14 });
        else
            foreach (var f in Directory.GetFiles(cloud, "*", SearchOption.AllDirectories).OrderBy(x => x).Take(200))
            {
                var rel = Path.GetRelativePath(cloud, f);
                long len = 0; try { len = new FileInfo(f).Length; } catch { }
                sp.Children.Add(new TextBlock { Text = "☁  " + rel + "  •  " + FmtBytes(len), Foreground = Brush("#D7E2FF"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2) });
            }
        ContentPanel.Children.Add(sp);
    }

    // ===================== storage cleanup =====================
    private void ShowStorageCleanup()
    {
        SetPage("Storage Cleanup", "Free up space on your USB/drive - GoOS clean up utility");
        var data = _dataDir;
        var games = Path.Combine(_root, "games");
        var cloud = CloudSoftFolderPath();
        long dataSize = DirBytes(data), gamesSize = DirBytes(games), cloudSize = DirBytes(cloud);

        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        sp.Children.Add(new TextBlock { Text = "🧹  Clean Up for Space", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Scan and remove temporary files, logs and old chat data from GoOS.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "GoOS data: " + FmtBytes(dataSize) + "   •   Games: " + FmtBytes(gamesSize) + "   •   CloudSoft: " + FmtBytes(cloudSize), Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 0, 0, 14) });

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton("🧹 Clean Temp & Logs", (_, _) =>
        {
            long freed = 0; int n = 0;
            var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".tmp", ".log", ".bak", ".old", ".part" };
            foreach (var dir in new[] { data, games, cloud })
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        if (!exts.Contains(Path.GetExtension(f))) continue;
                        try { var len = new FileInfo(f).Length; File.Delete(f); freed += len; n++; } catch { }
                    }
                }
                catch { }
            }
            Notify("Storage Cleanup", "Removed " + n + " files, freed " + FmtBytes(freed) + ".", "🧹", GoSound.Notify);
            ShowStorageCleanup();
        }, "#2563EB"));
        row.Children.Add(ActionButton("💬 Clear Chat History", (_, _) =>
        {
            try
            {
                long freed = 0;
                if (File.Exists(_chatFile)) { freed = new FileInfo(_chatFile).Length; File.Delete(_chatFile); }
                Notify("Storage Cleanup", "Chat history cleared, freed " + FmtBytes(freed) + ".", "🧹", GoSound.Notify);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Storage Cleanup"); }
            ShowStorageCleanup();
        }));
        row.Children.Add(ActionButton("📦 Clear Library Cache", (_, _) =>
        {
            try
            {
                long freed = 0; int n = 0;
                if (Directory.Exists(_dataDir))
                    foreach (var f in Directory.GetFiles(_dataDir, "*.cache"))
                    { try { freed += new FileInfo(f).Length; File.Delete(f); n++; } catch { } }
                Notify("Storage Cleanup", "Removed " + n + " cache files, freed " + FmtBytes(freed) + ".", "🧹", GoSound.Notify);
            }
            catch { }
            ShowStorageCleanup();
        }));
        row.Children.Add(ActionButton("📂 Open Data Folder", (_, _) => OpenFolder(data)));
        row.Children.Add(ActionButton("🔄 Rescan", (_, _) => ShowStorageCleanup()));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock { Text = "Largest items", Foreground = Brush("#EEF2FF"), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) });
        try
        {
            if (Directory.Exists(_dataDir))
                foreach (var f in Directory.GetFiles(_dataDir).OrderByDescending(f => { try { return new FileInfo(f).Length; } catch { return 0; } }).Take(15))
                {
                    long len = 0; try { len = new FileInfo(f).Length; } catch { }
                    sp.Children.Add(new TextBlock { Text = "•  " + Path.GetFileName(f) + "  —  " + FmtBytes(len), Foreground = Brush("#D7E2FF"), FontSize = 13, Margin = new Thickness(0, 2, 0, 2) });
                }
        }
        catch { }
        ContentPanel.Children.Add(sp);
    }

    private void ShowGoSoFileManager() => ShowGoSoFileManagerPath(null);
    private void ShowGoSoFileManagerPath(string? startPath)
    {
        SetPage("GoSo Files", "File manager by GoSo - browse, open, copy, paste, and manage files");
        var root = new StackPanel { Margin = new Thickness(0,0,0,20) };
        var pathBox = new TextBox { MinWidth = 520, Margin = new Thickness(0,0,8,0), Text = startPath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        var list = new StackPanel();
        void LoadDir(string dir)
        {
            list.Children.Clear();
            try
            {
                if (!Directory.Exists(dir)) { list.Children.Add(new TextBlock{Text="Folder not found.", Foreground=Brush("#FCA5A5")}); return; }
                pathBox.Text = dir;
                var up = Directory.GetParent(dir);
                var top = new WrapPanel { Margin = new Thickness(0,0,0,8) };
                if (up != null) top.Children.Add(ActionButton("Up", (_,_) => LoadDir(up.FullName)));
                top.Children.Add(ActionButton("Home", (_,_) => LoadDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
                top.Children.Add(ActionButton("USB/GoOS", (_,_) => { var d = Path.GetPathRoot(AppContext.BaseDirectory) ?? @"C:\"; LoadDir(d); }));
                top.Children.Add(ActionButton("Documents", (_,_) => LoadDir(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))));
                top.Children.Add(ActionButton("Downloads", (_,_) => LoadDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))));
                top.Children.Add(ActionButton("Refresh", (_,_) => LoadDir(pathBox.Text)));
                top.Children.Add(ActionButton("New Folder", (_,_) => { var name = PromptText("Create Folder","Folder name:","New folder"); if(string.IsNullOrWhiteSpace(name)) return; try{ Directory.CreateDirectory(System.IO.Path.Combine(pathBox.Text,name.Trim())); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } } , "#16A34A"));
                top.Children.Add(ActionButton("Paste", (_,_) => { try { if(string.IsNullOrWhiteSpace(_copiedFilePath) || !File.Exists(_copiedFilePath)) { MessageBox.Show("Nothing to paste."); return; } var dest = System.IO.Path.Combine(pathBox.Text, System.IO.Path.GetFileName(_copiedFilePath)); if(_copiedFileIsCut) { File.Move(_copiedFilePath, dest, true); _copiedFilePath=""; _copiedFileIsCut=false; } else { File.Copy(_copiedFilePath, dest, true); } LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } }, "#334155"));
                list.Children.Add(top);

                foreach (var d in Directory.GetDirectories(dir).OrderBy(x=>x))
                {
                    var name = System.IO.Path.GetFileName(d);
                    var row = new DockPanel { Margin = new Thickness(0,2,0,2) };
                    var btn = new Button { Style=(Style)FindResource("LauncherRow"), Content = "📁  " + name, HorizontalContentAlignment=HorizontalAlignment.Left };
                    var dd = d;
                    btn.Click += (_,_) => LoadDir(dd);
                    var cm = new ContextMenu();
                    var openMi = new MenuItem { Header = "Open" }; openMi.Click += (_,_) => LoadDir(dd);
                    var copyMi = new MenuItem { Header = "Copy path" }; copyMi.Click += (_,_) => { try { Clipboard.SetText(dd); } catch { } };
                    var delMi = new MenuItem { Header = "Delete folder" }; delMi.Click += (_,_) => { if(MessageBox.Show("Delete folder "+name+"?","GoSo Files",MessageBoxButton.YesNo)==MessageBoxResult.Yes){ try{ Directory.Delete(dd,true); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message);} } };
                    var newMi = new MenuItem { Header = "Create folder here" }; newMi.Click += (_,_) => { var nm = PromptText("Create Folder","Folder name:","New folder"); if(string.IsNullOrWhiteSpace(nm)) return; try{ Directory.CreateDirectory(System.IO.Path.Combine(dd,nm.Trim())); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } };
                    cm.Items.Add(openMi); cm.Items.Add(copyMi); cm.Items.Add(newMi); cm.Items.Add(delMi); btn.ContextMenu = cm;
                    row.Children.Add(btn);
                    list.Children.Add(row);
                }
                foreach (var f in Directory.GetFiles(dir).OrderBy(x=>x))
                {
                    var name = System.IO.Path.GetFileName(f);
                    var row = new Grid { Margin = new Thickness(0,2,0,2) };
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                    var open = new Button { Style=(Style)FindResource("LauncherRow"), Content = "📄  " + name, HorizontalContentAlignment=HorizontalAlignment.Left };
                    var ff=f;
                    open.Click += (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ff){UseShellExecute=true}); } catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } };
                    var cm = new ContextMenu();
                    var openMi = new MenuItem { Header = "Open" }; openMi.Click += (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ff){UseShellExecute=true}); } catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } };
                    var copyMi = new MenuItem { Header = "Copy" }; copyMi.Click += (_,_) => { _copiedFilePath = ff; _copiedFileIsCut = false; Notify("GoSo Files", "Copied " + name, "📄"); };
                    var cutMi = new MenuItem { Header = "Cut" }; cutMi.Click += (_,_) => { _copiedFilePath = ff; _copiedFileIsCut = true; Notify("GoSo Files", "Cut " + name, "✂"); };
                    var pasteMi = new MenuItem { Header = "Paste" }; pasteMi.Click += (_,_) => { try { if(string.IsNullOrWhiteSpace(_copiedFilePath) || !File.Exists(_copiedFilePath)) { MessageBox.Show("Nothing to paste."); return; } var dest = System.IO.Path.Combine(pathBox.Text, System.IO.Path.GetFileName(_copiedFilePath)); if(_copiedFileIsCut) { File.Move(_copiedFilePath, dest, true); _copiedFilePath=""; _copiedFileIsCut=false; } else { File.Copy(_copiedFilePath, dest, true); } LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } };
                    var newMi = new MenuItem { Header = "Create folder" }; newMi.Click += (_,_) => { var nm = PromptText("Create Folder","Folder name:","New folder"); if(string.IsNullOrWhiteSpace(nm)) return; try{ Directory.CreateDirectory(System.IO.Path.Combine(pathBox.Text,nm.Trim())); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message,"GoSo Files"); } };
                    var delMi = new MenuItem { Header = "Delete" }; delMi.Click += (_,_) => { if(MessageBox.Show("Delete "+name+"?","GoSo Files",MessageBoxButton.YesNo)==MessageBoxResult.Yes){ try{ File.Delete(ff); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message);} } };
                    cm.Items.Add(openMi); cm.Items.Add(copyMi); cm.Items.Add(cutMi); cm.Items.Add(pasteMi); cm.Items.Add(newMi); cm.Items.Add(delMi); open.ContextMenu = cm;
                    row.Children.Add(open);
                    var del = new Button { Content="Delete", Style=(Style)FindResource("SmallPillButton"), Margin=new Thickness(8,0,0,0)};
                    del.Click += (_,_) => { if(MessageBox.Show("Delete "+name+"?","GoSo Files",MessageBoxButton.YesNo)==MessageBoxResult.Yes){ try{ File.Delete(ff); LoadDir(pathBox.Text);} catch(Exception ex){ MessageBox.Show(ex.Message);} } };
                    Grid.SetColumn(del,1); row.Children.Add(del);
                    list.Children.Add(row);
                }
            }
            catch (Exception ex) { list.Children.Add(new TextBlock{Text=ex.Message, Foreground=Brush("#FCA5A5"), TextWrapping=TextWrapping.Wrap}); }
        }
        var topBar = new DockPanel { Margin = new Thickness(0,0,0,10) };
        var go = ActionButton("Open", (_,_) => LoadDir(pathBox.Text), "#5566F0");
        DockPanel.SetDock(go, Dock.Right);
        topBar.Children.Add(go);
        topBar.Children.Add(pathBox);
        root.Children.Add(topBar);
        root.Children.Add(list);
        ContentPanel.Children.Clear();
        ContentPanel.Children.Add(new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        LoadDir(pathBox.Text);
    }

    private void ShowGoSoRewards()
    {
        SetPage("GoSo Rewards", "Earn and redeem GoSo Rewards");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoSo Rewards", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Earn points for playing games, using GoOS daily, and shopping in GoSo Store. Redeem for themes, apps, games, and perks.", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        int points = _extras.GoSoRewardsPoints + (_extras.OwnedPremium?.Count ?? 0) * 25 + (_library?.Count ?? 0) * 10;
        sp.Children.Add(new TextBlock { Text = "Points: " + points, Foreground = Brush("#FDE68A"), FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0,0,0,10) });
        foreach (var perk in new[] { "100 pts - GoOS Theme Pack", "250 pts - Store discount", "500 pts - Premium game perk", "1000 pts - GoOS Pro badge" })
            sp.Children.Add(new TextBlock { Text = "• " + perk, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,2,0,2) });
        sp.Children.Add(ActionButton("Redeem 100 pts (theme)", (_,_) => { _extras.GoSoRewardsPoints = Math.Max(0, _extras.GoSoRewardsPoints + 100); SaveExtras(); Notify("GoSo Rewards","Reward redeemed (demo).","🏆"); ShowGoSoRewards(); }, "#16A34A"));
        card.Child = sp; ContentPanel.Children.Add(card);
    }

    private void ShowVrHeadset()
    {
        SetPage("VR Headset", "VR headset support and setup");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "VR Headset Support", Foreground = Brush("#EEF2FF"), FontSize = 24, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Connect a VR headset (USB/DisplayPort/HDMI/Bluetooth as supported by your PC). GoOS can launch VR-ready games/apps and show controller guidance.", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Status: " + (_extras.VrHeadsetEnabled ? "Enabled" : "Disabled"), Foreground = Brush("#FDE68A"), Margin = new Thickness(0,0,0,8) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton(_extras.VrHeadsetEnabled ? "Disable VR" : "Enable VR", (_,_) => { _extras.VrHeadsetEnabled = !_extras.VrHeadsetEnabled; SaveExtras(); ShowVrHeadset(); }, "#2563EB"));
        row.Children.Add(ActionButton("Open Controller Guide", (_,_) => ShowControllerGuide(), "#7C3AED"));
        sp.Children.Add(row);
        card.Child = sp; ContentPanel.Children.Add(card);
    }

    private void ShowControllerGuide()
    {
        SetPage("Controller Guide", "Xbox / PS4 / PS5 / Bluetooth controller icons");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Controller Guide Buttons", Foreground = Brush("#EEF2FF"), FontSize = 24, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Supported: Xbox, PlayStation 4, PlayStation 5, generic Bluetooth controllers. Use on-screen keyboard for search bars when using controller.", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        void line(string name, string icons){ sp.Children.Add(new TextBlock { Text = name + ": " + icons, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,3,0,3), TextWrapping = TextWrapping.Wrap }); }
        line("Xbox", "A Ⓐ  B Ⓑ  X ⒳  Y Ⓨ  LB  RB  LT  RT  View ⧉  Menu ≡  LS  RS  D-Pad ↑↓←→  Xbox ⊞");
        line("PS5 / PS4", "Cross ✕  Circle ○  Square □  Triangle △  L1  R1  L2  R2  Create/Share  Options  L3  R3  D-Pad ↑↓←→  PS");
        line("Bluetooth/Generic", "A/B/X/Y or 1/2/3/4  Shoulder L/R  Trigger L/R  Select  Start  Home  D-Pad ↑↓←→");
        sp.Children.Add(new TextBlock { Text = "Search bars: press the keyboard icon / OSK button to open on-screen keyboard; controller can navigate and type.", Foreground = Brush("#93C5FD"), Margin = new Thickness(0,10,0,0), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(ActionButton("Open On-Screen Keyboard", (_,_) => ToggleOsk(), "#16A34A"));
        card.Child = sp; ContentPanel.Children.Add(card);
    }


    private void ShowDocsContact()
    {
        SetPage("Docs & Contact", "GoSo Softwere's Inc. docs and contact");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Docs & Contact", Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "GoSo Softwere's Inc. | Owner/Dev/Admin: GoSo-Softwere-Real", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,6,0,12) });
        foreach (var line in new[] {
            "Docs: https://goso-softweres-real.github.io/goos-website/release-support-center.html",
            "Website: https://goso-softweres-real.github.io/goos-website/",
            "GoOS Repo: https://github.com/GoSo-Softweres-Real/goos-website",
            "Android Repo: https://github.com/GoSo-Softweres-Real/GoSo-Android",
            "Support Issues: https://github.com/GoSo-Softweres-Real/goos-website/issues",
            "Android Issues: https://github.com/GoSo-Softweres-Real/GoSo-Android/issues",
            "Copyright © 2026 GoSo Softwere's Inc. All rights reserved."
        }) sp.Children.Add(new TextBlock { Text = line, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,3,0,3), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        row.Children.Add(ActionButton("Open Website", (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://goso-softweres-real.github.io/goos-website/") { UseShellExecute = true }); } catch {} }, "#2563EB"));
        row.Children.Add(ActionButton("Open Docs", (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://goso-softweres-real.github.io/goos-website/release-support-center.html") { UseShellExecute = true }); } catch {} }, "#0EA5E9"));
        row.Children.Add(ActionButton("Open Android Repo", (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/GoSo-Softweres-Real/GoSo-Android") { UseShellExecute = true }); } catch {} }, "#16A34A"));
        sp.Children.Add(row);
        card.Child = sp; ContentPanel.Children.Add(card);
    }
}

// ===================== small modal prompt window =====================
public class PromptDialog : Window
{
    public string Result { get; private set; } = "";

    public PromptDialog(string title, string prompt, string initial = "", bool password = false)
    {
        Title = title; Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Topmost = true; ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x35));
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        root.Children.Add(new TextBlock { Text = prompt, Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xB6, 0xE6)), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        TextBox? tb = null; PasswordBox? pb = null;
        if (password)
        {
            pb = new PasswordBox { Height = 34, FontSize = 15, Background = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x34)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x75)) };
            root.Children.Add(pb);
        }
        else
        {
            tb = new TextBox { Text = initial, Height = 34, FontSize = 15 };
            root.Children.Add(tb);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        Button MakeBtn(string text, string bg)
        {
            return new Button { Content = text, Width = 100, Height = 34, Margin = new Thickness(8, 0, 0, 0), Background = (Brush)new BrushConverter().ConvertFromString(bg)!, Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x44, 0x55, 0x8F)), BorderThickness = new Thickness(1), FontSize = 14, Cursor = Cursors.Hand };
        }
        var okBtn = MakeBtn("OK", "#4F46E5");
        var cancelBtn = MakeBtn("Cancel", "#1E293B");
        okBtn.Click += (_, _) => { Result = pb != null ? pb.Password : (tb?.Text ?? ""); DialogResult = true; };
        cancelBtn.Click += (_, _) => { DialogResult = false; };
        cancelBtn.IsCancel = true;
        row.Children.Add(cancelBtn); row.Children.Add(okBtn);
        root.Children.Add(row);
        Content = root;
        Loaded += (_, _) => { try { if (pb != null) pb.Focus(); else { tb?.Focus(); tb?.SelectAll(); } } catch { } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) DialogResult = false; };
    }
}
