using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace GoOSConsoleApp;

public partial class MainWindow : Window
{
    // ---- Win32 for window switching ----
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] private static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);

    private readonly string _root;
    private readonly string _dataDir;
    private readonly string _libraryFile;
    private readonly string _friendsFile;
    private readonly string _chatFile;
    private readonly string _settingsFile;
    private readonly string _accountFile;
    private readonly DispatcherTimer _clock = new();
    private readonly DispatcherTimer _controllerTimer = new();
    private readonly List<GameItem> _library = new();
    private readonly List<FriendItem> _friends = new();
    private readonly List<ChatMessage> _chat = new();
    private readonly List<IntPtr> _windowHandles = new();
    private GoSoAccount _account = new();
    private string _currentPage = "Home";
    private string _currentFramePath = "";
    private string _currentFrameUrl = "";
    private string _launchFile = "";
    private bool _webReady;
    private bool _webFailed;
    private TextBox? _chatBox;
    private System.Net.HttpListener? _shareListener;
    private string _shareUrl = "";
    private readonly VoiceChatManager _voice = new();
    private DispatcherTimer? _voicePageTimer;

    // selection / input
    private TextBox? _lastTextBox;
    private bool _oskOpen;
    private bool _oskShift;
    private TextBox? _oskTarget;
    private bool _suppressSearch;
    private bool _noXInput;
    private int _controllerIndex = -1;
    private uint _controllerButtons;
    private DateTime _controllerRepeatAt;

    public MainWindow()
    {
        InitializeComponent();
        _root = AppDomain.CurrentDomain.BaseDirectory;
        _dataDir = Path.Combine(_root, "data");
        _libraryFile = Path.Combine(_dataDir, "library.json");
        _friendsFile = Path.Combine(_dataDir, "friends.json");
        _chatFile = Path.Combine(_dataDir, "chat.json");
        _settingsFile = Path.Combine(_dataDir, "settings.json");
        _accountFile = Path.Combine(_dataDir, "account.json");
        _accountsFile = Path.Combine(_dataDir, "accounts.json");
        _storeFile = Path.Combine(_dataDir, "store.json");
        _aiHistoryFile = Path.Combine(_dataDir, "ai-history.json");
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(Path.Combine(_root, "games"));

        LoadAll();
        EnsureDefaults();
        EnsureSettingsDefaults();
        UpdateUserTile();
        InitExtras();
        AddHandler(TextBox.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => { if (s is TextBox tb) _lastTextBox = tb; }), true);
        PreviewTouchDown += (s, e) => { _touchMode = true; if (!_oskOpen) TryOpenOskForTouch(e.OriginalSource as DependencyObject); };
        InitPhoneLink();

        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => { ClockText.Text = DateTime.Now.ToString("h:mm tt"); ClockText.ToolTip = DateTime.Now.ToString("dddd, MMMM d, yyyy  h:mm:ss tt"); };
        _clock.Start();
        ClockText.Text = DateTime.Now.ToString("h:mm tt"); ClockText.ToolTip = DateTime.Now.ToString("dddd, MMMM d, yyyy  h:mm:ss tt");
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        ApplyResponsiveLayout();

        _lastTextBox = SearchBox;
        StartControllerPolling();
        StartConnectivityWatch();
        UpdateInputStatus();
        ApplyWallpaper();
        EnsurePlayForgeInstalled();
        RenderDesktopIcons();
        ShowDesktop();
        ApplyOrientationLayout();
        InitOrientationWatch();
        ApplyCursorStyle();
        try { var launchArgs = Environment.GetCommandLineArgs(); if (launchArgs.Length > 1 && File.Exists(launchArgs[1])) _launchFile = launchArgs[1]; } catch { }
        // Boot screen always appears first; setup wizard / startup runs after boot completes.
        RunBootSplash();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_setupOverlay == null) FocusFirstInPage();
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            _clock.Stop();
            _controllerTimer.Stop();
            StopConnectivityWatch();
            _voicePageTimer?.Stop();
            _voice.Dispose();
            StopShare();
            StopPhoneLink();
            try { _lockTimer?.Stop(); _gamingTimer?.Stop(); _bootTimer?.Stop(); } catch { }
            SaveExtras();
        }
        catch { }
        base.OnClosed(e);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.B && _gamingMode) { ExitGamingMode(); e.Handled = true; return; }
        if (e.Key == Key.Escape)
        {
            if (TryGlobalBack()) { e.Handled = true; return; }
            if (_oskOpen) { ToggleOsk(); e.Handled = true; return; }
            if (Keyboard.FocusedElement == SearchBox && !string.IsNullOrEmpty(SearchBox.Text)) { SearchBox.Text = ""; e.Handled = true; return; }
            ToggleGuide();
            e.Handled = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2) { ToggleOsk(); e.Handled = true; return; }
        if (e.Key == Key.G && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) { ToggleGameBar(); e.Handled = true; return; }
        if (Keyboard.FocusedElement is TextBox) return;
        if (GuideOverlay.Visibility == Visibility.Visible) return;
        FocusNavigationDirection? dir = e.Key switch
        {
            Key.Left => FocusNavigationDirection.Left,
            Key.Right => FocusNavigationDirection.Right,
            Key.Up => FocusNavigationDirection.Up,
            Key.Down => FocusNavigationDirection.Down,
            _ => null
        };
        if (dir.HasValue) { NavigateFocus(dir.Value); e.Handled = true; }
    }

    // ================= persistence =================
    private void SaveJson<T>(string path, T value)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true })); } catch { }
    }
    private T LoadJson<T>(string path, T fallback)
    {
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback; } catch { }
        return fallback;
    }

    private void LoadAll()
    {
        _library.Clear(); _library.AddRange(LoadJson(_libraryFile, new List<GameItem>()));
        _friends.Clear(); _friends.AddRange(LoadJson(_friendsFile, new List<FriendItem>()));
        _chat.Clear(); _chat.AddRange(LoadJson(_chatFile, new List<ChatMessage>()));
        _account = LoadJson(_accountFile, new GoSoAccount());
        _settings = LoadJson(_settingsFile, new AppSettings()) ?? new AppSettings();
        _accounts = AccountStore.Load(_accountsFile);
        _storeState = LoadJson(_storeFile, new StoreState()) ?? new StoreState();
        _aiHistory.Clear();
        _aiHistory.AddRange(LoadJson(_aiHistoryFile, new List<AiMessage>()));
        if (_account != null && _account.SignedIn)
        {
            var stored = _accounts.FirstOrDefault(a => a.AccountId == _account.AccountId);
            if (stored != null && !string.IsNullOrEmpty(stored.Username) && stored.PasswordHash == _account.PasswordHash)
            {
                stored.SignedIn = true;
                _account = stored;
            }
            else _account.SignedIn = false;
        }
    }

    private void EnsureDefaults()
    {
        if (string.IsNullOrWhiteSpace(_account.AccountId))
        {
            _account.AccountId = "GOSO-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            SaveJson(_accountFile, _account);
        }
        if (_library.Count == 0)
        {
            foreach (var g in PreinstalledGames()) _library.Add(g);
        }
        else
        {
            foreach (var g in PreinstalledGames())
                if (!_library.Any(x => x.Name == g.Name)) _library.Add(g);
        }
        var pfFirst = PreinstalledGames().FirstOrDefault();
        if (pfFirst != null)
        {
            var existingPf = _library.FirstOrDefault(x => x.Name == "PlayForge");
            if (existingPf == null) _library.Insert(0, pfFirst);
            else if (_library.IndexOf(existingPf) != 0) { _library.Remove(existingPf); existingPf.Path = pfFirst.Path; _library.Insert(0, existingPf); }
        }
        SaveJson(_libraryFile, _library);
        if (_chat.Count == 0)
        {
            _chat.Add(new ChatMessage { From = "System", Text = "Welcome to GoOS. Just Play. Play Anywhere.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
        if (_account == null) _account = new GoSoAccount();
        if (_account.SignedIn && _accounts.All(a => a.AccountId != _account.AccountId)) _accounts.Add(_account);
        EnsureSettingsDefaults();
    }

    private void EnsureDefaultsForFeatures()
    {
        EnsureSettingsDefaults();
    }

    private List<GameItem> PreinstalledGames() => new()
    {
        new GameItem{ Name="PlayForge", Path=Path.Combine(_root,"games","PlayForge.exe"), Kind="Preinstalled Game", Description="PlayForge 1.0.0 — GoSo neon arcade, preinstalled first game (auto-installed from the GoSo website download)." },
        new GameItem{ Name="Neon Drift 3D", Path=Path.Combine(_root,"games","neon-drift.html"), Kind="Preinstalled 3D", Description="Dodge neon traffic in a 3D lane runner." },
        new GameItem{ Name="Cube Runner 3D", Path=Path.Combine(_root,"games","cube-runner.html"), Kind="Preinstalled 3D", Description="Fast 3D cube runner. Survive as long as you can." },
        new GameItem{ Name="Space Arena 3D", Path=Path.Combine(_root,"games","space-arena.html"), Kind="Preinstalled 3D", Description="Pilot through an asteroid field in 3D space." },
    };

    // ================= helpers / tiles =================
    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private void UpdateUserTile()
    {
        var n = string.IsNullOrWhiteSpace(_account.DisplayName) ? "GS" : _account.DisplayName.Trim();
        UserTileText.Text = n.Length >= 2 ? n.Substring(0, 2).ToUpperInvariant() : n.ToUpperInvariant();
    }

    private static readonly (string From, string To)[] TileGradients = new[]
    {
        ("#1E3A8A", "#3B82F6"), // dark blue -> light blue
        ("#312E81", "#60A5FA"), // indigo -> sky blue
        ("#3B1D8F", "#8B5CF6"), // dark purple -> light purple
        ("#4C1D95", "#A78BFA"), // deep purple -> lavender
        ("#1E40AF", "#6366F1"), // dark blue -> blue-violet
        ("#5B21B6", "#38BDF8"), // dark purple -> light blue
        ("#2E1065", "#7C3AED"), // violet night -> purple
        ("#1D4ED8", "#A5B4FC")  // blue -> light periwinkle
    };

    private static Brush TileBrush(string title, string bg)
    {
        if (!string.Equals(bg, "#5566F0", StringComparison.OrdinalIgnoreCase)) return Brush(bg);
        int h = 0;
        foreach (char ch in title ?? "") h = unchecked(h * 31 + ch) & 0x7FFFFFFF;
        var pair = TileGradients[h % TileGradients.Length];
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = new GradientStopCollection
            {
                new GradientStop((Color)ColorConverter.ConvertFromString(pair.From), 0.0),
                new GradientStop((Color)ColorConverter.ConvertFromString(pair.To), 1.0)
            }
        };
        b.Freeze();
        return b;
    }

    private Border Tile(string title, string subtitle, string bg, Action onClick, double w = 224, double h = 152, string icon = "", double fontSize = 20)
    {
        var border = new Border
        {
            Width = w, Height = h, Background = TileBrush(title, bg), CornerRadius = new CornerRadius(0),
            Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand, Padding = new Thickness(16),
            Focusable = true, FocusVisualStyle = null, Tag = onClick,
            BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(3)
        };
        border.GotKeyboardFocus += (_, _) => { border.BorderBrush = Brushes.White; try { border.BringIntoView(); } catch { } };
        border.LostKeyboardFocus += (_, _) => { border.BorderBrush = Brushes.Transparent; };
        border.PreviewMouseLeftButtonDown += (_, _) => { border.Focus(); };
        border.MouseLeftButtonUp += (_, _) => { try { onClick(); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
        border.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                try { onClick(); } catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        };
        border.MouseEnter += (_, _) => border.Opacity = 0.85;
        border.MouseLeave += (_, _) => border.Opacity = 1.0;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (!string.IsNullOrEmpty(icon))
        {
            grid.Children.Add(new TextBlock { Text = icon, Foreground = Brush("#FFFFFF"), FontSize = 34, FontFamily = new FontFamily("Segoe UI Emoji"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.95 });
        }
        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        bottom.Children.Add(new TextBlock { Text = title, Foreground = Brush("#FFFFFF"), FontSize = fontSize, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(subtitle))
            bottom.Children.Add(new TextBlock { Text = subtitle, Foreground = Brush("#D6F5D6"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetRow(bottom, 1);
        grid.Children.Add(bottom);
        border.Child = grid;
        return border;
    }

    private Button ActionButton(string text, RoutedEventHandler handler, string? bg = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(16, 10, 16, 10), MinWidth = 150 };
        if (bg != null) { b.Background = Brush(bg); b.BorderBrush = Brush(bg); }
        b.Click += handler;
        return b;
    }

    private void WireTextBox(TextBox tb)
    {
        tb.GotKeyboardFocus += AnyTextBox_Focus;
    }

    private bool _touchMode;

    private void TryOpenOskForTouch(DependencyObject? d)
    {
        try
        {
            while (d != null)
            {
                if (d is TextBox tb && tb.IsVisible)
                {
                    _lastTextBox = tb; _oskTarget = tb;
                    if (!_oskOpen) ToggleOsk();
                    return;
                }
                d = VisualTreeHelper.GetParent(d);
            }
        }
        catch { }
    }

    private void AnyTextBox_Focus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox tb)
        {
            _lastTextBox = tb;
            // Controller/touch/VR support: auto-show on-screen keyboard for search/text bars.
            if (_extras != null && (_extras.ControllerOskEnabled || _touchMode || _extras.VrHeadsetEnabled))
            {
                try { if ((!_oskOpen)) ToggleOsk(); } catch { }
            }
        }
    }

    private void SetPage(string title, string subtitle, bool focusFirst = true)
    {
        HideFrame();
        if (_voicePageTimer != null) { _voicePageTimer.Stop(); _voicePageTimer = null; }
        _currentPage = title;
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;
        ApplyPageChrome(title == "Home");
        ContentPanel.Children.Clear();
        OnPageShown(title);
        if (focusFirst) FocusFirstInPage();
    }

    private void ApplyPageChrome(bool home)
    {
        PageGlass.Visibility = Visibility.Visible;
        PageHeader.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        PageGlass.Background = home ? Brush("#D9EEF4FF") : Brush("#E60A1030");
        PageGlass.BorderBrush = home ? Brush("#99FFFFFF") : Brush("#40FFFFFF");
        ContentPanel.Margin = home ? new Thickness(0) : new Thickness(26, 0, 26, 24);
        if (DesktopIconsPanel != null) DesktopIconsPanel.Visibility = Visibility.Collapsed;
        ApplyResponsiveLayout();
    }

    private void AddSection(string title)
    {
        ContentPanel.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush("#EEF2FF"), Margin = new Thickness(0, 6, 0, 10) });
    }

    private WrapPanel TileGrid() => new() { Orientation = Orientation.Horizontal };

    // ================= selection / focus =================
    private void FocusFirstInPage()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { FindFirstFocusable(ContentPanel)?.Focus(); } catch { }
        }), DispatcherPriority.Input);
    }

    private static FrameworkElement? FindFirstFocusable(DependencyObject root)
    {
        if (root is FrameworkElement fe && fe.Focusable && fe.IsEnabled && fe.Visibility == Visibility.Visible
            && fe is not Panel && fe is not ScrollViewer && fe is not Border { Child: null })
            return fe;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var r = FindFirstFocusable(VisualTreeHelper.GetChild(root, i));
            if (r != null) return r;
        }
        return null;
    }

    private void NavigateFocus(FocusNavigationDirection dir)
    {
        try
        {
            if (Keyboard.FocusedElement is not UIElement fe || fe == this) { FocusFirstInPage(); return; }
            fe.MoveFocus(new TraversalRequest(dir));
        }
        catch { }
    }

    private void InvokeFocused()
    {
        try
        {
            var fe = Keyboard.FocusedElement as FrameworkElement;
            if (fe is TextBox tb) { _lastTextBox = tb; _oskTarget = tb; ToggleOsk(); return; }
            if (fe is ButtonBase btn) { btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); return; }
            if (fe?.Tag is Action act) { act(); return; }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void ControllerBack()
    {
        if (TryGlobalBack()) return;
        if (_oskOpen) { ToggleOsk(); return; }
        if (GuideOverlay.Visibility == Visibility.Visible) { GuideOverlay.Visibility = Visibility.Collapsed; return; }
        if (FrameHost.Visibility == Visibility.Visible) { HideFrame(); ShowHome(); return; }
        if (_currentPage == "Search" || Keyboard.FocusedElement == SearchBox) { SearchBox.Text = ""; ShowHome(false); return; }
        if (_currentPage != "Home") ShowHome();
    }

    // ================= iframe (WebView2 Chromium, legacy WebBrowser fallback) =================
    private async System.Threading.Tasks.Task<bool> EnsureWebAsync()
    {
        if (_webReady) return true;
        if (_webFailed) return false;
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_dataDir, "webview2"));
            await EmbeddedWeb.EnsureCoreWebView2Async(env);
            var core = EmbeddedWeb.CoreWebView2;
            try { core.Settings.IsStatusBarEnabled = false; } catch { }
            try { core.Settings.AreDefaultContextMenusEnabled = true; } catch { }
            try
            {
                core.DownloadStarting += (_, e) =>
                {
                    try
                    {
                        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                        Directory.CreateDirectory(downloads);
                        var suggested = Path.GetFileName(e.ResultFilePath);
                        if (string.IsNullOrWhiteSpace(suggested)) suggested = "download-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        e.ResultFilePath = Path.Combine(downloads, suggested);
                        e.Handled = false; // allow download
                        Notify("Download", "Downloading to " + e.ResultFilePath, "⬇");
                    }
                    catch { }
                };
            } catch { }
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                try
                {
                    if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
                        Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
                }
                catch { }
            };
            _webReady = true;
            return true;
        }
        catch { _webFailed = true; return false; }
    }

    private async void ShowFrame(string path, string title)
    {
        try
        {
            var isUrl = path != null && (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(path) || (!isUrl && !File.Exists(path))) { MessageBox.Show("Not found: " + path, "GoOS"); return; }
            var uri = new Uri(path);
            _currentFramePath = isUrl ? "" : path;
            _currentFrameUrl = isUrl ? path : "";
            ApplyPageChrome(false);
            PageTitle.Text = title;
            PageSubtitle.Text = "Running inside GoOS";
            FrameTitle.Text = isUrl ? uri.Host : System.IO.Path.GetFileName(path);
            ContentScroll.Visibility = Visibility.Collapsed;
            FrameHost.Visibility = Visibility.Visible;
            BackToDashboardBtn.Visibility = Visibility.Visible;
            PopOutBtn.Visibility = Visibility.Visible;
            RegisterTab("frame:" + uri.AbsoluteUri, title, IconForApp(title), () => ShowFrame(path, title), target: path);

            var useWeb = await EnsureWebAsync();
            if (useWeb)
            {
                EmbeddedBrowser.Visibility = Visibility.Collapsed;
                EmbeddedWeb.Visibility = Visibility.Visible;
                EmbeddedWeb.CoreWebView2.Navigate(uri.AbsoluteUri);
            }
            else
            {
                EmbeddedWeb.Visibility = Visibility.Collapsed;
                EmbeddedBrowser.Visibility = Visibility.Visible;
                EmbeddedBrowser.Navigate(uri);
            }
        }
        catch (Exception ex) { MessageBox.Show("Could not open in iframe: " + ex.Message, "GoOS"); }
    }

    private void HideFrame()
    {
        if (FrameHost.Visibility == Visibility.Visible)
        {
            if (EmbeddedWeb.Visibility == Visibility.Visible)
            {
                try { EmbeddedWeb.CoreWebView2?.Navigate("about:blank"); } catch { }
            }
            else
            {
                try { EmbeddedBrowser.Navigate("about:blank"); } catch { }
            }
        }
        _currentFramePath = "";
        _currentFrameUrl = "";
        FrameHost.Visibility = Visibility.Collapsed;
        EmbeddedBrowser.Visibility = Visibility.Collapsed;
        EmbeddedWeb.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Visible;
        FrameTitle.Text = "";
    }

    private void BackToDashboard_Click(object sender, RoutedEventArgs e) { HideFrame(); ShowDesktop(); }

    private void PageResizeThumb_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
    {
        if (PageGlass == null) return;
        var w = double.IsNaN(PageGlass.Width) ? PageGlass.ActualWidth : PageGlass.Width;
        var h = double.IsNaN(PageGlass.Height) ? PageGlass.ActualHeight : PageGlass.Height;
        PageGlass.Width = Math.Max(640, w + e.HorizontalChange);
        PageGlass.Height = Math.Max(360, h + e.VerticalChange);
    }
    private void PopOut_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_currentFrameUrl)) Process.Start(new ProcessStartInfo(_currentFrameUrl) { UseShellExecute = true });
            else if (!string.IsNullOrWhiteSpace(_currentFramePath) && File.Exists(_currentFramePath)) Process.Start(new ProcessStartInfo(_currentFramePath) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    // ================= dashboard / tabs =================
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as Button)?.Tag?.ToString() ?? "home";
        Navigate(tag);
    }

    private void Navigate(string tag)
    {
        if (tag == "home")
        {
            ToggleStartMenu();
            return;
        }
        // clicking other taskbar buttons toggles them closed if already open
        var target = tag switch { "pins"=>"Pins", "games"=>"Games", "store"=>"Store", "apps"=>"Apps", "music"=>"Music", "settings"=>"Settings", _=>"" };
        if (!string.IsNullOrEmpty(target) && _currentPage == target && PageGlass.Visibility == Visibility.Visible)
        {
            ShowDesktop();
            return;
        }
        switch (tag)
        {
            case "pins": ShowPins(); break;
            case "games": ShowGamesDashboard(); break;
            case "store": ShowStore(); break;
            case "apps": ShowApps(); break;
            case "music": ShowMusic(); break;
            case "settings": ShowSettings(); break;
            default: ShowHome(); break;
        }
    }

    private void ToggleStartMenu()
    {
        if (_currentPage == "Home" && PageGlass.Visibility == Visibility.Visible)
        {
            ShowDesktop();
            return;
        }
        ShowHome();
    }

    private void ShowDesktop()
    {
        _currentPage = "Desktop";
        _activeTabKey = "";
        PageTitle.Text = "";
        PageSubtitle.Text = "";
        ContentPanel.Children.Clear();
        PageGlass.Visibility = Visibility.Collapsed;
        PageHeader.Visibility = Visibility.Collapsed;
        if (DesktopIconsPanel != null) { DesktopIconsPanel.Visibility = Visibility.Visible; RenderDesktopIcons(); }
        if (TabStripHost != null) TabStripHost.Visibility = Visibility.Collapsed;
        RefreshTabStrip();
        ApplyResponsiveLayout();
    }

    private void CycleTab(int dir)
    {
        var tags = new[] { "pins", "home", "games", "store", "apps", "music", "settings" };
        int cur = _currentPage switch
        {
            "Pins" => 0, "Home" => 1, "Games" or "Library" => 2, "Store" => 3, "Apps" => 4, "Music" => 5, "Settings" => 6, _ => 1
        };
        var i = (cur + dir + tags.Length) % tags.Length;
        Navigate(tags[i]);
    }

    private void UserTile_Click(object sender, RoutedEventArgs e) => ShowAccount();

    private void ShowHome(bool focusFirst = true)
    {
        SetPage("Home", "GoOS 1™ Laptop OS dashboard - GoSo Softwere's - Just Play. Play Anywhere.", focusFirst);
        BuildLauncher();
    }

    private void ShowPins()
    {
        SetPage("Pins", "Your pinned games and apps");
        var grid = TileGrid();
        grid.Children.Add(Tile("Neon Drift 3D", "3D Game", "#5566F0", () => LaunchGame(PreinstalledGames()[0]), icon: "🏎"));
        grid.Children.Add(Tile("Cube Runner 3D", "3D Game", "#5566F0", () => LaunchGame(PreinstalledGames()[1]), icon: "🏃"));
        grid.Children.Add(Tile("Space Arena 3D", "3D Game", "#5566F0", () => LaunchGame(PreinstalledGames()[2]), icon: "🚀"));
        grid.Children.Add(Tile("Store", "Install more games", "#5566F0", ShowStore, icon: "🛒"));
        grid.Children.Add(Tile("Library", "All games and apps", "#5566F0", ShowLibrary, icon: "📚"));
        grid.Children.Add(Tile("YouTube", "Watch in GoOS", "#5B21B6", OpenYouTubeApp, icon: "📺"));
        grid.Children.Add(Tile("Google Chrome", "Browse in GoOS frame", "#2563EB", OpenChromeApp, icon: "🌐"));
        grid.Children.Add(Tile("ChatGPT", "AI chat in GoOS frame", "#7C3AED", OpenChatGptApp, icon: "🤖"));
        grid.Children.Add(Tile("Link To GoOS", "Connect your Android phone", "#0EA5E9", ShowPhoneLink, icon: "📱"));
        grid.Children.Add(Tile("Roblox", "Play Roblox in GoOS", "#DC2626", OpenRobloxApp, icon: "🎮"));
        grid.Children.Add(Tile("GoSo Store", "3000 games + 3000 apps", "#5566F0", () => ShowGoSoStore(true), icon: "🛍"));
        grid.Children.Add(Tile("AI Assistant", "Open apps/games by asking", "#5566F0", ShowAiAssistant, icon: "🤖"));
        grid.Children.Add(Tile("Software Update", "Check for GoOS updates", "#5566F0", ShowSoftwareUpdate, icon: "🔄"));
        grid.Children.Add(Tile("Profile & Account", "Sign in / sign up / profile", "#5566F0", ShowProfile, icon: "👤"));
        grid.Children.Add(Tile("Data Store", "Local GoOS data", "#5566F0", ShowDataStore, icon: "🗄"));
        grid.Children.Add(Tile("GoOS Dev Kit", "Build apps and games", "#5566F0", ShowDevKit, icon: "🛠"));
        grid.Children.Add(Tile("Tracker / Map", "Console location", "#5566F0", () => Tracker_Click(this, new RoutedEventArgs()), icon: "📍"));
        grid.Children.Add(Tile("Chat", "Text chat", "#5566F0", ShowChat, icon: "💬"));
        grid.Children.Add(Tile("Voice Chat", "LAN voice chat", "#5566F0", ShowVoiceChat, icon: "🎙"));
        grid.Children.Add(Tile("GoSo Account", "Account ID", "#5566F0", ShowAccount, icon: "👤"));
        grid.Children.Add(Tile("Calendar", "Date and time calendar", "#2563EB", ShowCalendarPage, icon: "📅"));
        grid.Children.Add(Tile("Weather", "Local forecast", "#0EA5E9", ShowWeatherPage, icon: "🌤"));
        grid.Children.Add(Tile("GoOS Replay", "Screenshots and clips", "#DC2626", ShowReplayPage, icon: "⏺"));
        grid.Children.Add(Tile("Wi-Fi Speed Test", "Test connection speed", "#0EA5E9", () => _ = RunWifiSpeedTestAsync(), icon: "📶"));
        grid.Children.Add(Tile("Split Screen", "Snap app window side-by-side", "#7C3AED", ToggleSplitScreenMode, icon: "🪟"));
        grid.Children.Add(Tile("Brightness", "Lower or raise brightness", "#F59E0B", () => { _extras.BrightnessLevel = _extras.BrightnessLevel>=100?60:100; ApplyBrightnessLevel(); Notify("Brightness","Brightness " + _extras.BrightnessLevel + "%","☀",null); }, icon: "☀"));
        grid.Children.Add(Tile("Offline Mode", "Toggle offline mode", "#64748B", () => { _extras.OfflineMode = !_extras.OfflineMode; SaveExtras(); Notify("Offline Mode", _extras.OfflineMode?"Offline mode ON":"Offline mode OFF","📴", null); }, icon: "📴"));
        grid.Children.Add(Tile("Save Data", "See where GoOS saves data", "#16A34A", ShowSaveDataPage, icon: "💾"));
        grid.Children.Add(Tile("Payment Methods", "Cards, GoSo Pay, lock", "#F59E0B", ShowPaymentMethodsPage, icon: "Pay"));
        grid.Children.Add(Tile("GoOS Wallet", "Balance, top-up, receipts", "#0F766E", ShowWalletPage, icon: "WAL"));
        grid.Children.Add(Tile("Camera", "Camera and photos", "#2563EB", ShowCameraPage, icon: "CAM"));
        grid.Children.Add(Tile("Wireless Charging", "Power and wireless charging", "#22C55E", ShowWirelessChargingPage, icon: "PWR"));
        grid.Children.Add(Tile("Headphones & Audio", "Wireless and wired headphones", "#06B6D4", ShowHeadphonesPage, icon: "HP"));
        grid.Children.Add(Tile("App Groups", "App folders and Start Menu groups", "#8B5CF6", ShowAppGroupsPage, icon: "GRP"));
        grid.Children.Add(Tile("Game Collections", "Console game collections and libraries", "#EC4899", ShowGameCollectionsPage, icon: "COL"));
        grid.Children.Add(Tile("Device & Builds", "Device name, location, stable/beta/nightly, OEM", "#64748B", ShowDeviceBuildsPage, icon: "DEV"));
        grid.Children.Add(Tile("Winget Apps", "Install apps with winget", "#334155", ShowWingetPage, icon: "📦"));
        ContentPanel.Children.Add(grid);
    }

    private void ShowGamesDashboard()
    {
        SetPage("Games", "Preinstalled 3D games");
        var grid = TileGrid();
        foreach (var g in PreinstalledGames())
            grid.Children.Add(Tile(g.Name, g.Description, "#5566F0", () => LaunchGame(g), 360, 200, g.Name.Contains("Neon") ? "🏎" : g.Name.Contains("Cube") ? "🏃" : "🚀", 24));
        ContentPanel.Children.Add(grid);
        var btn = new WrapPanel();
        btn.Children.Add(ActionButton("Open Library", (_, _) => ShowLibrary(), "#5566F0"));
        btn.Children.Add(ActionButton("Open Store", (_, _) => ShowStore()));
        ContentPanel.Children.Add(btn);
    }

    private void ShowLibrary()
    {
        ShowLibraryGrouped();
    }

    private Border GameCard(GameItem g)
    {
        var border = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 8) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#EEF2FF") });
        sp.Children.Add(new TextBlock { Text = g.Kind + " - " + g.Description, Foreground = Brush("#A3AEE0"), Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Play", (_, _) => LaunchGame(g), "#5566F0"));
        row.Children.Add(ActionButton("Share over Wi-Fi", (_, _) => ShareGameOverWifi(g)));
        row.Children.Add(ActionButton("Details", (_, _) => MessageBox.Show(g.Name + "\n\n" + g.Description + "\n\nPath: " + g.Path, "GoOS")));
        if (g.Kind != "Preinstalled 3D")
            row.Children.Add(ActionButton("Remove", (_, _) => { _library.Remove(g); SaveJson(_libraryFile, _library); ShowLibrary(); }));
        sp.Children.Add(row);
        border.Child = sp;
        return border;
    }

    private void ShowApps()
    {
        SetPage("Apps", "GoOS apps");
        var grid = TileGrid();
        grid.Children.Add(Tile("YouTube", "Watch in GoOS", "#5B21B6", OpenYouTubeApp, icon: "📺"));
        grid.Children.Add(Tile("Google Chrome", "Open Chrome browser", "#2563EB", OpenChromeApp, icon: "🌐"));
        grid.Children.Add(Tile("ChatGPT", "AI chat in GoOS frame", "#7C3AED", OpenChatGptApp, icon: "🤖"));
        grid.Children.Add(Tile("Tracker / Map", "Console location + status", "#5566F0", () => Tracker_Click(this, new RoutedEventArgs()), icon: "📍"));
        grid.Children.Add(Tile("Store", "Get more games", "#5566F0", ShowStore, icon: "🛒"));
        grid.Children.Add(Tile("Library", "All games and apps", "#5566F0", ShowLibrary, icon: "📚"));
        grid.Children.Add(Tile("Chat", "Text chat", "#5566F0", ShowChat, icon: "💬"));
        grid.Children.Add(Tile("Voice Chat", "LAN voice chat", "#5566F0", ShowVoiceChat, icon: "🎙"));
        grid.Children.Add(Tile("On-Screen Keyboard", "Type with mouse/touch/controller", "#5566F0", ToggleOsk, icon: "⌨"));
        grid.Children.Add(Tile("GoSo Account", "Your account ID", "#5566F0", ShowAccount, icon: "👤"));
        grid.Children.Add(Tile("Friends", "Real friends list", "#5566F0", ShowFriends, icon: "👥"));
        grid.Children.Add(Tile("GoSo Store", "3000 games + 3000 apps", "#5566F0", () => ShowGoSoStore(true), icon: "🛍"));
        grid.Children.Add(Tile("AI Assistant", "Open apps/games by asking", "#5566F0", ShowAiAssistant, icon: "🤖"));
        grid.Children.Add(Tile("Profile & Sign In", "Profile, sign in / sign up", "#5566F0", ShowProfile, icon: "👤"));
        grid.Children.Add(Tile("Software Update", "Check for GoOS updates", "#5566F0", ShowSoftwareUpdate, icon: "🔄"));
        grid.Children.Add(Tile("Data Store", "Local GoOS data + backups", "#5566F0", ShowDataStore, icon: "🗄"));
        grid.Children.Add(Tile("GoOS Dev Kit", "Build apps and games", "#5566F0", ShowDevKit, icon: "🛠"));
        grid.Children.Add(Tile("Organize Library", "Groups + drag & drop sorting", "#5566F0", ShowOrganizeLibrary, icon: "🗂"));
        grid.Children.Add(Tile("Quick View", "Power & quick controls", "#0284C7", ShowQuickView, icon: "⚡"));
        grid.Children.Add(Tile("GoOS Updates", "Update GoOS", "#5566F0", ShowSoftwareUpdate, icon: "🔄"));
        grid.Children.Add(Tile("Device Manager", "Hardware devices", "#64748B", ShowDeviceManager, icon: "🖥"));
        grid.Children.Add(Tile("Task Manager", "Running processes", "#64748B", ShowTaskManager, icon: "📊"));
        grid.Children.Add(Tile("GoOS Health", "Console health", "#16A34A", ShowGoOSHealth, icon: "❤"));
        grid.Children.Add(Tile("Command Prompt", "Run commands", "#334155", ShowCommandPrompt, icon: "⌨"));
        grid.Children.Add(Tile("AntiSoft", "Anti-virus", "#0EA5E9", ShowAntiSoft, icon: "🛡"));
        grid.Children.Add(Tile("GoSo Store Community", "Developer submissions", "#7C3AED", () => ShowGoSoStoreCommunity(), icon: "🌐"));
        grid.Children.Add(Tile("Link To GoOS", "Link your Android phone", "#0EA5E9", ShowPhoneLink, icon: "📱"));
        grid.Children.Add(Tile("Connect to Desktop", "Remote Desktop from phone", "#0284C7", ShowRemoteDesktop, icon: "🖥"));
        grid.Children.Add(Tile("Roblox", "Roblox web game", "#DC2626", OpenRobloxApp, icon: "🎮"));
        grid.Children.Add(Tile("CloudSoft", "Cloud storage by GoSo", "#0EA5E9", ShowCloudSoft, icon: "☁"));
        grid.Children.Add(Tile("Storage Cleanup", "Clean up for space", "#16A34A", ShowStorageCleanup, icon: "🧹"));
        grid.Children.Add(Tile("Settings", "Console settings", "#5566F0", ShowSettings, icon: "⚙"));
        grid.Children.Add(Tile("GoOS 1 System Center", "Family, Parental, Updates/Recovery/Safe mode, Tasks, Startup, Drivers, Developer, VMs, Remote Desktop, Restore, Diagnostics, OEM", "#0EA5E9", ShowSystemCenter, icon: "SYS"));
        ContentPanel.Children.Add(grid);
    }

    private void ShowMusic()
    {
        SetPage("Music", "Music and audio player");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoOS Music", Foreground = Brush("#FFFFFF"), FontSize = 26, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = _musicStatus, Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0,6,0,10), TextWrapping = TextWrapping.Wrap });
        var now = (_musicIndex >= 0 && _musicIndex < _musicFiles.Count) ? System.IO.Path.GetFileName(_musicFiles[_musicIndex]) : "(none)";
        sp.Children.Add(new TextBlock { Text = "Now: " + now, Foreground = Brush("#EEF2FF"), FontSize = 16, Margin = new Thickness(0,0,0,10) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Add Music Files", (_,_) => MusicAddFolder(), "#2563EB"));
        row.Children.Add(ActionButton(_musicPlaying ? "Pause" : "Play", (_,_) => MusicPlayPause(), "#16A34A"));
        row.Children.Add(ActionButton("Previous", (_,_) => MusicPrev()));
        row.Children.Add(ActionButton("Next", (_,_) => MusicNext()));
        row.Children.Add(ActionButton("Stop", (_,_) => MusicStop(), "#DC2626"));
        row.Children.Add(ActionButton("Voice Chat", (_,_) => ShowVoiceChat(), "#7C3AED"));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock { Text = "Playlist", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,16,0,8) });
        if (_musicFiles.Count == 0) sp.Children.Add(new TextBlock { Text = "No music files added yet. Click Add Music Files (MP3/WAV/WMA/M4A/AAC/FLAC).", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap });
        for (int i = 0; i < _musicFiles.Count; i++)
        {
            int idx = i;
            var name = System.IO.Path.GetFileName(_musicFiles[i]);
            var b = new Button { Content = (idx==_musicIndex?"▶ ":"") + name, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,0,0,4), Padding = new Thickness(10,8,10,8) };
            b.Click += (_,_) => { _musicIndex = idx; _musicPlayer.Open(new Uri(_musicFiles[_musicIndex])); _musicPlayer.Play(); _musicPlaying = true; _musicStatus = "Playing: " + System.IO.Path.GetFileName(_musicFiles[_musicIndex]); ShowMusic(); };
            sp.Children.Add(b);
        }
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    // ================= Search =================
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchHint != null) SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_suppressSearch) return;
        var q = SearchBox.Text.Trim();
        if (q.Length == 0)
        {
            if (_currentPage == "Search") ShowHome(false);
        }
        else ShowSearchResults(q, false);
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var q = SearchBox.Text.Trim();
            if (q.Length > 0) ShowSearchResults(q, true);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            FocusFirstInPage();
            e.Handled = true;
        }
    }

    private void FocusSearch()
    {
        if (_oskOpen) ToggleOsk();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private IEnumerable<(string Name, string Sub, Action Act)> AppEntries() => new (string, string, Action)[]
    {
        ("Home", "Dashboard", () => ShowHome()),
        ("Pins", "Pinned tiles", ShowPins),
        ("Games", "Preinstalled 3D games", ShowGamesDashboard),
        ("Library", "All games and apps", ShowLibrary),
        ("Store", "Free games to install", ShowStore),
        ("Apps", "GoOS apps", ShowApps),
        ("Music", "Music and audio player", ShowMusic),
        ("Game Bar", "Gaming overlay, capture, performance", ToggleGameBar),
        ("Pen", "Draw on screen with pen/touch", TogglePen),
        ("Switch OS", "Windows 11 / Linux / GoOS boot options", ShowSwitchOs),
        ("GamingGo Subscription", "Core, Plus, Ultimate, Family plans", ShowGamingGo),
        ("Family Settings", "Family members and controls", ShowFamilySettings),
        ("Switch Accounts", "Switch GoSo accounts", ShowAccounts),
        ("Settings", "Console settings", ShowSettings),
        ("Tracker / Map", "Console location and status", () => Tracker_Click(this, new RoutedEventArgs())),
        ("Chat", "Text chat", ShowChat),
        ("YouTube", "Watch YouTube inside GoOS frame", OpenYouTubeApp),
        ("Google Chrome", "Browse the web inside the GoOS frame", OpenChromeApp),
        ("ChatGPT", "AI chat inside GoOS frame", OpenChatGptApp),
        ("Microsoft Outlook", "Email and calendar in GoOS frame", OpenOutlookApp),
        ("Microsoft Copilot", "AI copilot in GoOS frame", OpenCopilotApp),
        ("Link To GoOS", "Link your Android phone over Wi-Fi", ShowPhoneLink),
        ("Connect to Desktop", "Remote Desktop from your phone", ShowRemoteDesktop),
        ("Roblox", "Roblox web game in GoOS frame", OpenRobloxApp),
        ("GoSo Files", "File manager by GoSo", ShowGoSoFileManager),
        ("Quick View", "Power, sound, storage controls", ShowQuickView),
        ("GoOS Updates", "Software update for GoOS", ShowSoftwareUpdate),
        ("Device Manager", "Hardware devices on this PC", ShowDeviceManager),
        ("Task Manager", "Running processes", ShowTaskManager),
        ("GoOS Health", "Console health and status", ShowGoOSHealth),
        ("Command Prompt", "Run Windows commands", ShowCommandPrompt),
        ("AntiSoft", "Anti-virus protection", ShowAntiSoft),
        ("GoSo Store Community", "Developer submissions", () => ShowGoSoStoreCommunity()),
        ("CloudSoft", "Cloud storage by GoSo", ShowCloudSoft),
        ("Storage Cleanup", "Free up space on your USB/drive", ShowStorageCleanup),
        ("GoSo Store", "3000 games + 3000 apps - install free", () => ShowGoSoStore(true)),
        ("AI Assistant", "Tell the assistant which app or game to open", ShowAiAssistant),
        ("Profile & GoSo Account", "Profile, sign in / sign up", ShowProfile),
        ("Sign In / Sign Up", "GoSo Account authentication", () => ShowAuthPage("signin")),
        ("Software Update", "Check for GoOS updates via the Update API", ShowSoftwareUpdate),
        ("Data Store", "View, back up and manage GoOS local data", ShowDataStore),
        ("GoOS Dev Kit", "Build apps and games for GoOS", ShowDevKit),
        ("Setup Wizard", "Run the 9-step GoOS setup again", () => ShowSetupWizard(0)),
        ("Organize Library", "Reorder and group games/apps", ShowOrganizeLibrary),
        ("GoSo Store - Classic", "Free classic GoOS games", ShowStore),
        ("Wi-Fi & Bluetooth", "Wi-Fi networks, Bluetooth devices and controller battery", ShowConnectivity),
        ("Voice Chat", "LAN voice chat", ShowVoiceChat),
        ("Friends", "Real friends list (starts at 0)", ShowFriends),
        ("GoSo Account", "Account ID", ShowAccount),
        ("On-Screen Keyboard", "Type with mouse, touch or controller", ToggleOsk),
        ("Esc Guide Menu", "Desktop windows, shut down, restart, exit", ToggleGuide),
        ("GoGaming Mode", "Fullscreen games console", () => ShowGamingMode()),
        ("PlayForge", "PlayForge game inside the GoOS frame", () => ShowPlayForge()),
        ("GoSo Pay", "Store wallet, top-ups and premium purchases", ShowGoSoPay),
        ("Notifications", "Notification centre and test alerts", ShowNotifications),
        ("GoOS Installer Assistant", "Install to USB, Desktop Mode, create ISO and register .gox files", ShowInstaller),
        ("Devices, Drivers & Printers", "Printers, USB, HDMI displays, rotation and drivers", ShowDevices),
        ("Windows Apps & Games", "Launch Windows 10/11 Start Menu apps and games", ShowWindowsApps),
        ("Android Apps & Games", "Install APKs and connect Android through ADB / emulator", ShowAndroidApps),
        ("Open .gox / .gos App", "Install a GoOS executable package or script", () => OpenGoxDialog()),
        ("Lock Screen", "Lock GoOS with optional PIN", LockGoOS),
    };

    private void ShowSearchResults(string q, bool focusFirst)
    {
        var ql = q.ToLowerInvariant();
        SetPage("Search", "Results for: " + q, false);
        var grid = TileGrid();
        bool any = false;

        foreach (var g in _library.GroupBy(x => x.Name).Select(x => x.First()))
        {
            if ((g.Name + " " + g.Description + " " + g.Kind).ToLowerInvariant().Contains(ql))
            {
                var game = g;
                grid.Children.Add(Tile(game.Name, game.Kind + " - " + game.Description, "#5566F0", () => LaunchGame(game), 300, 170, "🎮", 22));
                any = true;
            }
        }
        foreach (var item in StoreCatalog())
        {
            if ((item.Name + " " + item.Desc).ToLowerInvariant().Contains(ql))
            {
                var st = item;
                var full = Path.Combine(_root, "games", st.FileName);
                var owned = File.Exists(full);
                grid.Children.Add(Tile(st.Name, owned ? "Installed - play now" : "Store - install free", owned ? "#1E3A8A" : "#312E81", () =>
                {
                    if (File.Exists(full)) LaunchGame(new GameItem { Name = st.Name, Path = full, Kind = "Store Game", Description = st.Desc });
                    else GetStoreItem(st);
                }, 300, 170, "🛒", 22));
                any = true;
            }
        }
        int catShown = 0;
        foreach (var ci in GoSoCatalog.Games.Concat(GoSoCatalog.Apps).Where(x => (x.Name + " " + x.Category + " " + x.Description).ToLowerInvariant().Contains(ql)))
        {
            if (catShown >= 12) break;
            catShown++;
            var item = ci;
            bool owned = _library.Any(x => x.CatalogId == item.Id);
            grid.Children.Add(Tile(item.Name, (owned ? "✔ Installed" : "GoSo Store " + item.Type) + " • " + item.Category + " • ⭐ " + item.Rating.ToString("0.0"), item.Type == "app" ? "#3B1D8F" : "#312E81", () => InstallAndOpenCatalogItem(item), 300, 150, item.Icon, 20));
            any = true;
        }
        if (catShown > 0)
            ContentPanel.Children.Add(new TextBlock { Text = "Showing " + catShown + " GoSo Store match(es). Open GoSo Store and search to browse all " + (GoSoCatalog.GamesCount + GoSoCatalog.AppsCount) + " items.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 0, 0, 8) });

        foreach (var app in AppEntries())
        {
            if ((app.Name + " " + app.Sub).ToLowerInvariant().Contains(ql))
            {
                var a = app;
                grid.Children.Add(Tile(a.Name, a.Sub, "#2B3768", a.Act, 300, 150, "", 21));
                any = true;
            }
        }

        if (any) ContentPanel.Children.Add(grid);
        else ContentPanel.Children.Add(new TextBlock { Text = "No results for: " + q, Foreground = Brush("#B4C0F0"), FontSize = 18, Margin = new Thickness(0, 10, 0, 0) });
        ContentPanel.Children.Add(new TextBlock { Text = "Search matches games, store items and apps. Changes update as you type.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 10, 0, 0) });

        if (focusFirst) FocusFirstInPage();
    }

    // ================= On-Screen Keyboard =================
    private void OskToggle_Click(object sender, RoutedEventArgs e) => ToggleOsk();

    private void ToggleOsk()
    {
        _oskOpen = !_oskOpen;
        if (_oskOpen)
        {
            var target = _lastTextBox ?? SearchBox;
            if (target == null || !target.IsVisible) target = SearchBox;
            _oskTarget = target;
            _oskShift = false;
            OskTargetLabel.Text = target == SearchBox ? "Target: search bar" : (target.Name == "ChatInputBox" ? "Target: chat message" : "Target: text field");
            BuildOsk();
            if (OskAppsHost != null && OskAppsHost.Children.Count == 0) BuildOskApps();
            OskOverlay.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (Keyboard.FocusedElement is not TextBox)
                    {
                        var first = FindFirstFocusable(OskPanel);
                        if (first != null) first.Focus();
                    }
                }
                catch { }
            }), DispatcherPriority.Input);
        }
        else
        {
            OskOverlay.Visibility = Visibility.Collapsed;
            try { _oskTarget?.Focus(); } catch { }
        }
    }

    private Button OskKey(string label, Action action, double width = 54, string? bg = null)
    {
        var b = new Button
        {
            Content = label, Width = width, Height = 52, Margin = new Thickness(3), FontSize = 18, Padding = new Thickness(0),
            Background = Brush(bg ?? "#161F42"), BorderBrush = Brush("#334175")
        };
        b.Click += (_, _) => { try { action(); } catch { } };
        return b;
    }

    private void BuildOsk()
    {
        OskPanel.Children.Clear();

        void AddRow(params Button[] keys)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var k in keys) p.Children.Add(k);
            OskPanel.Children.Add(p);
        }

        Button Letter(string ch)
        {
            var value = _oskShift ? ch.ToUpperInvariant() : ch;
            return OskKey(value, () =>
            {
                OskInsert(value);
                if (_oskShift) { _oskShift = false; BuildOsk(); }
            });
        }

        // mode row
        AddRow(
            OskKey("ABC", () => { _oskMode = "abc"; BuildOsk(); }, 72, _oskMode=="abc"?"#2563EB":null),
            OskKey("😀 Emoji", () => { _oskMode = "emoji"; BuildOsk(); }, 110, _oskMode=="emoji"?"#2563EB":null),
            OskKey("🎞 GIFs", () => { _oskMode = "gif"; BuildOsk(); }, 100, _oskMode=="gif"?"#2563EB":null),
            OskKey("✏ Pen", () => { TogglePen(); }, 84, "#0EA5E9"),
            OskKey("🎯 Game Bar", () => { ToggleGameBar(); }, 110, "#7C3AED"));

        if (_oskMode == "emoji")
        {
            BuildOskEmoji();
            return;
        }
        if (_oskMode == "gif")
        {
            BuildOskGif();
            return;
        }

        AddRow(
            Letter("1"), Letter("2"), Letter("3"), Letter("4"), Letter("5"), Letter("6"), Letter("7"), Letter("8"), Letter("9"), Letter("0"),
            Letter("-"), Letter("="),
            OskKey("Backspace", OskBackspace, 116, "#7A1F1F"));

        AddRow(
            Letter("q"), Letter("w"), Letter("e"), Letter("r"), Letter("t"), Letter("y"), Letter("u"), Letter("i"), Letter("o"), Letter("p"),
            Letter("["), Letter("]"), Letter("\\"));

        AddRow(
            Letter("a"), Letter("s"), Letter("d"), Letter("f"), Letter("g"), Letter("h"), Letter("j"), Letter("k"), Letter("l"),
            Letter(";"), Letter("'"),
            OskKey("Enter", OskEnter, 116, "#5566F0"));

        var shiftBg = _oskShift ? "#5566F0" : null;
        AddRow(
            OskKey("Shift", () => { _oskShift = !_oskShift; BuildOsk(); }, 88, shiftBg),
            Letter("z"), Letter("x"), Letter("c"), Letter("v"), Letter("b"), Letter("n"), Letter("m"), Letter(","), Letter("."), Letter("/"),
            OskKey("Shift", () => { _oskShift = !_oskShift; BuildOsk(); }, 88, shiftBg));

        AddRow(
            OskKey("Copy", OskCopy, 84),
            OskKey("Paste", OskPaste, 84),
            OskKey("Cut", OskCut, 72),
            OskKey("Select All", OskSelectAll, 96),
            OskKey("Space", () => OskInsert(" "), 320),
            OskKey("😀", () => { _oskMode="emoji"; BuildOsk(); }, 70, "#7C3AED"),
            OskKey("Clear", OskClear, 84),
            OskKey("Close", ToggleOsk, 84, "#334175"));
    }

    private void BuildOskEmoji()
    {
        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1200 };
        var emojis = "😀 😁 😂 🤣 😊 😍 😘 😎 🤩 😭 😡 👍 👎 👏 🙏 🔥 💯 🎮 🎯 🚀 💿 📱 💻 🖥️ 🎵 🎶 ❤️ 💙 💜 💚 🧡 🖤 🤍 💔 ⭐ ✨ ⚡ ☀️ 🌙 ☁️ 🎉 🎁 🏆 🕹️ 👾 🤖 🐱 🐶 🍕 🍔 🍟 🌮 🍎 ⚽ 🏀 🏈 🎲 🧩 📷 📸 🎬 ✅ ❌ ❓ ❗".Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var em in emojis)
        {
            var e = em;
            var b = new Button { Content = e, Width = 52, Height = 48, Margin = new Thickness(2), FontSize = 24, Background = Brush("#161F42") };
            b.Click += (_, _) => OskInsert(e);
            wrap.Children.Add(b);
        }
        OskPanel.Children.Add(wrap);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,8,0,0) };
        row.Children.Add(OskKey("Backspace", OskBackspace, 116, "#7A1F1F"));
        row.Children.Add(OskKey("Space", () => OskInsert(" "), 220));
        row.Children.Add(OskKey("ABC", () => { _oskMode="abc"; BuildOsk(); }, 90, "#2563EB"));
        row.Children.Add(OskKey("Close", ToggleOsk, 90, "#334175"));
        OskPanel.Children.Add(row);
    }

    private void BuildOskGif()
    {
        var info = new TextBlock { Text = "GIFs: pick a quick reaction or search online. Selecting a GIF opens it in GoOS browser/frame.", Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,0,0,8), HorizontalAlignment = HorizontalAlignment.Center };
        OskPanel.Children.Add(info);
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,0,0,8) };
        var box = new TextBox { Width = 420, Height = 36, FontSize = 14, Background = Brush("#0E1630"), Foreground = Brush("#EEF2FF"), BorderBrush = Brush("#334175"), Padding = new Thickness(8,4,8,4) };
        WireTextBox(box);
        var searchBtn = new Button { Content = "Search GIFs", Width = 120, Height = 36, Margin = new Thickness(8,0,0,0), Background = Brush("#2563EB"), Foreground = Brushes.White };
        searchBtn.Click += (_,_) => { var q = Uri.EscapeDataString((box.Text??"").Trim()); if(q.Length==0) return; if(_oskOpen) ToggleOsk(); ShowFrame("https://giphy.com/search/"+q, "GIFs: "+box.Text); };
        searchRow.Children.Add(box); searchRow.Children.Add(searchBtn);
        OskPanel.Children.Add(searchRow);

        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1200 };
        var gifs = new (string Name, string Url)[]
        {
            ("👍 Thumbs Up","https://media.giphy.com/media/111ebonMs90YLu/giphy.gif"),
            ("😂 Laugh","https://media.giphy.com/media/10JhviFuU2gWD6/giphy.gif"),
            ("🎉 Celebrate","https://media.giphy.com/media/g9582DNuQppxC/giphy.gif"),
            ("🔥 Fire","https://media.giphy.com/media/26BRv0ThflsHCqDrG/giphy.gif"),
            ("😮 Wow","https://media.giphy.com/media/3o7TKSjRrfIPjeiVyM/giphy.gif"),
            ("👏 Clap","https://media.giphy.com/media/l0MYt5jPR6QX5pnqM/giphy.gif"),
            ("🎮 Gaming","https://media.giphy.com/media/3oEjI6SIIHBdRxXI40/giphy.gif"),
            ("❤️ Love","https://media.giphy.com/media/l4pTfx2qLszoacZRS/giphy.gif"),
        };
        foreach (var g in gifs)
        {
            var gif = g;
            var b = new Button { Width = 180, Height = 84, Margin = new Thickness(4), Background = Brush("#161F42") };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = gif.Name, Foreground = Brush("#EEF2FF"), FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,8,0,4) });
            sp.Children.Add(new TextBlock { Text = "Open GIF", Foreground = Brush("#67E8F9"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
            b.Content = sp;
            b.Click += (_,_) => { if(_oskOpen) ToggleOsk(); ShowFrame(gif.Url, "GIF: " + gif.Name); };
            wrap.Children.Add(b);
        }
        OskPanel.Children.Add(wrap);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,8,0,0) };
        row.Children.Add(OskKey("ABC", () => { _oskMode="abc"; BuildOsk(); }, 90, "#2563EB"));
        row.Children.Add(OskKey("Emoji", () => { _oskMode="emoji"; BuildOsk(); }, 90));
        row.Children.Add(OskKey("Close", ToggleOsk, 90, "#334175"));
        OskPanel.Children.Add(row);
    }

    private void OskInsert(string text)
    {
        var t = _oskTarget ??= SearchBox;
        if (t == null) return;
        int s = t.SelectionStart, len = t.SelectionLength;
        var cur = t.Text ?? "";
        if (len > 0) cur = cur.Remove(s, len);
        cur = cur.Insert(s, text);
        t.Text = cur;
        t.CaretIndex = s + text.Length;
        t.Focus();
    }

    private void OskBackspace()
    {
        var t = _oskTarget ??= SearchBox;
        if (t == null) return;
        int s = t.SelectionStart, len = t.SelectionLength;
        var cur = t.Text ?? "";
        if (len > 0) cur = cur.Remove(s, len);
        else if (s > 0) { cur = cur.Remove(s - 1, 1); s--; }
        t.Text = cur;
        t.CaretIndex = s;
        t.Focus();
    }

    private void OskEnter()
    {
        var t = _oskTarget ?? SearchBox;
        if (t == SearchBox)
        {
            var q = SearchBox.Text.Trim();
            ToggleOsk();
            if (q.Length > 0) ShowSearchResults(q, true);
        }
        else if (t != null && t.AcceptsReturn) OskInsert("\n");
        else ToggleOsk();
    }

    private void OskClear()
    {
        var t = _oskTarget ?? SearchBox;
        if (t == null) return;
        t.Text = "";
        t.Focus();
    }

    private void OskCopy()
    {
        var t = _oskTarget ?? _lastTextBox ?? SearchBox;
        if (t == null) return;
        var txt = t.SelectionLength > 0 ? t.SelectedText : t.Text;
        if (!string.IsNullOrEmpty(txt)) { try { Clipboard.SetText(txt); } catch { } }
    }

    private void OskPaste()
    {
        try { if (Clipboard.ContainsText()) OskInsert(Clipboard.GetText()); } catch { }
    }

    private void OskCut()
    {
        OskCopy();
        OskBackspace();
    }

    private void OskSelectAll()
    {
        var t = _oskTarget ?? _lastTextBox ?? SearchBox;
        if (t == null) return;
        t.Focus();
        t.SelectAll();
    }

    private void OskCopy_Click(object sender, RoutedEventArgs e) => OskCopy();
    private void OskPaste_Click(object sender, RoutedEventArgs e) => OskPaste();
    private void OskCut_Click(object sender, RoutedEventArgs e) => OskCut();
    private void OskSelectAll_Click(object sender, RoutedEventArgs e) => OskSelectAll();

    // ================= Store =================
    private List<StoreItem> StoreCatalog() => new()
    {
        new StoreItem{ Name="Pong Classic", Desc="Free retro paddle game", FileName="pong-classic.html", Html=PongHtml, Icon="▶" },
        new StoreItem{ Name="Brick Quest", Desc="Free brick breaker game", FileName="brick-quest.html", Html=BrickHtml, Icon="★" },
        new StoreItem{ Name="Snake Neon", Desc="Free neon snake game", FileName="snake-neon.html", Html=SnakeHtml, Icon="●" },
    };

    private void ShowStore()
    {
        ShowGoSoStore(true);
    }

    private void GetStoreItem(StoreItem item)
    {
        try
        {
            var dir = Path.Combine(_root, "games");
            Directory.CreateDirectory(dir);
            var full = Path.Combine(dir, item.FileName);
            if (!File.Exists(full))
            {
                File.WriteAllText(full, item.Html);
                var existing = _library.FirstOrDefault(x => x.Name == item.Name);
                if (existing == null) _library.Add(new GameItem { Name = item.Name, Path = full, Kind = "Store Game", Description = item.Desc, Group = "Games", Icon = "🕹", Order = (_library.Count == 0 ? 0 : _library.Max(x => x.Order)) + 1 });
                else existing.Path = full;
                SaveJson(_libraryFile, _library);
                MessageBox.Show(item.Name + " installed! Find it in Library / Pins.", "GoOS Store");
            }
            else
            {
                MessageBox.Show(item.Name + " is already installed.", "GoOS Store");
            }
            if (_currentPage == "Search")
            {
                var q = SearchBox.Text.Trim();
                if (q.Length > 0) ShowSearchResults(q, false);
            }
            else ShowStore();
        }
        catch (Exception ex) { MessageBox.Show("Install failed: " + ex.Message, "GoOS Store"); }
    }

    // ================= Chat / Voice / Friends / Account =================
    private void ShowChat()
    {
        SetPage("Chat", "Text chat + voice chat", focusFirst: false);
        var info = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12) };
        var isp = new StackPanel();
        isp.Children.Add(new TextBlock { Text = "Voice chat: " + (_voice.IsRunning ? "ON - live on LAN" : "OFF"), Foreground = Brush("#EEF2FF"), FontSize = 16, FontWeight = FontWeights.SemiBold });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Open Voice Chat", (_, _) => ShowVoiceChat(), "#5566F0"));
        row.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        row.Children.Add(ActionButton("Clear Chat", (_, _) => { _chat.Clear(); SaveJson(_chatFile, _chat); ShowChat(); }));
        isp.Children.Add(row);
        info.Child = isp;
        ContentPanel.Children.Add(info);

        var inputRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var sendBtn = new Button { Content = "Send", Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(sendBtn, Dock.Right);
        _chatBox = new TextBox { Name = "ChatInputBox", Height = 40, FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(_chatBox);
        sendBtn.Click += (_, _) =>
        {
            var t = _chatBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(t)) return;
            _chat.Add(new ChatMessage { From = "You", Text = t, Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
            ShowChat();
        };
        inputRow.Children.Add(sendBtn);
        inputRow.Children.Add(_chatBox);
        ContentPanel.Children.Add(inputRow);

        AddSection("Messages");
        foreach (var m in _chat.AsEnumerable().Reverse().Take(100))
        {
            ContentPanel.Children.Add(new Border
            {
                Background = Brush("#111A38"), CornerRadius = new CornerRadius(0), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock { Text = "[" + m.Time + "] " + m.From + ": " + m.Text, Foreground = Brush("#EEF2FF"), TextWrapping = TextWrapping.Wrap }
            });
        }
        Dispatcher.BeginInvoke(new Action(() => { try { _chatBox?.Focus(); _chatBox!.CaretIndex = _chatBox.Text.Length; } catch { } }), DispatcherPriority.Input);
    }

    private void ShowVoiceChat()
    {
        SetPage("Voice Chat", "Real LAN voice chat - default mic + speakers - UDP 50555 - same Wi-Fi/LAN", focusFirst: true);
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(18), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        var statusText = new TextBlock { Text = "Status: " + _voice.StatusText, Foreground = Brush(_voice.IsRunning ? "#67E8F9" : "#B4C0F0"), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(statusText);

        sp.Children.Add(new TextBlock { Text = "Microphone input level", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 2) });
        var micBar = new ProgressBar { Height = 14, Maximum = 100, Width = 480, HorizontalAlignment = HorizontalAlignment.Left, Background = Brush("#080D1F"), Foreground = Brush("#67E8F9"), BorderBrush = Brush("#334175"), Margin = new Thickness(0, 0, 0, 8) };
        sp.Children.Add(micBar);
        sp.Children.Add(new TextBlock { Text = "Incoming voice level", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 2) });
        var rxBar = new ProgressBar { Height = 14, Maximum = 100, Width = 480, HorizontalAlignment = HorizontalAlignment.Left, Background = Brush("#080D1F"), Foreground = Brush("#4DD2FF"), BorderBrush = Brush("#334175"), Margin = new Thickness(0, 0, 0, 8) };
        sp.Children.Add(rxBar);
        var errText = new TextBlock { Text = _voice.LastError ?? "", Foreground = Brush("#FF9A9A"), Margin = new Thickness(0, 6, 0, 8), TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(errText);

        sp.Children.Add(new TextBlock { Text = "Peer IP (optional - leave empty to talk to everyone on your LAN via broadcast)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 6, 0, 4) });
        var peerBox = new TextBox { Width = 260, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        WireTextBox(peerBox);
        sp.Children.Add(peerBox);

        var row = new WrapPanel();
        row.Children.Add(ActionButton(_voice.IsRunning ? "Restart Voice Channel" : "Join Voice Channel", (_, _) =>
        {
            var ok = _voice.Start(peerBox.Text.Trim());
            MessageBox.Show(ok ? "Voice channel active on UDP 50555.\nBroadcasting to your LAN (or the peer IP you entered)." : "Could not start voice chat:\n" + _voice.LastError, "GoOS Voice Chat");
            ShowVoiceChat();
        }, "#5566F0"));
        row.Children.Add(ActionButton("Leave Voice Channel", (_, _) => { _voice.Stop(); ShowVoiceChat(); }));
        row.Children.Add(ActionButton(_voice.Muted ? "Unmute Mic" : "Mute Mic", (_, _) => { _voice.Muted = !_voice.Muted; ShowVoiceChat(); }));
        row.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock
        {
            Text = "How it works: GoOS captures your default microphone (16 kHz mono PCM, 20 ms frames) and streams it over UDP port 50555 to your LAN broadcast address or the peer IP you enter. Incoming voice frames ('GOSV' + 640-byte PCM) from other GoOS consoles are played through your default speakers. Use headphones to avoid echo. Windows Firewall may ask to allow GoOS - allow it on private networks.",
            Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
        });
        card.Child = sp;
        ContentPanel.Children.Add(card);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) =>
        {
            micBar.Value = Math.Min(100, _voice.LastLevel * 350);
            rxBar.Value = Math.Min(100, _voice.LastRxLevel * 350);
            statusText.Text = "Status: " + _voice.StatusText;
            errText.Text = _voice.LastError ?? "";
        };
        timer.Start();
        _voicePageTimer = timer;
    }

    private void ShowAccount()
    {
        ShowProfile();
    }

    private void ShowAccountLegacy()
    {
        SetPage("GoSo Account", "Real GoSo Softweres account (local profile) - real account");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(18), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoSo Softweres Account", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
        sp.Children.Add(new TextBlock { Text = "Account ID (share this so real people can add you):", Foreground = Brush("#B4C0F0") });
        var idRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
        var idBox = new TextBox { Text = _account.AccountId, Width = 260, Height = 36, IsReadOnly = true, VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(idBox);
        idRow.Children.Add(idBox);
        idRow.Children.Add(ActionButton("Copy ID", (_, _) => { try { Clipboard.SetText(_account.AccountId); MessageBox.Show("Account ID copied."); } catch { } }));
        sp.Children.Add(idRow);
        sp.Children.Add(new TextBlock { Text = "Display name (real name/handle)", Foreground = Brush("#B4C0F0") });
        var nameBox = new TextBox { Text = _account.DisplayName, Width = 320, Height = 38, Margin = new Thickness(0, 6, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(nameBox);
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock { Text = "Email (optional)", Foreground = Brush("#B4C0F0") });
        var emailBox = new TextBox { Text = _account.Email, Width = 320, Height = 38, Margin = new Thickness(0, 6, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(emailBox);
        sp.Children.Add(emailBox);
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Save Account", (_, _) => { _account.DisplayName = nameBox.Text.Trim(); _account.Email = emailBox.Text.Trim(); SaveJson(_accountFile, _account); UpdateUserTile(); MessageBox.Show("GoSo Account saved."); }, "#5566F0"));
        row.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock { Text = "Friends start at 0. Add real people by their GoSo Account ID or contact.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowFriends()
    {
        SetPage("Friends", "Real friends only (starts at 0). Add real people by GoSo Account ID / contact.");
        var add = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Your GoSo Account ID: " + _account.AccountId, Foreground = Brush("#67E8F9"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "Add a real friend (no fake/demo accounts)", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var form = new WrapPanel();
        var nameBox = new TextBox { Width = 160, Height = 38, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var idBox = new TextBox { Width = 180, Height = 38, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var contactBox = new TextBox { Width = 220, Height = 38, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(nameBox); WireTextBox(idBox); WireTextBox(contactBox);
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "Real name / handle", Foreground = Brush("#B4C0F0") }, nameBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "GoSo Account ID", Foreground = Brush("#B4C0F0") }, idBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "Contact (optional)", Foreground = Brush("#B4C0F0") }, contactBox } });
        sp.Children.Add(form);
        var addRow = new WrapPanel();
        addRow.Children.Add(ActionButton("Add Real Friend", (_, _) =>
        {
            var name = nameBox.Text.Trim(); var acct = idBox.Text.Trim(); var contact = contactBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter a real name/handle."); return; }
            if (_friends.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && f.AccountId.Equals(acct, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Already added."); return; }
            _friends.Add(new FriendItem { Name = name, AccountId = acct, Contact = contact, Status = "Offline" });
            SaveJson(_friendsFile, _friends); ShowFriends();
        }, "#5566F0"));
        addRow.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        sp.Children.Add(addRow);
        add.Child = sp;
        ContentPanel.Children.Add(add);

        ContentPanel.Children.Add(new TextBlock { Text = "Friends: " + _friends.Count, Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        if (_friends.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "Friends is at 0. Share your GoSo Account ID so real people can add you, then add theirs here.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var f in _friends.ToList())
        {
            var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 8) };
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = (f.Status == "Online" ? "● " : "○ ") + f.Name, Foreground = f.Status == "Online" ? Brush("#67E8F9") : Brush("#B4C0F0"), FontSize = 18, FontWeight = FontWeights.SemiBold });
            s.Children.Add(new TextBlock { Text = f.Status + " - " + f.AccountId + " - " + (string.IsNullOrWhiteSpace(f.Contact) ? "No contact added" : f.Contact), Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 8) });
            var row = new WrapPanel();
            row.Children.Add(ActionButton("Online/Offline", (_, _) => { f.Status = f.Status == "Online" ? "Offline" : "Online"; SaveJson(_friendsFile, _friends); ShowFriends(); }));
            row.Children.Add(ActionButton("Copy Contact", (_, _) => { try { if (!string.IsNullOrWhiteSpace(f.Contact)) Clipboard.SetText(f.Contact); else Clipboard.SetText(f.AccountId); MessageBox.Show("Copied."); } catch { } }));
            row.Children.Add(ActionButton("Remove", (_, _) => { _friends.Remove(f); SaveJson(_friendsFile, _friends); ShowFriends(); }));
            s.Children.Add(row); card.Child = s; ContentPanel.Children.Add(card);
        }
    }

    // ================= Settings =================
    private bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return key?.GetValue("GoOSConsoleWatcher") != null;
        }
        catch { return false; }
    }

    private void ShowSettings()
    {
        SetPage("Settings", "GoOS 1 Trademark settings (Project Go1)");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(0), Padding = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoOS 1™ Laptop OS — GoOS Portable Laptop", Foreground = Brush("#EEF2FF"), Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = "Version: " + GoOsVersion + " (Project Go1)  -  By GoSo Softwares", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = "USB Root: " + _root, Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Mode: Portable (No Bootable USB)  -  Just Play. Play Anywhere.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 12) });

        sp.Children.Add(new TextBlock { Text = "GoOS 1 Trademark Features", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var modeRow = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        modeRow.Children.Add(ActionButton(_extras.ControllerOskEnabled ? "Controller/Touch OSK: ON" : "Controller/Touch OSK: OFF", (_,_) => { _extras.ControllerOskEnabled = !_extras.ControllerOskEnabled; SaveExtras(); ShowSettings(); }, "#2563EB"));
        modeRow.Children.Add(ActionButton(_extras.VrHeadsetEnabled ? "VR Headset: ON" : "VR Headset: OFF", (_,_) => { _extras.VrHeadsetEnabled = !_extras.VrHeadsetEnabled; SaveExtras(); ShowSettings(); }, "#7C3AED"));
        modeRow.Children.Add(ActionButton("GoSo Rewards", (_,_) => ShowGoSoRewards(), "#F59E0B"));
        modeRow.Children.Add(ActionButton("Controller Guide", (_,_) => ShowControllerGuide(), "#0EA5E9"));
        modeRow.Children.Add(ActionButton("VR Headset", (_,_) => ShowVrHeadset(), "#8B5CF6"));
        sp.Children.Add(modeRow);
        sp.Children.Add(new TextBlock { Text = "Controller/touch support: tap-friendly UI, on-screen keyboard for search/text bars, gamepad guide (Xbox/PS4/PS5/Bluetooth).", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });
        var featRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        featRow.Children.Add(ActionButton("👤 Profile & Sign In", (_, _) => ShowProfile(), "#5566F0"));
        featRow.Children.Add(ActionButton("GoOS 1 System Center 26G03", (_, _) => ShowSystemCenter(), "#0EA5E9"));
        featRow.Children.Add(ActionButton("Parental Controls", (_, _) => ShowParentalControlsPage(), "#F59E0B"));
        featRow.Children.Add(ActionButton("🔄 Software Update", (_, _) => ShowSoftwareUpdate(), "#5566F0"));
        featRow.Children.Add(ActionButton("🛍 GoSo Store", (_, _) => ShowGoSoStore(true), "#5566F0"));
        featRow.Children.Add(ActionButton("📁 GoSo Files", (_, _) => ShowGoSoFileManager(), "#5566F0"));
        featRow.Children.Add(ActionButton("📧 Outlook", (_, _) => OpenOutlookApp(), "#2563EB"));
        featRow.Children.Add(ActionButton("✨ Copilot", (_, _) => OpenCopilotApp(), "#7C3AED"));

        sp.Children.Add(new TextBlock { Text = "Wallpaper / Background", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 8) });
        var wallRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var name in new[] { "GoOS Wave", "Light Blue", "Dark Blue", "Light Purple", "Dark Purple", "Midnight", "Sunset", "Ocean", "Forest", "Neon", "Light" })
        {
            var n = name;
            wallRow.Children.Add(ActionButton(n, (_, _) => { _extras.WallpaperName = n; SaveExtras(); ApplyWallpaper(); Notify("Wallpaper", n + " applied.", "🖼"); }, _extras.WallpaperName == n ? "#2563EB" : "#5566F0"));
        }
        sp.Children.Add(wallRow);
        featRow.Children.Add(ActionButton("🤖 AI Assistant", (_, _) => ShowAiAssistant(), "#5566F0"));
        featRow.Children.Add(ActionButton("🗄 Data Store", (_, _) => ShowDataStore(), "#5566F0"));
        featRow.Children.Add(ActionButton("🛠 GoOS Dev Kit", (_, _) => ShowDevKit(), "#5566F0"));
        featRow.Children.Add(ActionButton("🧭 Setup Wizard (9 steps)", (_, _) => ShowSetupWizard(0), "#5566F0"));
        featRow.Children.Add(ActionButton("🚀 GoGaming Mode", (_, _) => ShowGamingMode(), "#7C3AED"));
        featRow.Children.Add(ActionButton("🔔 Notifications", (_, _) => ShowNotifications(), "#5566F0"));
        featRow.Children.Add(ActionButton("💳 GoSo Pay", (_, _) => ShowGoSoPay(), "#16A34A"));
        featRow.Children.Add(ActionButton("💿 GoOS Installer Assistant", (_, _) => ShowInstaller(), "#5566F0"));
        featRow.Children.Add(ActionButton("🖨 Devices, Drivers & Printers", (_, _) => ShowDevices(), "#5566F0"));
        featRow.Children.Add(ActionButton("🪟 Windows Apps & Games", (_, _) => ShowWindowsApps(), "#5566F0"));
        featRow.Children.Add(ActionButton("🤖 Android Apps & Games", (_, _) => ShowAndroidApps(), "#0E7490"));
        featRow.Children.Add(ActionButton("🔒 Lock Screen", (_, _) => LockGoOS(), "#5566F0"));
        featRow.Children.Add(ActionButton("📱 Link To GoOS", (_, _) => ShowPhoneLink(), "#0EA5E9"));
        featRow.Children.Add(ActionButton("🖥 Connect to Desktop", (_, _) => ShowRemoteDesktop(), "#0284C7"));
        featRow.Children.Add(ActionButton("🎮 Roblox", (_, _) => OpenRobloxApp(), "#DC2626"));
        featRow.Children.Add(ActionButton("☁ CloudSoft", (_, _) => ShowCloudSoft(), "#0EA5E9"));
        featRow.Children.Add(ActionButton("🧹 Clean Up for Space", (_, _) => ShowStorageCleanup(), "#16A34A"));
        featRow.Children.Add(ActionButton("⚡ Quick View", (_, _) => ShowQuickView(), "#0EA5E9"));
        featRow.Children.Add(ActionButton("🔄 GoOS Updates", (_, _) => ShowSoftwareUpdate(), "#5566F0"));
        featRow.Children.Add(ActionButton("🖥 Device Manager", (_, _) => ShowDeviceManager(), "#5566F0"));
        featRow.Children.Add(ActionButton("📊 Task Manager", (_, _) => ShowTaskManager(), "#5566F0"));
        featRow.Children.Add(ActionButton("❤ GoOS Health", (_, _) => ShowGoOSHealth(), "#16A34A"));
        featRow.Children.Add(ActionButton("⌨ Command Prompt", (_, _) => ShowCommandPrompt(), "#334155"));
        featRow.Children.Add(ActionButton("🛡 AntiSoft", (_, _) => ShowAntiSoft(), "#0EA5E9"));
        featRow.Children.Add(ActionButton("🌐 GoSo Store Community", (_, _) => ShowGoSoStoreCommunity(), "#7C3AED"));
        featRow.Children.Add(ActionButton("🎯 Game Bar", (_, _) => ToggleGameBar(), "#7C3AED"));
        featRow.Children.Add(ActionButton("✏ Pen / Draw", (_, _) => TogglePen(), "#38BDF8"));
        featRow.Children.Add(ActionButton("💿 Switch OS", (_, _) => ShowSwitchOs(), "#2563EB"));
        featRow.Children.Add(ActionButton("🕹 GamingGo Subscription", (_, _) => ShowGamingGo(), "#F59E0B"));
        featRow.Children.Add(ActionButton("👨‍👩‍👧 Family Settings", (_, _) => ShowFamilySettings(), "#34D399"));
        featRow.Children.Add(ActionButton("👤 Switch Accounts", (_, _) => ShowAccounts(), "#6366F1"));
        featRow.Children.Add(ActionButton("🎵 Music Player", (_, _) => ShowMusic(), "#22C55E"));
        featRow.Children.Add(ActionButton("🔊 Test Notification + Sound", (_, _) => Notify("GoOS notifications", "Notifications, toasts and sound effects are working.", "🔔", GoSound.Notify), "#5566F0"));
        sp.Children.Add(featRow);

        sp.Children.Add(new TextBlock { Text = "Screen, Rotation & Cursor", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 8) });
        var screenRow = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        screenRow.Children.Add(ActionButton(_extras.AutoRotate ? "Auto-rotate: ON" : "Auto-rotate: OFF", (_,_) => { _extras.AutoRotate = !_extras.AutoRotate; SaveExtras(); ApplyOrientationLayout(); ShowSettings(); }, _extras.AutoRotate ? "#16A34A" : "#5566F0"));
        screenRow.Children.Add(ActionButton("Rotate 90°", (_,_) => { _extras.Rotation = (_extras.Rotation + 90) % 360; SaveExtras(); ApplyOrientationLayout(); Notify("Screen","Rotation set to "+_extras.Rotation+"°","🔄"); ShowSettings(); }, "#5566F0"));
        screenRow.Children.Add(ActionButton("Fit Screen Now", (_,_) => { ApplyOrientationLayout(); Notify("Screen","Layout refit for current screen.","🖥"); }, "#0EA5E9"));
        sp.Children.Add(screenRow);
        sp.Children.Add(new TextBlock { Text = "Mouse cursor style", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0,0,0,6) });
        var curRow = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        foreach (var c in new[] { "GoOS", "Windows", "Crosshair", "Hand", "Pen", "Gaming" })
        {
            var name = c;
            curRow.Children.Add(ActionButton(name, (_,_) => { ApplyCursorStyle(name); ShowSettings(); Notify("Cursor", name+" cursor selected.","🖱"); }, _cursorStyle==name?"#2563EB":"#5566F0"));
        }
        sp.Children.Add(curRow);

        sp.Children.Add(new TextBlock { Text = "Power & USB", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 8) });
        var powerRow = new WrapPanel { Margin = new Thickness(0,0,0,8) };
        powerRow.Children.Add(ActionButton("Device & Power Status", (_,_) => ShowDevices(), "#0EA5E9"));
        powerRow.Children.Add(ActionButton("Open USB/Drives", (_,_) => { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:MyComputerFolder") { UseShellExecute = true }); } catch {} }, "#5566F0"));
        powerRow.Children.Add(ActionButton("Windows Power Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:powersleep") { UseShellExecute = true }); } catch {} }, "#5566F0"));
        sp.Children.Add(powerRow);

        sp.Children.Add(new TextBlock { Text = "Auto-Open on Login", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = "Status: " + (IsAutoStartEnabled() ? "ON - GoOS Watcher starts at Windows login" : "OFF"), Foreground = Brush("#67E8F9"), Margin = new Thickness(0, 0, 0, 8) });
        var autoRow = new WrapPanel();
        autoRow.Children.Add(ActionButton("Enable Auto-Open on Login", (_, _) => SetAutoStart(true), "#5566F0"));
        autoRow.Children.Add(ActionButton("Disable Auto-Open on Login", (_, _) => SetAutoStart(false)));
        sp.Children.Add(autoRow);

        sp.Children.Add(new TextBlock { Text = "Security & Lock (PIN / Password)", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "Status: " + ((_extras.LockPinEnabled && !string.IsNullOrWhiteSpace(_extras.LockPin)) ? "ON - " + (_extras.LockPinIsPassword ? "Password" : "PIN") + " required to unlock" : "OFF - no PIN/password set"), Foreground = Brush("#67E8F9"), Margin = new Thickness(0, 0, 0, 8) });
        var pinBox = new PasswordBox { Width = 220, Margin = new Thickness(0, 0, 8, 6), ToolTip = "Set a PIN (4-12 digits) or password", Background = Brush("#0E1630"), Foreground = Brush("#EEF2FF"), BorderBrush = Brush("#334175") };
        var isPassCheck = new CheckBox { Content = "Use a password (letters + numbers)", IsChecked = _extras.LockPinIsPassword, Foreground = Brush("#D7E2FF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) };
        var secRow = new WrapPanel();
        secRow.Children.Add(new TextBlock { Text = "New PIN/password: ", Foreground = Brush("#D7E2FF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
        secRow.Children.Add(pinBox);
        secRow.Children.Add(isPassCheck);
        secRow.Children.Add(ActionButton("Set PIN/Password", (_, _) =>
        {
            var v = pinBox.Password ?? "";
            bool pass = isPassCheck.IsChecked == true;
            if (pass && v.Length < 6) { MessageBox.Show("Password must be at least 6 characters.", "GoOS Security"); return; }
            if (!pass && (v.Length < 4 || v.Length > 12 || !v.All(char.IsDigit))) { MessageBox.Show("PIN must be 4-12 digits.", "GoOS Security"); return; }
            _extras.LockPin = v; _extras.LockPinIsPassword = pass; _extras.LockPinEnabled = true; SaveExtras();
            MessageBox.Show((pass ? "Password" : "PIN") + " set. It will be required on the lock screen.", "GoOS Security");
            ShowSettings();
        }, "#2563EB"));
        secRow.Children.Add(ActionButton("Clear PIN/Password", (_, _) => { _extras.LockPin = ""; _extras.LockPinEnabled = false; _extras.LockPinIsPassword = false; SaveExtras(); MessageBox.Show("Lock PIN/password cleared.", "GoOS Security"); ShowSettings(); }));
        secRow.Children.Add(ActionButton("Lock Now", (_, _) => LockGoOS(), "#5566F0"));
        sp.Children.Add(secRow);

        sp.Children.Add(new TextBlock { Text = "Selection and Input", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "• White square outline = current selection. Move it with keyboard arrows, game controller (D-pad / left stick), mouse or touch.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Select: Enter / Space / mouse click / tap / controller A.  Back: Esc / controller B.  Guide: Esc / controller Start.  Keyboard: F2 / controller X.  Search: controller Y.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• On-screen keyboard: F2, top-bar Keyboard button, controller X, or tap the button on text fields. Supports Copy, Paste, Cut, Select All.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
        var inputRow = new WrapPanel();
        inputRow.Children.Add(ActionButton("Open On-Screen Keyboard", (_, _) => ToggleOsk(), "#5566F0"));
        inputRow.Children.Add(ActionButton("Run Self Test", (_, _) => RunSelfTest(), "#5566F0"));
        inputRow.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
        inputRow.Children.Add(ActionButton("Reset Local Data", (_, _) =>
        {
            if (File.Exists(_chatFile)) File.Delete(_chatFile);
            if (File.Exists(_libraryFile)) File.Delete(_libraryFile);
            if (File.Exists(_friendsFile)) File.Delete(_friendsFile);
            _friends.Clear(); LoadAll(); EnsureDefaults(); ShowSettings(); MessageBox.Show("Demo data reset.");
        }));
        sp.Children.Add(inputRow);

        sp.Children.Add(new TextBlock { Text = "GoOS Runtime / Compatibility", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "• GoTon (Wine/Proton-style layer): included with GoOS Linux/GoTon package", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(new TextBlock { Text = "• Wine compatibility: supported via GoTon/Wine layer (Linux runtime)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(new TextBlock { Text = "• CPU: " + RuntimeInformation.ProcessArchitecture + "  |  OS: " + RuntimeInformation.OSDescription, Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Targets: Intel / AMD / Snapdragon (ARM64) via GoOS builds & GoTon config", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Wi-Fi game share: available on game cards (same network)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Voice chat: LAN voice channel over UDP 50555 (Voice Chat app)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Esc: Guide menu (desktop windows, shut down, restart, exit)", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void SetAutoStart(bool enable)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (enable)
            {
                var watch = Path.Combine(_root, "GoOS-Watch.exe");
                var target = File.Exists(watch) ? watch : Path.Combine(_root, "GoOS.exe");
                key.SetValue("GoOSConsoleWatcher", "\"" + target + "\"");
                MessageBox.Show("Auto-open on login enabled.\nGoOS Watcher will start when Windows logs in.", "GoOS");
            }
            else
            {
                key.DeleteValue("GoOSConsoleWatcher", false);
                MessageBox.Show("Auto-open on login disabled.", "GoOS");
            }
            ShowSettings();
        }
        catch (Exception ex) { MessageBox.Show("Could not update auto-start: " + ex.Message, "GoOS"); }
    }

    private void RunSelfTest()
    {
        var checks = new List<string>();
        void Check(string name, Func<bool> fn) { try { checks.Add((fn() ? "[OK] " : "[FAIL] ") + name); } catch (Exception ex) { checks.Add("[FAIL] " + name + " - " + ex.Message); } }
        Check("Data folder exists", () => Directory.Exists(_dataDir));
        Check("Library file writable", () => { SaveJson(_libraryFile, _library); return File.Exists(_libraryFile); });
        Check("Chat file writable", () => { SaveJson(_chatFile, _chat); return File.Exists(_chatFile); });
        foreach (var g in PreinstalledGames()) Check("Preinstalled game: " + g.Name, () => File.Exists(g.Path));
        Check("Tracker exists", () => File.Exists(Path.Combine(_root, "tracker", "tracker.html")));
        Check("Watch exe exists", () => File.Exists(Path.Combine(_root, "GoOS-Watch.exe")));
        Check("Store install folder writable", () => { var d = Path.Combine(_root, "games"); Directory.CreateDirectory(d); return Directory.Exists(d); });
        Check("Clipboard available", () => { try { Clipboard.ContainsText(); return true; } catch { return false; } });
        Check("XInput controller library", () => { try { XInputGetState(0, out _); return true; } catch { return false; } });
        Check("WebView2 runtime (YouTube/modern iframe)", () => { try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); } catch { return false; } });
        Check("GoSo Store catalog: 3000 games", () => GoSoCatalog.Games.Count == 3000);
        Check("GoSo Store catalog: 3000 apps", () => GoSoCatalog.Apps.Count == 3000);
        Check("Data store folder writable (settings.json)", () => { SaveSettings(); return File.Exists(_settingsFile); });
        Check("Accounts store writable (accounts.json)", () => { AccountStore.Save(_accountsFile, _accounts); return File.Exists(_accountsFile); });
        Check("AI history file", () => { SaveJson(_aiHistoryFile, _aiHistory); return true; });
        Check("Setup wizard state", () => _setupStep >= 0 && _setupStep < SetupStepCount);
        var msg = string.Join("\n", checks);
        var fails = checks.Count(c => c.StartsWith("[FAIL]"));
        MessageBox.Show(msg + "\n\n" + (checks.Count - fails) + "/" + checks.Count + " passed", fails == 0 ? "Self Test Passed" : "Self Test");
    }

    // ================= Guide menu (Esc) =================
    private void ToggleGuide()
    {
        if (GuideOverlay.Visibility == Visibility.Visible) { GuideOverlay.Visibility = Visibility.Collapsed; return; }
        RefreshWindowList();
        GuideOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(new Action(() => { try { if (WindowList.Items.Count > 0) WindowList.SelectedIndex = 0; WindowList.Focus(); } catch { } }), DispatcherPriority.Input);
    }

    private void RefreshWindowList()
    {
        WindowList.Items.Clear();
        _windowHandles.Clear();
        try
        {
            foreach (var p in Process.GetProcesses().OrderBy(p => p.MainWindowTitle))
            {
                try
                {
                    if (p.Id == Environment.ProcessId) continue;
                    if (p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    _windowHandles.Add(p.MainWindowHandle);
                    WindowList.Items.Add(p.MainWindowTitle);
                }
                catch { }
            }
        }
        catch { }
        if (WindowList.Items.Count == 0) WindowList.Items.Add("(no open desktop windows)");
    }

    private void WindowList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var i = WindowList.SelectedIndex;
            if (i >= 0 && i < _windowHandles.Count) SwitchToWindow(_windowHandles[i]);
            e.Handled = true;
        }
    }

    private void SwitchWindow_Click(object sender, RoutedEventArgs e)
    {
        var i = WindowList.SelectedIndex;
        if (i < 0 || i >= _windowHandles.Count) { MessageBox.Show("Select a window first."); return; }
        SwitchToWindow(_windowHandles[i]);
    }

    private void WindowList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var i = WindowList.SelectedIndex;
        if (i >= 0 && i < _windowHandles.Count) SwitchToWindow(_windowHandles[i]);
    }

    private void SwitchToWindow(IntPtr hwnd)
    {
        try
        {
            GuideOverlay.Visibility = Visibility.Collapsed;
            WindowState = WindowState.Minimized;
            ShowWindow(hwnd, 9); // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
        catch { }
    }

    private void GuideClose_Click(object sender, RoutedEventArgs e)
    {
        GuideOverlay.Visibility = Visibility.Collapsed;
    }

    private void Shutdown_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Shut down this PC now?", "GoOS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Restart this PC now?", "GoOS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void ExitDesktop_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // ================= Games / library / account helpers =================
    private bool _playForgeDownloading;
    private async void EnsurePlayForgeInstalled()
    {
        try
        {
            var gamesDir = Path.Combine(_root, "games");
            var target = Path.Combine(gamesDir, "PlayForge.exe");
            if (File.Exists(target)) return;
            var alt = Path.Combine(_root, "PlayForge-1.0.0.exe");
            if (File.Exists(alt)) { Directory.CreateDirectory(gamesDir); File.Copy(alt, target, true); return; }
            if (_playForgeDownloading) return;
            _playForgeDownloading = true;
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GoOS/26G03");
            var url = "https://github.com/GoSo-Softweres-Real/PlayForge/releases/download/v1.0.0/PlayForge-1.0.0.exe";
            Directory.CreateDirectory(Path.Combine(_root, "games"));
            var tmp = target + ".download";
            using (var resp = await http.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
                await resp.Content.CopyToAsync(fs);
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
        }
        catch { }
        finally { _playForgeDownloading = false; }
    }

    private void LaunchGame(GameItem g)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(g.Path) || !File.Exists(g.Path)) {
                if (string.Equals(g.Name, "PlayForge", StringComparison.OrdinalIgnoreCase)) { EnsurePlayForgeInstalled(); ShowPlayForge(); return; }
                MessageBox.Show("Game not found: " + g.Path, "GoOS"); return;
            }
            var ext = Path.GetExtension(g.Path).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm") ShowFrame(g.Path, g.Name);
            else Process.Start(new ProcessStartInfo(g.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Path) ?? _root });
            _chat.Add(new ChatMessage { From = "System", Text = "Launched " + g.Name + ".", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
        catch (Exception ex) { MessageBox.Show("Could not launch game: " + ex.Message, "GoOS"); }
    }

    private void AddGame()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Add a game or app", Filter = "Games/Apps|*.exe;*.lnk;*.bat;*.url;*.html;*.htm|All files|*.*" };
        if (dlg.ShowDialog() != true) return;
        var name = Path.GetFileNameWithoutExtension(dlg.FileName);
        if (_library.Any(x => x.Path.Equals(dlg.FileName, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Already in library."); return; }
        int nextOrder = (_library.Count == 0 ? 0 : _library.Max(x => x.Order)) + 1;
        var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        var kind = ext == ".html" || ext == ".htm" ? "Added Web App/Game" : "Installed App";
        var isGame = ext == ".html" || ext == ".htm" ? name.Contains("game", StringComparison.OrdinalIgnoreCase) : false;
        _library.Add(new GameItem { Name = name, Path = dlg.FileName, Kind = kind, Description = "Added by you", Group = isGame ? "Games" : "Apps", Icon = isGame ? "🎮" : "🧩", Order = nextOrder });
        SaveJson(_libraryFile, _library);
        ShowLibrary();
    }

    private void ScanGames()
    {
        var gamesDir = Path.Combine(_root, "games");
        int added = 0;
        if (Directory.Exists(gamesDir))
        {
            foreach (var f in Directory.GetFiles(gamesDir, "*.html"))
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (!_library.Any(x => x.Path.Equals(f, StringComparison.OrdinalIgnoreCase)))
                { _library.Add(new GameItem { Name = name, Path = f, Kind = "Local Game", Description = "Found in games folder", Group = "Games", Icon = "🎮", Order = (_library.Count == 0 ? 0 : _library.Max(x => x.Order)) + 1 }); added++; }
            }
        }
        SaveJson(_libraryFile, _library);
        MessageBox.Show("Scan complete. Added " + added + " game(s).", "GoOS");
        ShowLibrary();
    }

    private void OpenFolder(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void Tracker_Click(object s, RoutedEventArgs e)
    {
        var p = Path.Combine(_root, "tracker", "tracker.html");
        if (File.Exists(p)) ShowFrame(p, "Tracker / Map");
        else MessageBox.Show("Tracker not found on USB. Expected: " + Path.Combine("tracker", "tracker.html"));
    }

    // ================= Controller (XInput) =================
    private void StartControllerPolling()
    {
        _controllerTimer.Interval = TimeSpan.FromMilliseconds(50);
        _controllerTimer.Tick += (_, _) => PollController();
        _controllerTimer.Start();
    }

    private void UpdateInputStatus()
    {
        var parts = new List<string> { "Keyboard", "Mouse", "Touch" };
        if (_controllerIndex >= 0) parts.Add("Controller P" + (_controllerIndex + 1));
        InputStatus.Text = "Input: " + string.Join(" - ", parts);
    }

    private void PollController()
    {
        if (_noXInput) return;
        bool found = false; int idx = -1;
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out _) == 0) { found = true; idx = (int)i; break; }
            }
        }
        catch (DllNotFoundException) { _noXInput = true; return; }
        catch (EntryPointNotFoundException) { _noXInput = true; return; }
        catch { return; }

        if (!found)
        {
            if (_controllerIndex >= 0) { _controllerIndex = -1; UpdateInputStatus(); }
            _controllerButtons = 0;
            return;
        }
        if (_controllerIndex != idx) { _controllerIndex = idx; UpdateInputStatus(); }

        XInputGetState((uint)idx, out var st);
        uint cur = st.Gamepad.wButtons;
        const short dead = 16000;
        if (st.Gamepad.sThumbLX < -dead) cur |= 0x0004;
        if (st.Gamepad.sThumbLX > dead) cur |= 0x0008;
        if (st.Gamepad.sThumbLY > dead) cur |= 0x0001;
        if (st.Gamepad.sThumbLY < -dead) cur |= 0x0002;

        uint pressed = cur & ~_controllerButtons;
        var now = DateTime.UtcNow;

        // buttons (non-direction) on press
        HandleControllerButtons(pressed & 0xFFF0);

        // direction: on press or auto-repeat
        uint dirNow = cur & 0x000F;
        if (dirNow != 0)
        {
            if ((pressed & 0x000F) != 0) { HandleControllerButtons(pressed & 0x000F); _controllerRepeatAt = now.AddMilliseconds(400); }
            else if (now >= _controllerRepeatAt) { HandleControllerButtons(dirNow); _controllerRepeatAt = now.AddMilliseconds(110); }
        }
        _controllerButtons = cur;
    }

    private void HandleControllerButtons(uint buttons)
    {
        if (buttons == 0) return;
        if ((buttons & 0x0001) != 0) NavigateFocus(FocusNavigationDirection.Up);
        if ((buttons & 0x0002) != 0) NavigateFocus(FocusNavigationDirection.Down);
        if ((buttons & 0x0004) != 0) NavigateFocus(FocusNavigationDirection.Left);
        if ((buttons & 0x0008) != 0) NavigateFocus(FocusNavigationDirection.Right);
        if ((buttons & 0x0010) != 0) ToggleGuide();      // Start
        if ((buttons & 0x0020) != 0) ControllerBack();   // Back
        if ((buttons & 0x0100) != 0) CycleTab(-1);       // LB
        if ((buttons & 0x0200) != 0) CycleTab(1);        // RB
        if ((buttons & 0x1000) != 0) InvokeFocused();    // A
        if ((buttons & 0x2000) != 0) ControllerBack();   // B
        if ((buttons & 0x4000) != 0) ToggleOsk();        // X
        if ((buttons & 0x8000) != 0) FocusSearch();      // Y
    }

    private void OpenYouTubeApp()
    {
        ShowFrame("https://www.youtube.com/", "YouTube");
    }

    private void OpenChatGptApp()
    {
        ShowFrame("https://chatgpt.com/", "ChatGPT");
    }

    private void OpenChromeApp()
    {
        // Runs inside the GoOS embedded frame (WebView2 Chromium engine, legacy WebBrowser fallback)
        ShowFrame("https://www.google.com/", "Google Chrome");
    }

    private FrameworkElement BuildHeroBanner()
    {
        var border = new Border
        {
            Height = 320, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 18), ClipToBounds = true,
            Background = Brush("#0F1A3D"), BorderBrush = Brush("#4C5FE0"), BorderThickness = new Thickness(2)
        };
        var grid = new Grid();
        try
        {
            var img = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/hero-banner.png")), Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            grid.Children.Add(img);
        }
        catch { }
        var overlay = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(240, 5, 8, 12), 0.0),
                    new GradientStop(Color.FromArgb(150, 5, 8, 12), 0.5),
                    new GradientStop(Color.FromArgb(0, 5, 8, 12), 1.0)
                }
            }
        };
        grid.Children.Add(overlay);
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(34, 0, 0, 0), MaxWidth = 760 };
        sp.Children.Add(new TextBlock { Text = "GoOS", FontSize = 54, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
        sp.Children.Add(new TextBlock { Text = "Just Play. Play Anywhere.", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Brush("#A5C8FF"), Margin = new Thickness(0, 2, 0, 4) });
        sp.Children.Add(new TextBlock { Text = "Gaming console dashboard by GoSo Softwares - games, YouTube, ChatGPT, store, voice chat and more.", FontSize = 14, Foreground = Brush("#DCE4FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("▶ Play Neon Drift 3D", (_, _) => LaunchGame(PreinstalledGames()[0]), "#5566F0"));
        row.Children.Add(ActionButton("🛒 Open Store", (_, _) => ShowStore()));
        row.Children.Add(ActionButton("📺 YouTube", (_, _) => OpenYouTubeApp()));
        row.Children.Add(ActionButton("🤖 ChatGPT", (_, _) => OpenChatGptApp()));
        sp.Children.Add(row);
        grid.Children.Add(sp);
        border.Child = grid;
        return border;
    }

    // ================= Wi-Fi share =================
    private string GetLocalIp()
    {
        try
        {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            foreach (var ip in host.AddressList) if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return ip.ToString();
        }
        catch { }
        return "127.0.0.1";
    }

    private void ShareGameOverWifi(GameItem g)
    {
        try
        {
            if (!File.Exists(g.Path)) { MessageBox.Show("Game file not found."); return; }
            StopShare();
            var ip = GetLocalIp();
            var port = 8765;
            _shareListener = new System.Net.HttpListener();
            var prefix = "http://" + ip + ":" + port + "/";
            try { _shareListener.Prefixes.Add(prefix); _shareListener.Start(); }
            catch
            {
                _shareListener = new System.Net.HttpListener();
                prefix = "http://127.0.0.1:" + port + "/";
                _shareListener.Prefixes.Add(prefix); _shareListener.Start();
            }
            _shareUrl = prefix;
            var path = g.Path;
            var name = Path.GetFileName(path);
            System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    while (_shareListener != null && _shareListener.IsListening)
                    {
                        var ctx = await _shareListener.GetContextAsync();
                        try
                        {
                            var bytes = File.ReadAllBytes(path);
                            ctx.Response.ContentType = "application/octet-stream";
                            ctx.Response.AddHeader("Content-Disposition", "attachment; filename=\"" + name + "\"");
                            ctx.Response.ContentLength64 = bytes.Length;
                            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                            ctx.Response.OutputStream.Close();
                        }
                        catch { try { ctx.Response.StatusCode = 500; ctx.Response.Close(); } catch { } }
                    }
                }
                catch { }
            });
            MessageBox.Show("Sharing '" + g.Name + "' over Wi-Fi.\n\nSend this link to your friend on the same Wi-Fi:\n" + _shareUrl, "GoOS Wi-Fi Share");
        }
        catch (Exception ex) { MessageBox.Show("Share failed: " + ex.Message, "GoOS Wi-Fi Share"); }
    }

    private void StopShare()
    {
        try { if (_shareListener != null) { _shareListener.Stop(); _shareListener.Close(); } } catch { }
        _shareListener = null; _shareUrl = "";
    }

    // ================= Store game templates (ES5 for IE iframe) =================
    // ================= Store game templates (ES5 for IE iframe) =================
    private const string PongHtml = """
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Pong Classic</title><style>html,body{margin:0;height:100%;background:#0A1030;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
var c=document.getElementById('c'),ctx=c.getContext('2d');var W,H;function rs(){W=c.width=window.innerWidth;H=c.height=window.innerHeight;}window.addEventListener('resize',rs);rs();
var py=0,ay=0,ball={x:0,y:0,vx:5,vy:3},ps=0,as=0,keys={};
window.addEventListener('keydown',function(e){keys[e.keyCode]=true;});window.addEventListener('keyup',function(e){keys[e.keyCode]=false;});
function reset(){ball.x=W/2;ball.y=H/2;ball.vx=(Math.random()>0.5?5:-5);ball.vy=(Math.random()*4-2);}
reset();
function loop(){requestAnimationFrame(loop);ctx.fillStyle='#0A1030';ctx.fillRect(0,0,W,H);
if(keys[38]||keys[87])py-=8;if(keys[40]||keys[83])py+=8;py=Math.max(0,Math.min(H-100,py));
if(ball.y>ay+55)ay+=5;if(ball.y<ay+45)ay-=5;ay=Math.max(0,Math.min(H-100,ay));
ball.x+=ball.vx;ball.y+=ball.vy;if(ball.y<0||ball.y>H)ball.vy*=-1;
if(ball.x<40&&ball.y>py&&ball.y<py+100&&ball.vx<0){ball.vx*=-1.05;ball.vy+=(ball.y-(py+50))*0.03;}
if(ball.x>W-40&&ball.y>ay&&ball.y<ay+100&&ball.vx>0){ball.vx*=-1.05;ball.vy+=(ball.y-(ay+50))*0.03;}
if(ball.x<0){as++;reset();}if(ball.x>W){ps++;reset();}
ctx.fillStyle='#6ccb5f';ctx.fillRect(20,py,12,100);ctx.fillRect(W-32,ay,12,100);
ctx.fillStyle='#fff';ctx.fillRect(ball.x-7,ball.y-7,14,14);
ctx.font='bold 32px Segoe UI';ctx.fillText('You '+ps,40,50);ctx.fillText('CPU '+as,W-160,50);
}
loop();</script></body></html>
""";

    private const string BrickHtml = """
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Brick Quest</title><style>html,body{margin:0;height:100%;background:#0A1030;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
var c=document.getElementById('c'),ctx=c.getContext('2d');var W,H;function rs(){W=c.width=window.innerWidth;H=c.height=window.innerHeight;}window.addEventListener('resize',rs);rs();
var px=0,ball={x:0,y:0,vx:4,vy:-4},bricks=[],keys={},score=0,won=false,dead=false;
window.addEventListener('keydown',function(e){keys[e.keyCode]=true;});window.addEventListener('keyup',function(e){keys[e.keyCode]=false;});
function init(){bricks=[];for(var r=0;r<5;r++)for(var q=0;q<9;q++)bricks.push({x:40+q*72,y:50+r*30,w:64,h:20,alive:true,color:['#ff6b6b','#ffd166','#6ccb5f','#4dd2ff','#c77dff'][r]});ball.x=W/2;ball.y=H-120;ball.vx=4;ball.vy=-4;score=0;won=false;dead=false;}
init();
function loop(){requestAnimationFrame(loop);ctx.fillStyle='#0A1030';ctx.fillRect(0,0,W,H);
if(keys[37]||keys[65])px-=9;if(keys[39]||keys[68])px+=9;px=Math.max(0,Math.min(W-130,px));
if(!dead&&!won){
ball.x+=ball.vx;ball.y+=ball.vy;if(ball.x<10||ball.x>W-10)ball.vx*=-1;if(ball.y<10)ball.vy*=-1;
if(ball.y>H-70&&ball.y<H-45&&ball.x>px&&ball.x<px+130&&ball.vy>0){ball.vy=-Math.abs(ball.vy);ball.vx+=(ball.x-(px+65))*0.04;}
if(ball.y>H){dead=true;}
for(var i=0;i<bricks.length;i++){var b=bricks[i];if(!b.alive)continue;if(ball.x>b.x&&ball.x<b.x+b.w&&ball.y>b.y&&ball.y<b.y+b.h){b.alive=false;ball.vy*=-1;score+=10;}}
var left=0;for(var j=0;j<bricks.length;j++)if(bricks[j].alive)left++;if(left===0)won=true;
}
for(var k=0;k<bricks.length;k++){var bb=bricks[k];if(bb.alive){ctx.fillStyle=bb.color;ctx.fillRect(bb.x,bb.y,bb.w,bb.h);}}
ctx.fillStyle='#6ccb5f';ctx.fillRect(px,H-60,130,16);ctx.fillStyle='#fff';ctx.beginPath();ctx.arc(ball.x,ball.y,8,0,Math.PI*2);ctx.fill();
ctx.font='bold 26px Segoe UI';ctx.fillText('Score: '+score,20,32);
if(dead||won){ctx.font='bold 46px Segoe UI';ctx.fillText(won?'You Win!':'Game Over',W/2-140,H/2);ctx.font='18px Segoe UI';ctx.fillText(dead?'Click to restart':'Click to play again',W/2-90,H/2+40);
ctx.canvas.onclick=function(){init();};}
}
loop();</script></body></html>
""";

    private const string SnakeHtml = """
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Snake Neon</title><style>html,body{margin:0;height:100%;background:#0A1030;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
var c=document.getElementById('c'),ctx=c.getContext('2d');var W,H;function rs(){W=c.width=window.innerWidth;H=c.height=window.innerHeight;}window.addEventListener('resize',rs);rs();
var cell=24,cols=0,rows=0,snake=[],dir={x:1,y:0},food={x:0,y:0},score=0,dead=false,last=0,tick=110;
function init(){cols=Math.floor(W/cell);rows=Math.floor(H/cell);snake=[{x:Math.floor(cols/2),y:Math.floor(rows/2)}];dir={x:1,y:0};score=0;dead=false;tick=110;placeFood();}
function placeFood(){food.x=Math.floor(Math.random()*cols);food.y=Math.floor(Math.random()*rows);}
window.addEventListener('keydown',function(e){var k=e.keyCode;if((k===37||k===65)&&dir.x===0)dir={x:-1,y:0};if((k===39||k===68)&&dir.x===0)dir={x:1,y:0};if((k===38||k===87)&&dir.y===0)dir={x:0,y:-1};if((k===40||k===83)&&dir.y===0)dir={x:0,y:1};});
function step(){if(dead)return;var h={x:snake[0].x+dir.x,y:snake[0].y+dir.y};
if(h.x<0||h.y<0||h.x>=cols||h.y>=rows){dead=true;return;}
for(var i=0;i<snake.length;i++)if(snake[i].x===h.x&&snake[i].y===h.y){dead=true;return;}
snake.unshift(h);
if(h.x===food.x&&h.y===food.y){score+=10;tick=Math.max(50,tick-2);placeFood();}else snake.pop();}
function loop(ts){requestAnimationFrame(loop);if(!last)last=ts;if(ts-last>=tick){last=ts;step();}
ctx.fillStyle='#0A1030';ctx.fillRect(0,0,W,H);
for(var i=0;i<snake.length;i++){var s=snake[i];ctx.fillStyle=i===0?'#6ccb5f':'#2f8f5b';ctx.fillRect(s.x*cell+1,s.y*cell+1,cell-2,cell-2);}
ctx.fillStyle='#ff4d6d';ctx.fillRect(food.x*cell+3,food.y*cell+3,cell-6,cell-6);
ctx.font='bold 26px Segoe UI';ctx.fillStyle='#fff';ctx.fillText('Score: '+score,20,32);
if(dead){ctx.font='bold 46px Segoe UI';ctx.fillText('Game Over',W/2-120,H/2);ctx.font='18px Segoe UI';ctx.fillText('Click to restart',W/2-70,H/2+40);}
}
init();c.onclick=init;loop();</script></body></html>
""";
}

public class GameItem
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public string Group { get; set; } = "";
    public int Order { get; set; }
    public string CatalogId { get; set; } = "";
    public string Icon { get; set; } = "";
}
public class FriendItem { public string Name { get; set; } = ""; public string AccountId { get; set; } = ""; public string Contact { get; set; } = ""; public string Status { get; set; } = "Offline"; }
public class ChatMessage { public string From { get; set; } = ""; public string Text { get; set; } = ""; public string Time { get; set; } = ""; }
public class GoSoAccount
{
    public string AccountId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Salt { get; set; } = "";
    public string Bio { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public bool SignedIn { get; set; }
}
public class AppSettings
{
    public bool VoiceEnabled { get; set; }
    public bool SetupComplete { get; set; }
    public string Language { get; set; } = "English (US)";
    public string Region { get; set; } = "United States";
    public string ThemeName { get; set; } = "Blue + Purple (GoOS)";
    public string UpdateChannel { get; set; } = "stable";
    public string UpdateApiUrl { get; set; } = "";
    public bool AutoUpdateCheck { get; set; } = true;
    public string LastUpdateCheck { get; set; } = "";
    public string LastUpdateVersion { get; set; } = "";
    public List<string> Groups { get; set; } = new();
}
public class StoreItem { public string Name { get; set; } = ""; public string Desc { get; set; } = ""; public string FileName { get; set; } = ""; public string Html { get; set; } = ""; public string Icon { get; set; } = ""; }

[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_GAMEPAD { public ushort wButtons; public byte bLeftTrigger; public byte bRightTrigger; public short sThumbLX; public short sThumbLY; public short sThumbRX; public short sThumbRY; }
[StructLayout(LayoutKind.Sequential)]
public struct XINPUT_STATE { public uint dwPacketNumber; public XINPUT_GAMEPAD Gamepad; }
