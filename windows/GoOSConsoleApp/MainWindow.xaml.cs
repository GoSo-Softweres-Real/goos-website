using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoOSConsoleApp;

public partial class MainWindow : Window
{
    // ---- Win32 for window switching ----
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private readonly string _root;
    private readonly string _dataDir;
    private readonly string _libraryFile;
    private readonly string _friendsFile;
    private readonly string _chatFile;
    private readonly string _settingsFile;
    private readonly string _accountFile;
    private readonly DispatcherTimer _clock = new();
    private readonly List<GameItem> _library = new();
    private readonly List<FriendItem> _friends = new();
    private readonly List<ChatMessage> _chat = new();
    private readonly List<IntPtr> _windowHandles = new();
    private GoSoAccount _account = new();
    private bool _voiceOn;
    private string _currentPage = "Home";
    private string _currentFramePath = "";
    private TextBox? _chatBox;
    private System.Net.HttpListener? _shareListener;
    private string _shareUrl = "";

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
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(Path.Combine(_root, "games"));

        LoadAll();
        EnsureDefaults();
        UpdateUserTile();

        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt");
        _clock.Start();
        ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt");

        ShowHome();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ToggleGuide();
            e.Handled = true;
        }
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
        SaveJson(_libraryFile, _library);
        if (_chat.Count == 0)
        {
            _chat.Add(new ChatMessage { From = "System", Text = "Welcome to GoOS. Just Play. Play Anywhere.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
    }

    private List<GameItem> PreinstalledGames() => new()
    {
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

    private Border Tile(string title, string subtitle, string bg, Action onClick, double w = 224, double h = 152, string icon = "", double fontSize = 20)
    {
        var border = new Border
        {
            Width = w, Height = h, Background = Brush(bg), CornerRadius = new CornerRadius(0),
            Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand, Padding = new Thickness(16)
        };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (!string.IsNullOrEmpty(icon))
        {
            grid.Children.Add(new TextBlock { Text = icon, Foreground = Brush("#FFFFFF"), FontSize = 34, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.95 });
        }
        var titleBlock = new TextBlock { Text = title, Foreground = Brush("#FFFFFF"), FontSize = fontSize, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetRow(titleBlock, 1);
        grid.Children.Add(titleBlock);
        if (!string.IsNullOrEmpty(subtitle))
        {
            var sub = new TextBlock { Text = subtitle, Foreground = Brush("#D6F5D6"), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
            var sp = new StackPanel();
            sp.Children.Add(titleBlock);
            sp.Children.Add(sub);
            Grid.SetRow(sp, 1);
            grid.Children.Add(sp);
        }
        border.Child = grid;
        border.MouseLeftButtonUp += (_, _) => { try { onClick(); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
        border.MouseEnter += (_, _) => border.Opacity = 0.85;
        border.MouseLeave += (_, _) => border.Opacity = 1.0;
        return border;
    }

    private Button ActionButton(string text, RoutedEventHandler handler, string? bg = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(16, 10, 16, 10), MinWidth = 150 };
        if (bg != null) b.Background = Brush(bg);
        b.Click += handler;
        return b;
    }

    private void SetPage(string title, string subtitle)
    {
        HideFrame();
        _currentPage = title;
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;
        ContentPanel.Children.Clear();
    }

    private void AddSection(string title)
    {
        ContentPanel.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 6, 0, 10) });
    }

    private WrapPanel TileGrid() => new() { Orientation = Orientation.Horizontal };

    // ================= iframe =================
    private void ShowFrame(string path, string title)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { MessageBox.Show($"Not found:\n{path}", "GoOS"); return; }
            _currentFramePath = path;
            PageTitle.Text = title;
            PageSubtitle.Text = "Running inside GoOS";
            FrameTitle.Text = System.IO.Path.GetFileName(path);
            ContentScroll.Visibility = Visibility.Collapsed;
            FrameHost.Visibility = Visibility.Visible;
            BackToDashboardBtn.Visibility = Visibility.Visible;
            PopOutBtn.Visibility = Visibility.Visible;
            EmbeddedBrowser.Visibility = Visibility.Visible;
            EmbeddedBrowser.Navigate(new Uri(path));
        }
        catch (Exception ex) { MessageBox.Show("Could not open in iframe: " + ex.Message, "GoOS"); }
    }

    private void HideFrame()
    {
        try { EmbeddedBrowser.Navigate("about:blank"); } catch { }
        _currentFramePath = "";
        FrameHost.Visibility = Visibility.Collapsed;
        EmbeddedBrowser.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Visible;
        FrameTitle.Text = "";
    }

    private void BackToDashboard_Click(object sender, RoutedEventArgs e) { HideFrame(); ShowHome(); }
    private void PopOut_Click(object sender, RoutedEventArgs e)
    {
        try { if (!string.IsNullOrWhiteSpace(_currentFramePath) && File.Exists(_currentFramePath)) Process.Start(new ProcessStartInfo(_currentFramePath) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    // ================= dashboard / tabs =================
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as Button)?.Tag?.ToString() ?? "home";
        switch (tag)
        {
            case "pins": ShowPins(); break;
            case "home": ShowHome(); break;
            case "games": ShowLibrary(); break;
            case "store": ShowStore(); break;
            case "apps": ShowApps(); break;
            case "music": ShowMusic(); break;
            case "settings": ShowSettings(); break;
            default: ShowHome(); break;
        }
    }
    private void UserTile_Click(object sender, MouseButtonEventArgs e) => ShowAccount();

    private void ShowHome()
    {
        SetPage("Home", "Xbox-style dashboard • GoSo Softwares • Just Play. Play Anywhere.");
        var grid = TileGrid();

        // featured tiles (like the big featured tiles row in Xbox dashboard)
        grid.Children.Add(Tile("Neon Drift 3D", "FEATURED • PLAY NOW", "#1B5E20", () => LaunchGame(PreinstalledGames()[0]), 462, 220, "▶", 28));
        grid.Children.Add(Tile("Space Arena 3D", "Featured 3D game", "#0D3B66", () => LaunchGame(PreinstalledGames()[2]), 462, 220, "★", 28));
        ContentPanel.Children.Add(grid);

        AddSection("Pins");
        var pins = TileGrid();
        pins.Children.Add(Tile("Neon Drift 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[0]), icon: "▶"));
        pins.Children.Add(Tile("Cube Runner 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[1]), icon: "▶"));
        pins.Children.Add(Tile("Space Arena 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[2]), icon: "▶"));
        pins.Children.Add(Tile("Store", "Install more games", "#107C10", ShowStore, icon: "■"));
        pins.Children.Add(Tile("Tracker / Map", "Console location", "#107C10", () => Tracker_Click(this, new RoutedEventArgs()), icon: "◎"));
        pins.Children.Add(Tile("Settings", "Console settings", "#107C10", ShowSettings, icon: "⚙"));
        ContentPanel.Children.Add(pins);
    }

    private void ShowPins()
    {
        SetPage("Pins", "Your pinned games and apps");
        var grid = TileGrid();
        grid.Children.Add(Tile("Neon Drift 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[0]), icon: "▶"));
        grid.Children.Add(Tile("Cube Runner 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[1]), icon: "▶"));
        grid.Children.Add(Tile("Space Arena 3D", "3D Game", "#107C10", () => LaunchGame(PreinstalledGames()[2]), icon: "▶"));
        grid.Children.Add(Tile("Store", "Install more games", "#107C10", ShowStore, icon: "■"));
        grid.Children.Add(Tile("Library", "All games and apps", "#107C10", ShowLibrary, icon: "☰"));
        grid.Children.Add(Tile("Tracker / Map", "Console location", "#107C10", () => Tracker_Click(this, new RoutedEventArgs()), icon: "◎"));
        grid.Children.Add(Tile("Chat", "Text chat", "#107C10", ShowChat, icon: "✉"));
        grid.Children.Add(Tile("GoSo Account", "Account ID", "#107C10", ShowAccount, icon: "●"));
        ContentPanel.Children.Add(grid);
    }

    private void ShowGamesDashboard()
    {
        SetPage("Games", "Preinstalled 3D games");
        var grid = TileGrid();
        foreach (var g in PreinstalledGames())
            grid.Children.Add(Tile(g.Name, g.Description, "#107C10", () => LaunchGame(g), 360, 200, "▶", 24));
        ContentPanel.Children.Add(grid);
        var btn = new WrapPanel();
        btn.Children.Add(ActionButton("Open Library", (_, _) => ShowLibrary(), "#107C10"));
        btn.Children.Add(ActionButton("Open Store", (_, _) => ShowStore()));
        ContentPanel.Children.Add(btn);
    }

    private void ShowLibrary()
    {
        SetPage("Library", "Your games and apps");
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        row.Children.Add(ActionButton("Add Game/App", (_, _) => AddGame(), "#107C10"));
        row.Children.Add(ActionButton("Scan USB for Games", (_, _) => ScanGames()));
        row.Children.Add(ActionButton("Open Games Folder", (_, _) => OpenFolder(Path.Combine(_root, "games"))));
        ContentPanel.Children.Add(row);
        foreach (var g in _library.OrderByDescending(x => x.Kind == "Preinstalled 3D").ThenBy(x => x.Name))
            ContentPanel.Children.Add(GameCard(g));
    }

    private Border GameCard(GameItem g)
    {
        var border = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 8) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#F2F2F2") });
        sp.Children.Add(new TextBlock { Text = $"{g.Kind} • {g.Description}", Foreground = Brush("#9A9A9A"), Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Play", (_, _) => LaunchGame(g), "#107C10"));
        row.Children.Add(ActionButton("Share over Wi-Fi", (_, _) => ShareGameOverWifi(g)));
        row.Children.Add(ActionButton("Details", (_, _) => MessageBox.Show($"{g.Name}\n\n{g.Description}\n\nPath: {g.Path}", "GoOS")));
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
        grid.Children.Add(Tile("Tracker / Map", "Console location + status", "#107C10", () => Tracker_Click(this, new RoutedEventArgs()), icon: "◎"));
        grid.Children.Add(Tile("Store", "Get more games", "#107C10", ShowStore, icon: "■"));
        grid.Children.Add(Tile("Chat", "Text chat", "#107C10", ShowChat, icon: "✉"));
        grid.Children.Add(Tile("GoSo Account", "Your account ID", "#107C10", ShowAccount, icon: "●"));
        grid.Children.Add(Tile("Friends", "Real friends list", "#107C10", ShowFriends, icon: "☰"));
        grid.Children.Add(Tile("Settings", "Console settings", "#107C10", ShowSettings, icon: "⚙"));
        ContentPanel.Children.Add(grid);
    }

    private void ShowMusic()
    {
        SetPage("Music", "Music & audio");
        var grid = TileGrid();
        grid.Children.Add(Tile("Voice Chat", _voiceOn ? "ON - tap to turn off" : "OFF - tap to turn on", "#107C10", ToggleVoice, icon: "♪"));
        grid.Children.Add(Tile("Music Library", "No tracks installed", "#262626", () => MessageBox.Show("No music installed yet. Add MP3 files to the USB and play them from desktop.", "GoOS Music"), icon: "♪"));
        ContentPanel.Children.Add(grid);
    }

    // ================= Store =================
    private List<StoreItem> StoreCatalog() => new()
    {
        new StoreItem{ Name="Pong Classic", Desc="Free retro paddle game", FileName="pong-classic.html", Html=PongHtml, Icon="▶" },
        new StoreItem{ Name="Brick Quest", Desc="Free brick breaker game", FileName="brick-quest.html", Html=BrickHtml, Icon="★" },
        new StoreItem{ Name="Snake Neon", Desc="Free neon snake game", FileName="snake-neon.html", Html=SnakeHtml, Icon="●" },
    };

    private void ShowStore()
    {
        SetPage("Store", "GoOS Store • free portable games (installed locally, works offline)");
        var ownedCount = StoreCatalog().Count(i => File.Exists(Path.Combine(_root, "games", i.FileName)));
        ContentPanel.Children.Add(new TextBlock { Text = $"Installed from store: {ownedCount}/{StoreCatalog().Count}", Foreground = Brush("#9A9A9A"), Margin = new Thickness(0,0,0,12) });
        var grid = TileGrid();
        foreach (var item in StoreCatalog())
        {
            var full = Path.Combine(_root, "games", item.FileName);
            var owned = File.Exists(full);
            grid.Children.Add(Tile(item.Name, owned ? "Owned • Installed" : item.Desc, owned ? "#1B5E20" : "#107C10", () => GetStoreItem(item), 300, 190, item.Icon, 24));
        }
        ContentPanel.Children.Add(grid);
        ContentPanel.Children.Add(new TextBlock { Text = "Click a game tile to install it free. Installed games appear in Library and Pins.", Foreground = Brush("#9A9A9A"), Margin = new Thickness(0,10,0,0) });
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
                if (existing == null)
                {
                    _library.Add(new GameItem { Name = item.Name, Path = full, Kind = "Store Game", Description = item.Desc });
                }
                else existing.Path = full;
                SaveJson(_libraryFile, _library);
                MessageBox.Show($"{item.Name} installed! Find it in Library / Pins.", "GoOS Store");
            }
            else
            {
                MessageBox.Show($"{item.Name} is already installed.", "GoOS Store");
            }
            ShowStore();
        }
        catch (Exception ex) { MessageBox.Show("Install failed: " + ex.Message, "GoOS Store"); }
    }

    // ================= Chat / Friends / Account =================
    private void ShowChat()
    {
        SetPage("Chat", "Text chat");
        var info = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 12) };
        var isp = new StackPanel();
        isp.Children.Add(new TextBlock { Text = $"Voice chat: {(_voiceOn ? "ON" : "OFF")}", Foreground = Brush("#F2F2F2"), FontSize = 16, FontWeight = FontWeights.SemiBold });
        var row = new WrapPanel();
        row.Children.Add(ActionButton(_voiceOn ? "Turn Voice Off" : "Turn Voice On", (_, _) => ToggleVoice(), "#107C10"));
        row.Children.Add(ActionButton("Clear Chat", (_, _) => { _chat.Clear(); SaveJson(_chatFile, _chat); ShowChat(); }));
        isp.Children.Add(row);
        info.Child = isp;
        ContentPanel.Children.Add(info);

        var inputRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var sendBtn = new Button { Content = "Send", Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(sendBtn, Dock.Right);
        _chatBox = new TextBox { Height = 36, VerticalContentAlignment = VerticalAlignment.Center };
        sendBtn.Click += (_, _) => { var t = _chatBox.Text.Trim(); if (string.IsNullOrWhiteSpace(t)) return; _chat.Add(new ChatMessage { From = "You", Text = t, Time = DateTime.Now.ToString("HH:mm") }); SaveJson(_chatFile, _chat); ShowChat(); };
        inputRow.Children.Add(sendBtn);
        inputRow.Children.Add(_chatBox);
        ContentPanel.Children.Add(inputRow);

        AddSection("Messages");
        foreach (var m in _chat.AsEnumerable().Reverse().Take(100))
        {
            ContentPanel.Children.Add(new Border
            {
                Background = Brush("#11171D"), CornerRadius = new CornerRadius(0), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock { Text = $"[{m.Time}] {m.From}: {m.Text}", Foreground = Brush("#F2F2F2"), TextWrapping = TextWrapping.Wrap }
            });
        }
    }

    private void ShowAccount()
    {
        SetPage("GoSo Account", "Real GoSo Softweres account (local profile) - no demo/fake");
        var card = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(18), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoSo Softweres Account", Foreground = Brush("#F2F2F2"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
        sp.Children.Add(new TextBlock { Text = "Account ID (share this so real people can add you):", Foreground = Brush("#A8B3BD") });
        var idRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
        var idBox = new TextBox { Text = _account.AccountId, Width = 260, Height = 34, IsReadOnly = true, VerticalContentAlignment = VerticalAlignment.Center };
        idRow.Children.Add(idBox);
        idRow.Children.Add(ActionButton("Copy ID", (_, _) => { try { Clipboard.SetText(_account.AccountId); MessageBox.Show("Account ID copied."); } catch { } }));
        sp.Children.Add(idRow);
        sp.Children.Add(new TextBlock { Text = "Display name (real name/handle)", Foreground = Brush("#A8B3BD") });
        var nameBox = new TextBox { Text = _account.DisplayName, Width = 320, Height = 34, Margin = new Thickness(0, 6, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock { Text = "Email (optional)", Foreground = Brush("#A8B3BD") });
        var emailBox = new TextBox { Text = _account.Email, Width = 320, Height = 34, Margin = new Thickness(0, 6, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        sp.Children.Add(emailBox);
        sp.Children.Add(ActionButton("Save Account", (_, _) => { _account.DisplayName = nameBox.Text.Trim(); _account.Email = emailBox.Text.Trim(); SaveJson(_accountFile, _account); UpdateUserTile(); MessageBox.Show("GoSo Account saved."); }, "#107C10"));
        sp.Children.Add(new TextBlock { Text = "Friends start at 0. Add real people by their GoSo Account ID or contact.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowFriends()
    {
        SetPage("Friends", "Real friends only (starts at 0). Add real people by GoSo Account ID / contact.");
        var add = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"Your GoSo Account ID: {_account.AccountId}", Foreground = Brush("#6CCB5F"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "Add a real friend (no fake/demo accounts)", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var form = new WrapPanel();
        var nameBox = new TextBox { Width = 160, Height = 36, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var idBox = new TextBox { Width = 180, Height = 36, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var contactBox = new TextBox { Width = 220, Height = 36, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "Real name / handle", Foreground = Brush("#A8B3BD") }, nameBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "GoSo Account ID", Foreground = Brush("#A8B3BD") }, idBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 8, 0), Children = { new TextBlock { Text = "Contact (optional)", Foreground = Brush("#A8B3BD") }, contactBox } });
        sp.Children.Add(form);
        sp.Children.Add(ActionButton("Add Real Friend", (_, _) =>
        {
            var name = nameBox.Text.Trim(); var acct = idBox.Text.Trim(); var contact = contactBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter a real name/handle."); return; }
            if (_friends.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && f.AccountId.Equals(acct, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Already added."); return; }
            _friends.Add(new FriendItem { Name = name, AccountId = acct, Contact = contact, Status = "Offline" });
            SaveJson(_friendsFile, _friends); ShowFriends();
        }, "#107C10"));
        add.Child = sp;
        ContentPanel.Children.Add(add);

        ContentPanel.Children.Add(new TextBlock { Text = $"Friends: {_friends.Count}", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        if (_friends.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "Friends is at 0. Share your GoSo Account ID so real people can add you, then add theirs here.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var f in _friends.ToList())
        {
            var card = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 8) };
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = $"{(f.Status == "Online" ? "●" : "○")} {f.Name}", Foreground = f.Status == "Online" ? Brush("#6CCB5F") : Brush("#A8B3BD"), FontSize = 18, FontWeight = FontWeights.SemiBold });
            s.Children.Add(new TextBlock { Text = $"{f.Status} • {f.AccountId} • {(string.IsNullOrWhiteSpace(f.Contact) ? "No contact added" : f.Contact)}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 4, 0, 8) });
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
        SetPage("Settings", "GoOS Gaming Console settings");
        var card = new Border { Background = Brush("#1A1A1A"), CornerRadius = new CornerRadius(0), Padding = new Thickness(18), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Console: GoOS Portable Gaming Console", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = "Version: 2.1.0  •  By GoSo Softwares", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = $"USB Root: {_root}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Mode: Portable (No Bootable USB)  •  Just Play. Play Anywhere.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 12) });

        sp.Children.Add(new TextBlock { Text = "Auto-Open on Login", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock { Text = "Status: " + (IsAutoStartEnabled() ? "ON - GoOS Watcher starts at Windows login" : "OFF"), Foreground = Brush("#6CCB5F"), Margin = new Thickness(0, 0, 0, 8) });
        var autoRow = new WrapPanel();
        autoRow.Children.Add(ActionButton("Enable Auto-Open on Login", (_, _) => SetAutoStart(true), "#107C10"));
        autoRow.Children.Add(ActionButton("Disable Auto-Open on Login", (_, _) => SetAutoStart(false)));
        sp.Children.Add(autoRow);

        var row = new WrapPanel();
        row.Children.Add(ActionButton("Run Self Test", (_, _) => RunSelfTest(), "#107C10"));
        row.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
        row.Children.Add(ActionButton("Reset Demo Data", (_, _) =>
        {
            if (File.Exists(_chatFile)) File.Delete(_chatFile);
            if (File.Exists(_libraryFile)) File.Delete(_libraryFile);
            if (File.Exists(_friendsFile)) File.Delete(_friendsFile);
            _friends.Clear(); LoadAll(); EnsureDefaults(); ShowSettings(); MessageBox.Show("Demo data reset.");
        }));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock { Text = "GoOS Runtime / Compatibility", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "• GoTon (Wine/Proton-style layer): included with GoOS Linux/GoTon package", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(new TextBlock { Text = "• Wine compatibility: supported via GoTon/Wine layer (Linux runtime)", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(new TextBlock { Text = "• CPU: " + RuntimeInformation.ProcessArchitecture + "  |  OS: " + RuntimeInformation.OSDescription, Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Targets: Intel / AMD / Snapdragon (ARM64) via GoOS builds & GoTon config", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Wi-Fi game share: available on game cards (same network)", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "• Esc: Guide menu (desktop windows, shut down, restart, exit)", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap });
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
                key.SetValue("GoOSConsoleWatcher", $"\"{target}\"");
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
        foreach (var g in PreinstalledGames()) Check($"Preinstalled game: {g.Name}", () => File.Exists(g.Path));
        Check("Tracker exists", () => File.Exists(Path.Combine(_root, "tracker", "tracker.html")));
        Check("Watch exe exists", () => File.Exists(Path.Combine(_root, "GoOS-Watch.exe")));
        Check("Store install folder writable", () => { var d = Path.Combine(_root, "games"); Directory.CreateDirectory(d); return Directory.Exists(d); });
        var msg = string.Join("\n", checks);
        var fails = checks.Count(c => c.StartsWith("[FAIL]"));
        MessageBox.Show(msg + $"\n\n{checks.Count - fails}/{checks.Count} passed", fails == 0 ? "Self Test Passed" : "Self Test");
    }

    // ================= Guide menu (Esc) =================
    private void ToggleGuide()
    {
        if (GuideOverlay.Visibility == Visibility.Visible) { GuideOverlay.Visibility = Visibility.Collapsed; return; }
        RefreshWindowList();
        GuideOverlay.Visibility = Visibility.Visible;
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
    private void LaunchGame(GameItem g)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(g.Path) || !File.Exists(g.Path)) { MessageBox.Show($"Game not found:\n{g.Path}", "GoOS"); return; }
            var ext = Path.GetExtension(g.Path).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm") ShowFrame(g.Path, g.Name);
            else Process.Start(new ProcessStartInfo(g.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Path) ?? _root });
            _chat.Add(new ChatMessage { From = "System", Text = $"Launched {g.Name}.", Time = DateTime.Now.ToString("HH:mm") });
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
        _library.Add(new GameItem { Name = name, Path = dlg.FileName, Kind = "Installed", Description = "Added by you" });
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
                { _library.Add(new GameItem { Name = name, Path = f, Kind = "Local Game", Description = "Found in games folder" }); added++; }
            }
        }
        SaveJson(_libraryFile, _library);
        MessageBox.Show($"Scan complete. Added {added} game(s).", "GoOS");
        ShowLibrary();
    }

    private void OpenFolder(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void ToggleVoice()
    {
        _voiceOn = !_voiceOn;
        _chat.Add(new ChatMessage { From = "System", Text = _voiceOn ? "Voice chat enabled." : "Voice chat disabled.", Time = DateTime.Now.ToString("HH:mm") });
        SaveJson(_chatFile, _chat);
        if (_currentPage == "Chat") ShowChat();
        else if (_currentPage == "Music") ShowMusic();
    }

    private void Tracker_Click(object s, RoutedEventArgs e)
    {
        var p = Path.Combine(_root, "tracker", "tracker.html");
        if (File.Exists(p)) ShowFrame(p, "Tracker / Map");
        else MessageBox.Show("Tracker not found on USB. Expected: tracker\\tracker.html");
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
            var prefix = $"http://{ip}:{port}/";
            try { _shareListener.Prefixes.Add(prefix); _shareListener.Start(); }
            catch
            {
                _shareListener = new System.Net.HttpListener();
                prefix = $"http://127.0.0.1:{port}/";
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
            MessageBox.Show($"Sharing '{g.Name}' over Wi-Fi.\n\nSend this link to your friend on the same Wi-Fi:\n{_shareUrl}", "GoOS Wi-Fi Share");
        }
        catch (Exception ex) { MessageBox.Show("Share failed: " + ex.Message, "GoOS Wi-Fi Share"); }
    }

    private void StopShare()
    {
        try { if (_shareListener != null) { _shareListener.Stop(); _shareListener.Close(); } } catch { }
        _shareListener = null; _shareUrl = "";
    }

    // ================= Store game templates (ES5 for IE iframe) =================
    private const string PongHtml = """
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Pong Classic</title><style>html,body{margin:0;height:100%;background:#071018;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
var c=document.getElementById('c'),ctx=c.getContext('2d');var W,H;function rs(){W=c.width=window.innerWidth;H=c.height=window.innerHeight;}window.addEventListener('resize',rs);rs();
var py=0,ay=0,ball={x:0,y:0,vx:5,vy:3},ps=0,as=0,keys={};
window.addEventListener('keydown',function(e){keys[e.keyCode]=true;});window.addEventListener('keyup',function(e){keys[e.keyCode]=false;});
function reset(){ball.x=W/2;ball.y=H/2;ball.vx=(Math.random()>0.5?5:-5);ball.vy=(Math.random()*4-2);}
reset();
function loop(){requestAnimationFrame(loop);ctx.fillStyle='#071018';ctx.fillRect(0,0,W,H);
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
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Brick Quest</title><style>html,body{margin:0;height:100%;background:#071018;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
var c=document.getElementById('c'),ctx=c.getContext('2d');var W,H;function rs(){W=c.width=window.innerWidth;H=c.height=window.innerHeight;}window.addEventListener('resize',rs);rs();
var px=0,ball={x:0,y:0,vx:4,vy:-4},bricks=[],keys={},score=0,won=false,dead=false;
window.addEventListener('keydown',function(e){keys[e.keyCode]=true;});window.addEventListener('keyup',function(e){keys[e.keyCode]=false;});
function init(){bricks=[];for(var r=0;r<5;r++)for(var q=0;q<9;q++)bricks.push({x:40+q*72,y:50+r*30,w:64,h:20,alive:true,color:['#ff6b6b','#ffd166','#6ccb5f','#4dd2ff','#c77dff'][r]});ball.x=W/2;ball.y=H-120;ball.vx=4;ball.vy=-4;score=0;won=false;dead=false;}
init();
function loop(){requestAnimationFrame(loop);ctx.fillStyle='#071018';ctx.fillRect(0,0,W,H);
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
<!doctype html><html><head><meta charset="utf-8"/><meta http-equiv="X-UA-Compatible" content="IE=edge"/><title>Snake Neon</title><style>html,body{margin:0;height:100%;background:#071018;color:#eaf2f7;font-family:Segoe UI;overflow:hidden}canvas{display:block;width:100%;height:100%}</style></head><body><canvas id="c"></canvas><script>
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
ctx.fillStyle='#071018';ctx.fillRect(0,0,W,H);
for(var i=0;i<snake.length;i++){var s=snake[i];ctx.fillStyle=i===0?'#6ccb5f':'#2f8f5b';ctx.fillRect(s.x*cell+1,s.y*cell+1,cell-2,cell-2);}
ctx.fillStyle='#ff4d6d';ctx.fillRect(food.x*cell+3,food.y*cell+3,cell-6,cell-6);
ctx.font='bold 26px Segoe UI';ctx.fillStyle='#fff';ctx.fillText('Score: '+score,20,32);
if(dead){ctx.font='bold 46px Segoe UI';ctx.fillText('Game Over',W/2-120,H/2);ctx.font='18px Segoe UI';ctx.fillText('Click to restart',W/2-70,H/2+40);}
}
init();c.onclick=init;loop();</script></body></html>
""";
}

public class GameItem { public string Name { get; set; } = ""; public string Path { get; set; } = ""; public string Kind { get; set; } = ""; public string Description { get; set; } = ""; }
public class FriendItem { public string Name { get; set; } = ""; public string AccountId { get; set; } = ""; public string Contact { get; set; } = ""; public string Status { get; set; } = "Offline"; }
public class ChatMessage { public string From { get; set; } = ""; public string Text { get; set; } = ""; public string Time { get; set; } = ""; }
public class GoSoAccount { public string AccountId { get; set; } = ""; public string DisplayName { get; set; } = ""; public string Email { get; set; } = ""; }
public class AppSettings { public bool VoiceEnabled { get; set; } }
public class StoreItem { public string Name { get; set; } = ""; public string Desc { get; set; } = ""; public string FileName { get; set; } = ""; public string Html { get; set; } = ""; public string Icon { get; set; } = ""; }
