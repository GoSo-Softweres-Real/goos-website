using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoOSConsoleApp;

public partial class MainWindow : Window
{
    private readonly string _root;
    private readonly string _dataDir;
    private readonly string _libraryFile;
    private readonly string _friendsFile;
    private readonly string _chatFile;
    private readonly string _settingsFile;
    private readonly DispatcherTimer _clock = new();
    private readonly ObservableCollection<string> _friendItems = new();
    private readonly List<GameItem> _library = new();
    private readonly List<FriendItem> _friends = new();
    private readonly List<ChatMessage> _chat = new();
    private bool _voiceOn;
    private string _currentPage = "Home";
    private AppSettings _settings = new();

    public MainWindow()
    {
        InitializeComponent();
        _root = AppDomain.CurrentDomain.BaseDirectory;
        _dataDir = Path.Combine(_root, "data");
        _libraryFile = Path.Combine(_dataDir, "library.json");
        _friendsFile = Path.Combine(_dataDir, "friends.json");
        _chatFile = Path.Combine(_dataDir, "chat.json");
        _settingsFile = Path.Combine(_dataDir, "settings.json");
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(Path.Combine(_root, "games"));

        FriendsList.ItemsSource = _friendItems;
        LoadAll();
        EnsureDefaults();

        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => { ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt"); NetStatus.Text = "● Online"; };
        _clock.Start();
        ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt");

        ShowHome();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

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
        _settings = LoadJson(_settingsFile, new AppSettings());
        RefreshFriends();
    }

    private void EnsureDefaults()
    {
        // No fake friends. Users add real people.
        if (_friends.Count == 0)
        {
            // keep empty by default
            SaveJson(_friendsFile, _friends);
        }
        if (_library.Count == 0)
        {
            // preinstalled games will be added as entries pointing to local html
            foreach (var g in PreinstalledGames()) _library.Add(g);
            SaveJson(_libraryFile, _library);
        }
        else
        {
            // make sure preinstalled exist
            foreach (var g in PreinstalledGames())
            {
                if (!_library.Any(x => x.Name == g.Name))
                    _library.Add(g);
            }
            SaveJson(_libraryFile, _library);
        }
        if (_chat.Count == 0)
        {
            _chat.Add(new ChatMessage { From = "System", Text = "Welcome to GoOS Chat. Add real friends and play together. Just Play. Play Anywhere.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
        RefreshFriends();
    }

    private List<GameItem> PreinstalledGames() => new()
    {
        new GameItem{ Name="Neon Drift 3D", Path=Path.Combine(_root,"games","neon-drift.html"), Kind="Preinstalled 3D", Description="Dodge neon traffic in a 3D lane runner." },
        new GameItem{ Name="Cube Runner 3D", Path=Path.Combine(_root,"games","cube-runner.html"), Kind="Preinstalled 3D", Description="Fast 3D cube runner. Survive as long as you can." },
        new GameItem{ Name="Space Arena 3D", Path=Path.Combine(_root,"games","space-arena.html"), Kind="Preinstalled 3D", Description="Pilot through an asteroid field in 3D space." },
    };

    private void RefreshFriends()
    {
        _friendItems.Clear();
        foreach (var f in _friends)
        {
            var dot = f.Status == "Online" ? "●" : "○";
            _friendItems.Add($"{dot} {f.Name}  ({f.Status}) - {f.Note}");
        }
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
        ContentPanel.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 10) });
    }

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private Button ActionButton(string text, RoutedEventHandler handler, string? bg = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(16, 12, 16, 12), MinWidth = 180 };
        if (bg != null) b.Background = Brush(bg);
        b.Click += handler;
        return b;
    }

    private Border GameCard(GameItem g)
    {
        var border = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#F2F2F2") });
        sp.Children.Add(new TextBlock { Text = $"{g.Kind} • {g.Description}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Play", (_, _) => LaunchGame(g), "#107C10"));
        row.Children.Add(ActionButton("Details", (_, _) => MessageBox.Show($"{g.Name}\n\n{g.Description}\n\nPath: {g.Path}", "GoOS")));
        if (g.Kind != "Preinstalled 3D")
            row.Children.Add(ActionButton("Remove", (_, _) => { _library.Remove(g); SaveJson(_libraryFile, _library); ShowLibrary(); }));
        sp.Children.Add(row);
        border.Child = sp;
        return border;
    }

    private void ShowHome()
    {
        SetPage("Home", "Xbox Series X + Steam Deck style dashboard • GoSo Softwares");
        var hero = new Border { Background = Brush("#18241A"), CornerRadius = new CornerRadius(14), Padding = new Thickness(24), Margin = new Thickness(0, 0, 0, 16) };
        var hs = new StackPanel();
        hs.Children.Add(new TextBlock { Text = "Just Play. Play Anywhere.", FontSize = 34, FontWeight = FontWeights.Bold, Foreground = Brush("#F2F2F2") });
        hs.Children.Add(new TextBlock { Text = "Portable GoOS Gaming Console (No bootable USB). Auto plug-in opens GoOS. Auto plug-out closes GoOS.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 8, 0, 16), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Continue: Neon Drift 3D", (_, _) => LaunchGame(PreinstalledGames()[0]), "#107C10"));
        row.Children.Add(ActionButton("Open Library", (_, _) => ShowLibrary()));
        row.Children.Add(ActionButton("Friends & Chat", (_, _) => ShowFriends()));
        hs.Children.Add(row);
        hero.Child = hs;
        ContentPanel.Children.Add(hero);

        AddSection("Quick Launch (Preinstalled 3D)");
        var wrap = new WrapPanel();
        foreach (var g in PreinstalledGames())
        {
            var card = new Border { Width = 300, Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 12, 12) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = g.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brush("#F2F2F2") });
            sp.Children.Add(new TextBlock { Text = g.Description, Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 6, 0, 10), TextWrapping = TextWrapping.Wrap, Height = 40 });
            sp.Children.Add(ActionButton("Play", (_, _) => LaunchGame(g), "#107C10"));
            card.Child = sp;
            wrap.Children.Add(card);
        }
        ContentPanel.Children.Add(wrap);

        AddSection("Recent Activity");
        var act = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14) };
        var asp = new StackPanel();
        asp.Children.Add(new TextBlock { Text = $"• {_friends.Count(f=>f.Status=="Online")} friends online", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
        asp.Children.Add(new TextBlock { Text = $"• {_library.Count} games in library", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
        asp.Children.Add(new TextBlock { Text = $"• Voice chat: {(_voiceOn ? "On" : "Off")}", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
        asp.Children.Add(new TextBlock { Text = "• Tracker ready (map + plug status)", Foreground = Brush("#F2F2F2") });
        act.Child = asp;
        ContentPanel.Children.Add(act);
    }

    private void ShowLibrary()
    {
        SetPage("Library", "Your games and apps");
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("Add Game/App", (_, _) => AddGame(), "#107C10"));
        row.Children.Add(ActionButton("Scan USB for Games", (_, _) => ScanGames()));
        row.Children.Add(ActionButton("Open Games Folder", (_, _) => OpenFolder(Path.Combine(_root, "games"))));
        ContentPanel.Children.Add(row);
        foreach (var g in _library.OrderByDescending(x => x.Kind == "Preinstalled 3D").ThenBy(x => x.Name))
            ContentPanel.Children.Add(GameCard(g));
    }

    private void ShowPreinstalled()
    {
        SetPage("Preinstalled Games", "3D playable games included with GoOS");
        foreach (var g in PreinstalledGames()) ContentPanel.Children.Add(GameCard(g));
        ContentPanel.Children.Add(new TextBlock { Text = "Tip: These run locally in your browser (WebGL) — no install, no boot.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 10, 0, 0) });
    }

    private void ShowFriends()
    {
        SetPage("Friends", "Add real friends (people you know) - no fake/demo accounts");
        var addCard = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0,0,0,12) };
        var addSp = new StackPanel();
        addSp.Children.Add(new TextBlock { Text = "Add a real friend", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) });
        var addRow = new WrapPanel();
        var nameBox = new TextBox { Width = 180, Height = 36, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var contactBox = new TextBox { Width = 260, Height = 36, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
        var statusBox = new ComboBox { Width = 140, Height = 36, Margin = new Thickness(0, 0, 8, 8) };
        statusBox.Items.Add("Online"); statusBox.Items.Add("Offline"); statusBox.SelectedIndex = 1;
        addRow.Children.Add(new StackPanel { Margin=new Thickness(0,0,8,0), Children = { new TextBlock{Text="Name", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4)}, nameBox } });
        addRow.Children.Add(new StackPanel { Margin=new Thickness(0,0,8,0), Children = { new TextBlock{Text="Contact (email/Discord/phone)", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4)}, contactBox } });
        addRow.Children.Add(new StackPanel { Margin=new Thickness(0,0,8,0), Children = { new TextBlock{Text="Status", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4)}, statusBox } });
        addSp.Children.Add(addRow);
        addSp.Children.Add(ActionButton("Add Real Friend", (_, _) =>
        {
            var name = nameBox.Text.Trim();
            var contact = contactBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) { MessageBox.Show("Enter your friend's real name."); return; }
            if (_friends.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Friend already exists."); return; }
            _friends.Add(new FriendItem { Name = name, Status = statusBox.Text, Note = string.IsNullOrWhiteSpace(contact) ? "Real friend" : contact, Contact = contact });
            SaveJson(_friendsFile, _friends);
            RefreshFriends();
            ShowFriends();
        }, "#107C10"));
        addCard.Child = addSp;
        ContentPanel.Children.Add(addCard);

        if (_friends.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "No friends added yet. Add real people you know using the form above.", Foreground = Brush("#A8B3BD"), FontSize = 15, Margin = new Thickness(4,8,0,0) });
            return;
        }

        foreach (var f in _friends.ToList())
        {
            var border = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 8) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = $"{(f.Status=="Online"?"●":"○")} {f.Name}", Foreground = f.Status=="Online"?Brush("#6CCB5F"):Brush("#A8B3BD"), FontSize = 18, FontWeight = FontWeights.SemiBold });
            var contact = string.IsNullOrWhiteSpace(f.Contact) ? f.Note : f.Contact;
            sp.Children.Add(new TextBlock { Text = $"{f.Status} • {contact}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 4, 0, 8) });
            var row = new WrapPanel();
            row.Children.Add(ActionButton("Set Online/Offline", (_, _) => { f.Status = f.Status == "Online" ? "Offline" : "Online"; SaveJson(_friendsFile, _friends); RefreshFriends(); ShowFriends(); }));
            row.Children.Add(ActionButton("Message", (_, _) => { ChatInput.Text = $"@{f.Name} "; ShowChat(); }));
            row.Children.Add(ActionButton("Copy Contact", (_, _) => { try { Clipboard.SetText(string.IsNullOrWhiteSpace(f.Contact)?f.Name:f.Contact); MessageBox.Show("Copied."); } catch {} }));
            row.Children.Add(ActionButton("Remove", (_, _) => { _friends.Remove(f); SaveJson(_friendsFile, _friends); RefreshFriends(); ShowFriends(); }));
            sp.Children.Add(row);
            border.Child = sp;
            ContentPanel.Children.Add(border);
        }
    }

    private void ShowChat()
    {
        SetPage("Chat & Party", "Text chat and voice chat");
        var info = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
        var isp = new StackPanel();
        isp.Children.Add(new TextBlock { Text = $"Voice chat: {(_voiceOn ? "ON (mic monitoring active)" : "OFF")}", Foreground = Brush("#F2F2F2"), FontSize = 16, FontWeight = FontWeights.SemiBold });
        isp.Children.Add(new TextBlock { Text = "Voice uses your default Windows mic. Toggle in side panel or below.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 4, 0, 8) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton(_voiceOn ? "Turn Voice Off" : "Turn Voice On", (_, _) => ToggleVoice(), "#107C10"));
        row.Children.Add(ActionButton("Clear Chat", (_, _) => { _chat.Clear(); SaveJson(_chatFile, _chat); ShowChat(); }));
        isp.Children.Add(row);
        info.Child = isp;
        ContentPanel.Children.Add(info);

        AddSection("Messages");
        foreach (var m in _chat.TakeLast(100))
        {
            ContentPanel.Children.Add(new Border
            {
                Background = Brush("#11171D"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock { Text = $"[{m.Time}] {m.From}: {m.Text}", Foreground = Brush("#F2F2F2"), TextWrapping = TextWrapping.Wrap }
            });
        }
    }

    private void ShowStore()
    {
        SetPage("Store", "GoOS Store (portable picks)");
        var items = new[]
        {
            ("GoTon Pro Pack","Compatibility tools for more Windows games"),
            ("DroidDeck Companion","Android GoOS Game Mode app"),
            ("Neon Skin Pack","Customize your GoOS dashboard"),
            ("Cloud Saves (Coming Soon)","Sync saves when online"),
        };
        foreach (var (name, desc) in items)
        {
            var card = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = name, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brush("#F2F2F2") });
            sp.Children.Add(new TextBlock { Text = desc, Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 4, 0, 10) });
            sp.Children.Add(ActionButton("Get", (_, _) => MessageBox.Show($"{name} added to your GoOS account (local demo).", "GoOS Store"), "#107C10"));
            card.Child = sp;
            ContentPanel.Children.Add(card);
        }
    }

    private void ShowSettings()
    {
        SetPage("Settings", "GoOS Gaming Console settings");
        var card = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"Console: GoOS Portable Gaming Console", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0,0,0,6) });
        sp.Children.Add(new TextBlock { Text = $"Version: 2.0.0  •  By GoSo Softwares", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,6) });
        sp.Children.Add(new TextBlock { Text = $"USB Root: {_root}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,6), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Mode: Portable (No Bootable USB)  •  Just Play. Play Anywhere.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,12) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Run Self Test", (_, _) => RunSelfTest(), "#107C10"));
        row.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
        row.Children.Add(ActionButton("Reset Demo Data", (_, _) => { if(File.Exists(_friendsFile)) File.Delete(_friendsFile); if(File.Exists(_chatFile)) File.Delete(_chatFile); if(File.Exists(_libraryFile)) File.Delete(_libraryFile); LoadAll(); EnsureDefaults(); ShowSettings(); MessageBox.Show("Demo data reset."); }));
        sp.Children.Add(row);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void RunSelfTest()
    {
        var checks = new List<string>();
        void Check(string name, Func<bool> fn) { try { checks.Add((fn() ? "[OK] " : "[FAIL] ") + name); } catch (Exception ex) { checks.Add("[FAIL] " + name + " - " + ex.Message); } }
        Check("Data folder exists", () => Directory.Exists(_dataDir));
        Check("Library file writable", () => { SaveJson(_libraryFile, _library); return File.Exists(_libraryFile); });
        Check("Friends file writable", () => { SaveJson(_friendsFile, _friends); return File.Exists(_friendsFile); });
        Check("Chat file writable", () => { SaveJson(_chatFile, _chat); return File.Exists(_chatFile); });
        foreach (var g in PreinstalledGames()) Check($"Preinstalled game: {g.Name}", () => File.Exists(g.Path));
        Check("Tracker exists", () => File.Exists(Path.Combine(_root, "tracker", "tracker.html")));
        Check("Watch exe exists", () => File.Exists(Path.Combine(_root, "GoOS-Watch.exe")));
        var msg = string.Join("\n", checks);
        var fails = checks.Count(c => c.StartsWith("[FAIL]"));
        MessageBox.Show(msg + $"\n\n{checks.Count - fails}/{checks.Count} passed", fails == 0 ? "Self Test Passed" : "Self Test");
    }

    private string _currentFramePath = "";

    private void ShowFrame(string path, string title)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                MessageBox.Show($"Not found:\n{path}", "GoOS");
                return;
            }
            _currentFramePath = path;
            PageTitle.Text = title;
            PageSubtitle.Text = "Running inside GoOS (iframe view)";
            FrameTitle.Text = Path.GetFileName(path);
            ContentScroll.Visibility = Visibility.Collapsed;
            FrameHost.Visibility = Visibility.Visible;
            BackToDashboardBtn.Visibility = Visibility.Visible;
            PopOutBtn.Visibility = Visibility.Visible;
            EmbeddedBrowser.Navigate(new Uri(path));
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not open in iframe: " + ex.Message, "GoOS");
        }
    }

    private void HideFrame()
    {
        try { EmbeddedBrowser.Navigate("about:blank"); } catch { }
        _currentFramePath = "";
        FrameHost.Visibility = Visibility.Collapsed;
        ContentScroll.Visibility = Visibility.Visible;
        BackToDashboardBtn.Visibility = Visibility.Collapsed;
        PopOutBtn.Visibility = Visibility.Collapsed;
        FrameTitle.Text = "";
    }

    private void BackToDashboard_Click(object sender, RoutedEventArgs e)
    {
        HideFrame();
        ShowHome();
    }

    private void PopOut_Click(object sender, RoutedEventArgs e)
    {
        try { if (!string.IsNullOrWhiteSpace(_currentFramePath) && File.Exists(_currentFramePath)) Process.Start(new ProcessStartInfo(_currentFramePath) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void LaunchGame(GameItem g)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(g.Path) || !File.Exists(g.Path))
            {
                MessageBox.Show($"Game not found:\n{g.Path}\n\nIf this is a preinstalled game, make sure the games folder is on the USB.", "GoOS");
                return;
            }
            var ext = Path.GetExtension(g.Path).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm")
            {
                ShowFrame(g.Path, g.Name);
            }
            else
            {
                // Non-HTML games/apps launch normally
                var psi = new ProcessStartInfo(g.Path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Path) ?? _root };
                Process.Start(psi);
            }
            _chat.Add(new ChatMessage { From = "System", Text = $"Launched {g.Name}.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not launch game: " + ex.Message, "GoOS");
        }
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
                {
                    _library.Add(new GameItem { Name = name, Path = f, Kind = "Local Game", Description = "Found in games folder" });
                    added++;
                }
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
        VoiceStatus.Text = "Voice: " + (_voiceOn ? "On" : "Off");
        if (_voiceOn)
        {
            try
            {
                // simple voice indicator using SoundRecorder via mci (no extra deps) - best effort
                var psi = new ProcessStartInfo("powershell", "-NoProfile -WindowStyle Hidden -Command \"Add-Type -AssemblyName System.Speech; $r=New-Object System.Speech.Recognition.SpeechRecognitionEngine; $r.SetInputToDefaultAudioDevice(); $r.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar)); $r.SpeechRecognized += { }; Start-Sleep -Milliseconds 200\"") { UseShellExecute = false, CreateNoWindow = true };
                Process.Start(psi);
            }
            catch { }
            _chat.Add(new ChatMessage { From = "System", Text = "Voice chat enabled (default mic).", Time = DateTime.Now.ToString("HH:mm") });
        }
        else
        {
            _chat.Add(new ChatMessage { From = "System", Text = "Voice chat disabled.", Time = DateTime.Now.ToString("HH:mm") });
        }
        SaveJson(_chatFile, _chat);
        if (_currentPage == "Chat & Party") ShowChat();
    }

    // nav
    private void Home_Click(object sender, RoutedEventArgs e) => ShowHome();
    private void Library_Click(object sender, RoutedEventArgs e) => ShowLibrary();
    private void Preinstalled_Click(object sender, RoutedEventArgs e) => ShowPreinstalled();
    private void Friends_Click(object sender, RoutedEventArgs e) => ShowFriends();
    private void Chat_Click(object sender, RoutedEventArgs e) => ShowChat();
    private void Store_Click(object sender, RoutedEventArgs e) => ShowStore();
    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();
    private void Tracker_Click(object sender, RoutedEventArgs e)
    {
        var p = Path.Combine(_root, "tracker", "tracker.html");
        if (File.Exists(p)) ShowFrame(p, "Tracker / Map");
        else MessageBox.Show("Tracker not found on USB. Expected: tracker\\tracker.html");
    }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void SendChat_Click(object sender, RoutedEventArgs e)
    {
        var text = ChatInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        _chat.Add(new ChatMessage { From = "You", Text = text, Time = DateTime.Now.ToString("HH:mm") });
        SaveJson(_chatFile, _chat);
        ChatInput.Text = "";
        RefreshFriends();
        ShowChat();
    }

    private static string MakeReply(string input)
    {
        var t = input.ToLowerInvariant();
        if (t.Contains("gg")) return "GG! That was clean.";
        if (t.Contains("play") || t.Contains("game")) return "I'm in! Launching now.";
        if (t.Contains("hi") || t.Contains("hello")) return "Hey! Ready when you are.";
        if (t.Contains("party")) return "Party invite accepted.";
        return "Got it! Let's go.";
    }

    private void VoiceChat_Click(object sender, RoutedEventArgs e) => ToggleVoice();
}

public class GameItem
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
}

public class FriendItem
{
    public string Name { get; set; } = "";
    public string Status { get; set; } = "Offline";
    public string Note { get; set; } = "";
    public string Contact { get; set; } = "";
}

public class ChatMessage
{
    public string From { get; set; } = "";
    public string Text { get; set; } = "";
    public string Time { get; set; } = "";
}

public class AppSettings
{
    public bool VoiceEnabled { get; set; }
}
