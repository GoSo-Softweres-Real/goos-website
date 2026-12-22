using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    // ---- Start menu / taskbar / connectivity state ----
    private static readonly SolidColorBrush DarkInk = new(Color.FromRgb(0x0F, 0x17, 0x2A));
    private static readonly SolidColorBrush MutedInk = new(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly SolidColorBrush SoftInk = new(Color.FromRgb(0x64, 0x74, 0x8B));
    private static readonly string[] PinnedGradients = { "#60A5FA|#2563EB", "#A78BFA|#7C3AED", "#38BDF8|#0EA5E9", "#818CF8|#4F46E5", "#F472B6|#DB2777" };

    private DispatcherTimer? _batteryTimer;
    private DispatcherTimer? _netTimer;
    private ControllerBatteryInfo _lastBattery = new();
    private WifiStatusInfo _lastWifi = new();
    private BluetoothStatusInfo _lastBt = new();
    private List<WifiNetworkInfo> _wifiNetworks = new();
    private List<string> _wifiProfiles = new();
    private bool _connectivityBusy;
    private bool _connectivityRefreshing;
    private bool _connectivityPageLoaded;
    private int _launcherBuild;

    // ===================== navigation helpers (top bar + taskbar) =====================
    private void FocusSearch_Click(object sender, RoutedEventArgs e) => FocusSearch();
    private void OpenAssistant_Click(object sender, RoutedEventArgs e) => ShowAiAssistant();
    private void ShowConnectivity_Click(object sender, RoutedEventArgs e) => ShowConnectivity();

    private void ApplyResponsiveLayout()
    {
        try
        {
            ApplyOrientationLayout();
        }
        catch { }
    }

    // ===================== Home launcher (image-style floating glass Start) =====================
    private static string IconForApp(string name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Contains("phone link")) return "📱";
        if (n.Contains("connect to desktop") || n.Contains("remote")) return "🖥";
        if (n.Contains("roblox")) return "🎮";
        if (n.Contains("store")) return "🛍";
        if (n.Contains("youtube")) return "📺";
        if (n.Contains("chrome")) return "🌐";
        if (n.Contains("chatgpt")) return "🤖";
        if (n.Contains("assistant")) return "✨";
        if (n.Contains("game")) return "🎮";
        if (n.Contains("library")) return "📚";
        if (n.Contains("music")) return "🎵";
        if (n.Contains("game bar")) return "🎯";
        if (n.Contains("pen")) return "✏";
        if (n.Contains("switch os")) return "💿";
        if (n.Contains("gaminggo") || n.Contains("subscription")) return "🕹";
        if (n.Contains("family")) return "👨‍👩‍👧";
        if (n.Contains("switch account")) return "👤";
        if (n.Contains("profile") || n.Contains("sign in") || n.Contains("account")) return "👤";
        if (n.Contains("update")) return "🔄";
        if (n.Contains("data")) return "🗄";
        if (n.Contains("dev")) return "🛠";
        if (n.Contains("setup")) return "✅";
        if (n.Contains("organize")) return "🗂";
        if (n.Contains("voice")) return "🎙";
        if (n.Contains("friend")) return "👥";
        if (n.Contains("keyboard")) return "⌨";
        if (n.Contains("guide")) return "🧭";
        if (n.Contains("tracker") || n.Contains("map")) return "📍";
        if (n.Contains("chat")) return "💬";
        if (n.Contains("wi-fi") || n.Contains("bluetooth")) return "📶";
        if (n.Contains("settings")) return "⚙";
        if (n.Contains("pins")) return "📌";
        if (n.Contains("apps")) return "🧩";
        if (n.Contains("home")) return "🏠";
        return "📦";
    }

    private Button LauncherRowBtn(string title, string icon, string sub, Action act, double titleSize = 14, double iconSize = 16)
    {
        var b = new Button { Style = (Style)FindResource("LauncherRow"), ToolTip = sub };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var ic = new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = iconSize, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Foreground = DarkInk };
        Grid.SetColumn(ic, 0);
        g.Children.Add(ic);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = title, Foreground = DarkInk, FontSize = titleSize, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(sub))
            sp.Children.Add(new TextBlock { Text = sub, Foreground = MutedInk, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        b.Content = g;
        b.Click += (_, _) => { try { act(); } catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); } };
        return b;
    }

    private Button PinnedBtn(string title, string icon, Action act, int gradientIndex)
    {
        var b = new Button { Style = (Style)FindResource("PinnedCard"), ToolTip = title };
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var pair = PinnedGradients[gradientIndex % PinnedGradients.Length].Split('|');
        var box = new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(11), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(pair[0]), (Color)ColorConverter.ConvertFromString(pair[1]), 45),
            BorderBrush = Brush("#80FFFFFF"), BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White }
        };
        sp.Children.Add(box);
        sp.Children.Add(new TextBlock { Text = title, Foreground = DarkInk, FontSize = 11.5, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap, LineHeight = 13, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
        b.Content = sp;
        b.Click += (_, _) => { try { act(); } catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); } };
        return b;
    }

    private void BuildLauncher()
    {
        _launcherBuild++;
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(316) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ---------- LEFT: account, search pill, alphabetical app list ----------
        var left = new StackPanel { Margin = new Thickness(24, 20, 14, 22) };

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var displayName = string.IsNullOrWhiteSpace(_account.DisplayName) ? "Guest" : _account.DisplayName.Trim();
        var avatar = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(23), BorderBrush = Brush("#CCFFFFFF"), BorderThickness = new Thickness(1.5),
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#38BDF8"), (Color)ColorConverter.ConvertFromString("#7C3AED"), 45),
            Child = new TextBlock { Text = Initials(displayName), Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        Grid.SetColumn(avatar, 0);
        header.Children.Add(avatar);
        var nameSp = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        nameSp.Children.Add(new TextBlock { Text = displayName, Foreground = DarkInk, FontSize = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        nameSp.Children.Add(new TextBlock { Text = _account.SignedIn ? "@" + _account.Username : "GoSo Account - guest", Foreground = MutedInk, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(nameSp, 1);
        header.Children.Add(nameSp);
        var acctBtn = new Button { Style = (Style)FindResource("TrayButton"), ToolTip = "GoSo Account - profile / sign in / sign out", VerticalAlignment = VerticalAlignment.Center };
        acctBtn.Content = new TextBlock { Text = "\uE77B", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Foreground = DarkInk };
        acctBtn.Click += (_, _) => ShowProfile();
        Grid.SetColumn(acctBtn, 2);
        header.Children.Add(acctBtn);
        left.Children.Add(header);

        // in-panel search pill
        var pill = new Button { Style = (Style)FindResource("PillButton"), Margin = new Thickness(0, 16, 0, 8), ToolTip = "Search games, apps and GoSo Store" };
        var pg = new Grid();
        pg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pg.Children.Add(new TextBlock { Text = "Type here to search", Foreground = SoftInk, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
        var mag = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = DarkInk, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(mag, 1);
        pg.Children.Add(mag);
        pill.Content = pg;
        pill.Click += (_, _) => FocusSearch();
        left.Children.Add(pill);

        // grouped apps/games list (clear Start menu)
        void AddGroupHeader(string text, string icon)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 12, 0, 4) };
            row.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,6,0) });
            row.Children.Add(new TextBlock { Text = text, Foreground = DarkInk, FontSize = 13, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            left.Children.Add(row);
        }

        AddGroupHeader("Games", "🎮");
        var games = _library.Where(g => (g.Group ?? "").Equals("Games", StringComparison.OrdinalIgnoreCase) || (g.Kind ?? "").Contains("Game", StringComparison.OrdinalIgnoreCase) || (g.Kind ?? "").Contains("3D", StringComparison.OrdinalIgnoreCase))
            .GroupBy(g => g.Name).Select(g => g.First()).OrderBy(g => g.Name).Take(8).ToList();
        foreach (var g0 in games)
        {
            var g = g0;
            left.Children.Add(LauncherRowBtn(g.Name, string.IsNullOrEmpty(g.Icon) ? "🎮" : g.Icon, g.Kind, () => LaunchGame(g)));
        }
        if (games.Count == 0) left.Children.Add(new TextBlock { Text = "No games yet - open GoSo Store", Foreground = MutedInk, FontSize = 12, Margin = new Thickness(6,2,0,2) });

        AddGroupHeader("Apps", "🧩");
        var appEntries = AppEntries().Take(10).ToList();
        foreach (var app in appEntries)
            left.Children.Add(LauncherRowBtn(app.Name, IconForApp(app.Name), app.Sub, app.Act));

        AddGroupHeader("All apps", "📦");
        foreach (var app in AppEntries().Skip(10).OrderBy(x => x.Name))
            left.Children.Add(LauncherRowBtn(app.Name, IconForApp(app.Name), app.Sub, app.Act));
        Grid.SetColumn(left, 0);
        root.Children.Add(left);

        // ---------- RIGHT: Pinned + Recommended ----------
        var rightWrap = new Border { Margin = new Thickness(0, 16, 16, 16), CornerRadius = new CornerRadius(14), Background = Brush("#40FFFFFF"), Padding = new Thickness(24, 18, 22, 20) };
        var right = new StackPanel();
        right.Children.Add(new TextBlock { Text = "Pinned", Foreground = DarkInk, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 12) });

        var pinnedWrap = new WrapPanel();
        var pinned = new (string Name, string Icon, Action Act)[]
        {
            ("GoSo Store", "🛍", () => ShowGoSoStore(true)),
            ("GamingGo", "🕹", ShowGamingGo),
            ("Game Bar", "🎯", ToggleGameBar),
            ("Music", "🎵", ShowMusic),
            ("Switch OS", "💿", ShowSwitchOs),
            ("Family", "👨‍👩‍👧", ShowFamilySettings),
            ("Accounts", "👤", ShowAccounts),
            ("YouTube", "📺", OpenYouTubeApp),
            ("Chrome", "🌐", OpenChromeApp),
            ("Phone Link", "📱", ShowPhoneLink),
            ("Connect to Desktop", "🖥", ShowRemoteDesktop),
            ("Roblox", "🎮", OpenRobloxApp),
            ("ChatGPT", "🤖", OpenChatGptApp),
            ("AI Assistant", "✨", ShowAiAssistant),
            ("Games", "🎮", ShowGamesDashboard),
            ("Library", "📚", ShowLibrary),
            ("Music", "🎵", ShowMusic),
            ("Profile", "👤", ShowProfile),
            ("Update", "🔄", ShowSoftwareUpdate),
            ("Voice Chat", "🎙", ShowVoiceChat),
            ("Wi-Fi & Bluetooth", "📶", ShowConnectivity),
            ("Data Store", "🗄", ShowDataStore),
            ("Dev Kit", "🛠", ShowDevKit),
            ("Settings", "⚙", ShowSettings),
            ("GoGaming Mode", "🚀", ShowGamingMode),
            ("PlayForge", "🕹", ShowPlayForge),
            ("GoSo Pay", "💳", ShowGoSoPay),
            ("Notifications", "🔔", ShowNotifications),
        };
        for (int i = 0; i < pinned.Length; i++)
            pinnedWrap.Children.Add(PinnedBtn(pinned[i].Name, pinned[i].Icon, pinned[i].Act, i));
        right.Children.Add(pinnedWrap);

        // Games / Apps groups on home screen
        var grpHead = new Grid { Margin = new Thickness(0, 14, 0, 8) };
        grpHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grpHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var grpTitle = new TextBlock { Text = "Games & apps", Foreground = DarkInk, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2,0,0,0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(grpTitle, 0); grpHead.Children.Add(grpTitle);
        var libBtn = new Button { Style = (Style)FindResource("SmallPillButton"), Content = "Library ›", ToolTip = "Open Library" };
        libBtn.Click += (_, _) => ShowLibrary();
        Grid.SetColumn(libBtn, 1); grpHead.Children.Add(libBtn);
        right.Children.Add(grpHead);

        var groupsWrap = new WrapPanel();
        void AddHomeGroup(string name, string icon, IEnumerable<(string Title,string Sub,string Icon,Action Act)> items, Action openAll)
        {
            var card = new Border { Width = 250, Background = Brush("#55FFFFFF"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Margin = new Thickness(0,0,10,10) };
            var sp = new StackPanel();
            var h = new Grid(); h.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)}); h.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            var t = new StackPanel{Orientation=Orientation.Horizontal}; t.Children.Add(new TextBlock{Text=icon,FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=14,Margin=new Thickness(0,0,6,0)}); t.Children.Add(new TextBlock{Text=name,Foreground=DarkInk,FontSize=14,FontWeight=FontWeights.SemiBold});
            h.Children.Add(t); var more = new Button{Style=(Style)FindResource("SmallPillButton"),Content="Open"}; more.Click+=(_,_)=>openAll(); Grid.SetColumn(more,1); h.Children.Add(more); sp.Children.Add(h);
            foreach(var it in items.Take(4))
            {
                var b = new Button{Style=(Style)FindResource("LauncherRow"), Padding=new Thickness(4,4,4,4), Margin=new Thickness(0,2,0,0)};
                var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto}); g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                g.Children.Add(new TextBlock{Text=it.Icon,FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=14,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
                var tx = new StackPanel(); tx.Children.Add(new TextBlock{Text=it.Title,Foreground=DarkInk,FontSize=12.5,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis}); tx.Children.Add(new TextBlock{Text=it.Sub,Foreground=MutedInk,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis});
                Grid.SetColumn(tx,1); g.Children.Add(tx); b.Content=g; var act=it.Act; b.Click+=(_,_)=>{try{act();}catch(Exception ex){MessageBox.Show(ex.Message,"GoOS");}}; sp.Children.Add(b);
            }
            card.Child = sp; groupsWrap.Children.Add(card);
        }

        var homeGames = _library.Where(g => (g.Group ?? "").Equals("Games", StringComparison.OrdinalIgnoreCase) || (g.Kind ?? "").Contains("Game", StringComparison.OrdinalIgnoreCase) || (g.Kind ?? "").Contains("3D", StringComparison.OrdinalIgnoreCase))
            .GroupBy(g=>g.Name).Select(g=>g.First()).Take(4)
            .Select(g => (Title:g.Name, Sub:g.Kind, Icon:string.IsNullOrEmpty(g.Icon)?"🎮":g.Icon, Act:(Action)(() => LaunchGame(g)))).ToList();
        if(homeGames.Count==0) homeGames = PreinstalledGames().Select(g => (Title:g.Name, Sub:g.Kind, Icon:"🎮", Act:(Action)(() => LaunchGame(g)))).Take(4).ToList();
        AddHomeGroup("Games", "🎮", homeGames, ShowGamesDashboard);

        var homeApps = new List<(string Title,string Sub,string Icon,Action Act)> {
            ("GoSo Store","Games & apps","🛍", () => ShowGoSoStore(true)),
            ("YouTube","Watch videos","📺", OpenYouTubeApp),
            ("ChatGPT","AI chat","🤖", OpenChatGptApp),
            ("PlayForge","Web game","🕹", ShowPlayForge)
        };
        AddHomeGroup("Apps", "🧩", homeApps, ShowApps);
        right.Children.Add(groupsWrap);

        var recHead = new Grid { Margin = new Thickness(0, 16, 0, 8) };
        recHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        recHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var recTitle = new TextBlock { Text = "Recommended", Foreground = DarkInk, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(recTitle, 0);
        recHead.Children.Add(recTitle);
        var moreBtn = new Button { Style = (Style)FindResource("SmallPillButton"), Content = "More ›", ToolTip = "Open Library" };
        moreBtn.Click += (_, _) => ShowLibrary();
        Grid.SetColumn(moreBtn, 1);
        recHead.Children.Add(moreBtn);
        right.Children.Add(recHead);

        var rec = new List<(string Title, string Sub, string Icon, Action Act)>();
        foreach (var g in _library.OrderByDescending(x => x.Order).Take(3))
        {
            var gg = g;
            rec.Add((gg.Name, gg.Kind + "  -  play now", string.IsNullOrEmpty(gg.Icon) ? "🎮" : gg.Icon, () => LaunchGame(gg)));
        }
        rec.Add(("Welcome to GoOS", "Run the 9-step setup wizard", "✨", () => ShowSetupWizard(0)));
        rec.Add(("GoSo Store", "3000 games + 3000 apps", "🛍", () => ShowGoSoStore(true)));
        rec.Add(("GoOS Dev Kit", "Build apps and games for GoOS", "🛠", ShowDevKit));
        while (rec.Count < 6) rec.Add(("GoSo Account", "Profile, sign in / sign up", "👤", ShowProfile));

        var recGrid = new UniformGrid { Columns = 2 };
        foreach (var item in rec.Take(6))
        {
            var it = item;
            var btn = new Button { Style = (Style)FindResource("LauncherRow"), Margin = new Thickness(0, 1, 6, 1), Padding = new Thickness(6, 5, 6, 5), ToolTip = it.Sub };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var box = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(9), Background = Brush("#59FFFFFF"), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = it.Icon, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(box, 0);
            g.Children.Add(box);
            var sp = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = it.Title, Foreground = DarkInk, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = it.Sub, Foreground = MutedInk, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            btn.Content = g;
            btn.Click += (_, _) => { try { it.Act(); } catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS"); } };
            recGrid.Children.Add(btn);
        }
        right.Children.Add(recGrid);

        rightWrap.Child = right;
        Grid.SetColumn(rightWrap, 1);
        root.Children.Add(rightWrap);

        ContentPanel.Children.Add(root);
        // keep the launcher pinned to the top even after the first control receives focus
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { ContentScroll.ScrollToTop(); ContentScroll.ScrollToHorizontalOffset(0); } catch { }
        }), DispatcherPriority.ContextIdle);
    }

    // ===================== tray: Wi-Fi / Bluetooth / controller battery =====================
    private void StartConnectivityWatch()
    {
        try
        {
            RefreshBattery();
            _batteryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _batteryTimer.Tick += (_, _) => RefreshBattery();
            _batteryTimer.Start();
            _netTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _netTimer.Tick += (_, _) => RefreshNetworkAsync();
            _netTimer.Start();
            RefreshNetworkAsync();
        }
        catch { }
    }

    private void StopConnectivityWatch()
    {
        try { _batteryTimer?.Stop(); _netTimer?.Stop(); } catch { }
    }

    private void RefreshBattery()
    {
        try
        {
            if (WindowState == WindowState.Minimized) return;
            var hint = _lastBt.Controllers.FirstOrDefault()?.Name ?? "";
            var b = ConnectivityService.GetControllerBattery(hint);
            _lastBattery = b;
            ApplyBatteryToTray(b);
        }
        catch { }
    }

    private void ApplyBatteryToTray(ControllerBatteryInfo b)
    {
        try
        {
            if (b.Connected && b.Percent >= 0)
            {
                BatteryFill.Width = Math.Max(2, 18.0 * b.Percent / 100.0);
                BatteryFill.Background = Brush(b.Charging ? "#2563EB" : b.Percent > 50 ? "#16A34A" : b.Percent > 20 ? "#D97706" : "#DC2626");
                BatteryText.Text = b.Charging ? "⚡" : b.Percent + "%";
                TrayBatteryButton.ToolTip = (string.IsNullOrWhiteSpace(b.ControllerName) ? "Controller" : b.ControllerName) + "\nBattery: " + b.LevelText + " (" + b.Percent + "%)\nConnection: " + b.Connection + "\n(Bluetooth / XInput controller battery)";
            }
            else
            {
                BatteryFill.Width = 0;
                BatteryText.Text = "—";
                TrayBatteryButton.ToolTip = "Controller battery - no controller detected. Connect an Xbox or Bluetooth controller.";
            }
        }
        catch { }
    }

    private async Task RefreshNetworkAsync()
    {
        if (_connectivityBusy || WindowState == WindowState.Minimized) return;
        _connectivityBusy = true;
        try
        {
            var hint = _lastBt.Controllers.FirstOrDefault()?.Name ?? "";
            var wifiTask = Task.Run(() => ConnectivityService.GetWifiStatus());
            var btTask = Task.Run(() => ConnectivityService.GetBluetoothStatus());
            await Task.WhenAll(wifiTask, btTask);
            _lastWifi = wifiTask.Result;
            _lastBt = btTask.Result;
            ApplyNetworkToTray();
        }
        catch { }
        finally { _connectivityBusy = false; }
    }

    private void ApplyNetworkToTray()
    {
        try
        {
            var wifi = _lastWifi;
            TrayWifiGlyph.Foreground = Brush(wifi.Connected ? "#2563EB" : wifi.AdapterEnabled ? "#0F172A" : "#64748B");
            TrayWifiGlyph.Text = wifi.Connected ? "\uE701" : "\uE871";
            TrayWifiText.Text = wifi.Connected ? wifi.Ssid : (wifi.AdapterEnabled ? "Wi-Fi" : "Wi-Fi off");
            TrayWifiButton.ToolTip = "Wi-Fi: " + wifi.Summary + (wifi.Connected ? "\nSignal: " + wifi.Signal + "%   IP: " + wifi.IpAddress : "") + "\nClick for Wi-Fi & Bluetooth";

            TrayBtGlyph.Foreground = Brush(_lastBt.RadioOn ? "#2563EB" : "#64748B");
            TrayBtButton.ToolTip = "Bluetooth: " + _lastBt.Summary + "\nDevices: " + _lastBt.Devices.Count + "\nClick for Wi-Fi & Bluetooth";
        }
        catch { }
    }

    // ===================== Wi-Fi & Bluetooth page =====================
    private Border ConnCard(string title, string icon, out StackPanel body)
    {
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(12), Padding = new Thickness(18), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = icon + "  " + title, Foreground = Brush("#EEF2FF"), FontSize = 19, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        body = new StackPanel();
        sp.Children.Add(body);
        card.Child = sp;
        return card;
    }

    private void OpenProcess(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "GoOS", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); }
    }

    private void ShowConnectivity()
    {
        SetPage("Wi-Fi & Bluetooth", "Wi-Fi networks, Bluetooth devices and Bluetooth / XInput controller battery", false);
        if (!_connectivityPageLoaded) { _connectivityPageLoaded = true; _ = RefreshConnectivityPageAsync(); }
        ContentPanel.Children.Add(new TextBlock { Text = "GoOS connectivity - live status updates every few seconds. Tray icons (bottom right) also show Wi-Fi, Bluetooth and controller battery.", Foreground = Brush("#67E8F9"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 12) });

        // ---- Wi-Fi card ----
        var wifi = _lastWifi;
        var wifiCard = ConnCard("Wi-Fi", "📶", out var wb);
        wb.Children.Add(new TextBlock
        {
            Text = wifi.Summary + "\nAdapter: " + (string.IsNullOrEmpty(wifi.Interface) ? "not detected" : wifi.Interface + (wifi.AdapterEnabled ? " (on)" : " (off)")) +
                   (wifi.Connected ? "\nConnected network: " + wifi.Ssid + "   -   Signal: " + wifi.Signal + "%   -   IP: " + (string.IsNullOrEmpty(wifi.IpAddress) ? "-" : wifi.IpAddress) : ""),
            Foreground = Brush("#DCE4FF"), FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        var wrow = new WrapPanel();
        wrow.Children.Add(ActionButton(wifi.AdapterEnabled ? "⏻ Turn Wi-Fi Off" : "⏻ Turn Wi-Fi On", async (_, _) => await ToggleWifiAsync(!_lastWifi.AdapterEnabled), "#5566F0"));
        wrow.Children.Add(ActionButton("🔄 Scan Networks", async (_, _) => await ScanWifiAsync(), "#5566F0"));
        wrow.Children.Add(ActionButton("🔐 Known Networks", async (_, _) => await LoadWifiProfilesAsync()));
        wrow.Children.Add(ActionButton("🪟 Windows Wi-Fi Settings", (_, _) => ConnectivityService.OpenWindowsWifiSettings()));
        wrow.Children.Add(ActionButton("🛠 Device Manager", (_, _) => OpenProcess("devmgmt.msc")));
        wrow.Children.Add(ActionButton("⬇ Windows Update (drivers)", (_, _) => OpenProcess("ms-settings:windowsupdate")));
        wrow.Children.Add(ActionButton("🩺 Network Troubleshooter", (_, _) => OpenProcess("ms-settings:troubleshoot")));
        wb.Children.Add(wrow);

        if (_wifiProfiles.Count > 0)
        {
            wb.Children.Add(new TextBlock { Text = "Saved networks (click to connect):", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 2, 0, 6) });
            var profRow = new WrapPanel();
            foreach (var p0 in _wifiProfiles.Take(14))
            {
                var p = p0;
                profRow.Children.Add(ActionButton("🔗 " + p, async (_, _) => await ConnectWifiAsync(p), string.Equals(p, wifi.Ssid, StringComparison.OrdinalIgnoreCase) ? "#1E3A8A" : null));
            }
            wb.Children.Add(profRow);
        }

        if (_wifiNetworks.Count > 0)
        {
            wb.Children.Add(new TextBlock { Text = "Available networks (" + _wifiNetworks.Count + " found):", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 6) });
            foreach (var n in _wifiNetworks.Take(25))
            {
                var net = n;
                var row = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6) };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock { Text = "📶 " + net.Ssid + (net.Connected ? "   ✔ connected" : ""), Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold });
                info.Children.Add(new TextBlock { Text = "Signal " + net.Signal + "%   -   " + (string.IsNullOrEmpty(net.Security) ? "Open / unknown security" : net.Security), Foreground = Brush("#9AA6D4"), FontSize = 12 });
                Grid.SetColumn(info, 0);
                g.Children.Add(info);
                var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
                for (int i = 0; i < 4; i++)
                    bars.Children.Add(new Border { Width = 5, Height = 6 + i * 4, Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Bottom, Background = Brush(i < (int)Math.Ceiling(net.Signal / 25.0) ? "#67E8F9" : "#3A4670") });
                Grid.SetColumn(bars, 1);
                g.Children.Add(bars);
                var cbtn = ActionButton(net.Connected ? "Connected" : "Connect", async (_, _) => await ConnectWifiAsync(net.Ssid), net.Connected ? "#1E3A8A" : "#5566F0");
                cbtn.Margin = new Thickness(0);
                Grid.SetColumn(cbtn, 2);
                g.Children.Add(cbtn);
                row.Child = g;
                wb.Children.Add(row);
            }
        }
        else wb.Children.Add(new TextBlock { Text = "Tap Scan Networks to list nearby Wi-Fi networks. To enable or disable the Wi-Fi adapter GoOS may need administrator rights.", Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        ContentPanel.Children.Add(wifiCard);

        // ---- Bluetooth card ----
        var bt = _lastBt;
        var btCard = ConnCard("Bluetooth", "🔵", out var bb);
        bb.Children.Add(new TextBlock
        {
            Text = bt.Summary + (bt.Controllers.Count > 0 ? "\nControllers: " + string.Join(", ", bt.Controllers.Select(c => c.Name)) : ""),
            Foreground = Brush("#DCE4FF"), FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        var brow = new WrapPanel();
        brow.Children.Add(ActionButton(bt.RadioOn ? "⏻ Turn Bluetooth Off" : "⏻ Turn Bluetooth On", async (_, _) => await ToggleBluetoothAsync(!_lastBt.RadioOn), "#5566F0"));
        brow.Children.Add(ActionButton("🔄 Refresh Bluetooth", async (_, _) => { await RefreshNetworkAsync(); if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity(); }, "#5566F0"));
        brow.Children.Add(ActionButton("🪟 Windows Bluetooth Settings", (_, _) => ConnectivityService.OpenWindowsBluetoothSettings()));
        brow.Children.Add(ActionButton("➕ Pair Device", (_, _) => OpenProcess("ms-settings:connecteddevices")));
        brow.Children.Add(ActionButton("🛠 Device Manager", (_, _) => OpenProcess("devmgmt.msc")));
        brow.Children.Add(ActionButton("⬇ Windows Update (drivers)", (_, _) => OpenProcess("ms-settings:windowsupdate")));
        bb.Children.Add(brow);
        if (bt.Devices.Count > 0)
        {
            bb.Children.Add(new TextBlock { Text = "Bluetooth devices (" + bt.Devices.Count + " present):", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 6) });
            foreach (var d in bt.Devices.Where(x => x.IsRadio || x.IsController).Concat(bt.Devices.Where(x => !x.IsRadio && !x.IsController).Take(10)))
            {
                bb.Children.Add(new TextBlock
                {
                    Text = (d.IsController ? "🎮 " : d.IsRadio ? "📡 " : "• ") + d.Name + "   -   " + (d.Status == "OK" ? "OK" : d.Status) + (d.IsController ? "   (controller - see battery below)" : ""),
                    Foreground = Brush("#DCE4FF"), FontSize = 14, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap
                });
            }
        }
        else bb.Children.Add(new TextBlock { Text = "No Bluetooth radio found on this PC. Plug in a USB Bluetooth adapter to enable Bluetooth support.", Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        ContentPanel.Children.Add(btCard);

        // ---- Controller battery card ----
        var b = _lastBattery;
        var batCard = ConnCard("Controller Battery (Bluetooth / XInput)", "🎮", out var cb);
        if (b.Connected && b.Percent >= 0)
        {
            cb.Children.Add(new TextBlock { Text = (string.IsNullOrWhiteSpace(b.ControllerName) ? "Controller" : b.ControllerName) + "  -  " + b.LevelText + "  -  " + b.Percent + "%", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
            var bar = new Border { Height = 18, CornerRadius = new CornerRadius(9), Background = Brush("#0C1330"), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1) };
            var fill = new Border { Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 540.0 * b.Percent / 100.0), Background = Brush(b.Charging ? "#2563EB" : b.Percent > 50 ? "#16A34A" : b.Percent > 20 ? "#D97706" : "#DC2626") };
            bar.Child = fill;
            cb.Children.Add(bar);
            cb.Children.Add(new TextBlock { Text = "Connection: " + b.Connection + "   -   Controller #" + (b.Index + 1) + "   -   Battery type: " + (b.BatteryType == 1 ? "Wired" : b.BatteryType == 2 ? "Alkaline" : b.BatteryType == 3 ? "NiMH" : b.BatteryType == 4 ? "Lithium" : "Unknown") + "\nXInput reports battery in 4 levels (Full / Medium / Low / Empty) for Bluetooth and wireless Xbox controllers; the tray icon shows the same gauge.", Foreground = Brush("#B4C0F0"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        }
        else cb.Children.Add(new TextBlock { Text = "No controller battery detected right now.\nConnect an Xbox controller over Bluetooth or the wireless adapter (or plug in a USB controller) - the battery icon in the taskbar tray will show its level automatically.", Foreground = Brush("#B4C0F0"), FontSize = 15, TextWrapping = TextWrapping.Wrap });
        var batRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        batRow.Children.Add(ActionButton("🔄 Refresh Battery", (_, _) => { RefreshBattery(); ShowConnectivity(); }, "#5566F0"));
        batRow.Children.Add(ActionButton("🎮 Open Game Controllers", (_, _) => ConnectivityService.OpenGameControllers()));
        cb.Children.Add(batRow);
        ContentPanel.Children.Add(batCard);

        ContentPanel.Children.Add(BuildNetworkExtrasCard());

        var links = ConnCard("More GoOS devices & apps", "🧰", out var lb);
        var lrow = new WrapPanel();
        lrow.Children.Add(ActionButton("🖨 Devices, Drivers & Printers", (_, _) => ShowDevices(), "#5566F0"));
        lrow.Children.Add(ActionButton("🪟 Windows Apps & Games", (_, _) => ShowWindowsApps(), "#5566F0"));
        lrow.Children.Add(ActionButton("🤖 Android Apps & Games", (_, _) => ShowAndroidApps(), "#0E7490"));
        lrow.Children.Add(ActionButton("⬆ Software Update", (_, _) => ShowSoftwareUpdate(), "#5566F0"));
        lb.Children.Add(lrow);
        ContentPanel.Children.Add(links);
    }

    private async Task RefreshConnectivityPageAsync()
    {
        try
        {
            await RefreshNetworkAsync();
            RefreshBattery();
            if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
        }
        catch { }
    }

    private async Task ToggleWifiAsync(bool enable)
    {
        var (ok, msg) = await Task.Run(() => ConnectivityService.SetWifiAdapter(enable));
        if (!ok) MessageBox.Show(msg, "GoOS Wi-Fi");
        await RefreshNetworkAsync();
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private async Task ToggleBluetoothAsync(bool enable)
    {
        var (ok, msg) = await Task.Run(() => ConnectivityService.SetBluetoothRadio(enable));
        if (!ok) MessageBox.Show(msg, "GoOS Bluetooth");
        await RefreshNetworkAsync();
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private async Task ConnectWifiAsync(string ssid)
    {
        var (ok, msg) = await Task.Run(() => ConnectivityService.ConnectWifi(ssid));
        MessageBox.Show(msg, "GoOS Wi-Fi");
        await Task.Delay(2500);
        await RefreshNetworkAsync();
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }

    private async Task ScanWifiAsync()
    {
        var connected = _lastWifi.Connected ? _lastWifi.Ssid : "";
        var nets = await Task.Run(() => ConnectivityService.GetWifiNetworks(connected));
        var profs = await Task.Run(() => ConnectivityService.GetWifiProfiles());
        _wifiNetworks = nets;
        _wifiProfiles = profs;
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
        else if (nets.Count == 0) MessageBox.Show("No Wi-Fi networks found. Make sure Wi-Fi is on and the WLAN AutoConfig service is running.", "GoOS Wi-Fi");
    }

    private async Task LoadWifiProfilesAsync()
    {
        _wifiProfiles = await Task.Run(() => ConnectivityService.GetWifiProfiles());
        if (_currentPage == "Wi-Fi & Bluetooth") ShowConnectivity();
    }
}
