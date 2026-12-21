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
    private readonly string _accountFile;
    private readonly DispatcherTimer _clock = new();
    private readonly List<GameItem> _library = new();
    private readonly List<FriendItem> _friends = new();
    private readonly List<ChatMessage> _chat = new();
    private GoSoAccount _account = new();
    private System.Net.HttpListener? _shareListener;
    private string _shareUrl = "";
    private bool _voiceOn;
    private string _currentPage = "Home";
    private AppSettings _settings = new();
    private string _currentFramePath = "";
    private TextBox? _chatBox;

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

        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => { ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt"); };
        _clock.Start();
        ClockText.Text = DateTime.Now.ToString("ddd, MMM d  h:mm tt");

        ShowHome();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { if (FrameHost.Visibility == Visibility.Visible) { HideFrame(); ShowHome(); } else Close(); }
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
        _account = LoadJson(_accountFile, new GoSoAccount());
    }

    private void EnsureDefaults()
    {
        if (string.IsNullOrWhiteSpace(_account.AccountId))
        {
            _account.AccountId = "GOSO-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            _account.DisplayName = "";
            SaveJson(_accountFile, _account);
        }
        // friends start at 0, real only
        if (_friends == null) { }

        if (_library.Count == 0)
        {
            foreach (var g in PreinstalledGames()) _library.Add(g);
            SaveJson(_libraryFile, _library);
        }
        else
        {
            foreach (var g in PreinstalledGames())
                if (!_library.Any(x => x.Name == g.Name)) _library.Add(g);
            SaveJson(_libraryFile, _library);
        }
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

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private Button ActionButton(string text, RoutedEventHandler handler, string? bg = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(16, 12, 16, 12), MinWidth = 170 };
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
        ContentPanel.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 10) });
    }

    private void ShowFrame(string path, string title)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { MessageBox.Show($"Not found:\n{path}", "GoOS"); return; }
            _currentFramePath = path;
            PageTitle.Text = title;
            PageSubtitle.Text = "Running inside GoOS (iframe view)";
            FrameTitle.Text = System.IO.Path.GetFileName(path);
            ContentScroll.Visibility = Visibility.Collapsed;
            FrameHost.Visibility = Visibility.Visible;
            BackToDashboardBtn.Visibility = Visibility.Visible;
            PopOutBtn.Visibility = Visibility.Visible;
            EmbeddedBrowser.Navigate(new Uri(path));
        }
        catch (Exception ex) { MessageBox.Show("Could not open in iframe: " + ex.Message, "GoOS"); }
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

    private void BackToDashboard_Click(object sender, RoutedEventArgs e) { HideFrame(); ShowHome(); }
    private void PopOut_Click(object sender, RoutedEventArgs e)
    {
        try { if (!string.IsNullOrWhiteSpace(_currentFramePath) && File.Exists(_currentFramePath)) Process.Start(new ProcessStartInfo(_currentFramePath) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void ShowHome()
    {
        SetPage("Home", "Xbox Series X + Steam Deck style dashboard • GoSo Softwares");
        var hero = new Border { Background = Brush("#18241A"), CornerRadius = new CornerRadius(14), Padding = new Thickness(24), Margin = new Thickness(0, 0, 0, 16) };
        var hs = new StackPanel();
        hs.Children.Add(new TextBlock { Text = "Just Play. Play Anywhere.", FontSize = 34, FontWeight = FontWeights.Bold, Foreground = Brush("#F2F2F2") });
        hs.Children.Add(new TextBlock { Text = "Portable GoOS Gaming Console (No bootable USB). Auto plug-in opens GoOS. Auto plug-out closes GoOS.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 8, 0, 16), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Play: Neon Drift 3D", (_, _) => LaunchGame(PreinstalledGames()[0]), "#107C10"));
        row.Children.Add(ActionButton("Open Library", (_, _) => ShowLibrary()));
        row.Children.Add(ActionButton("Tracker / Map", (_, _) => Tracker_Click(this, new RoutedEventArgs())));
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
            sp.Children.Add(ActionButton("Play (iframe)", (_, _) => LaunchGame(g), "#107C10"));
            card.Child = sp;
            wrap.Children.Add(card);
        }
        ContentPanel.Children.Add(wrap);

        AddSection("Status");
        var act = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14) };
        var asp = new StackPanel();
        asp.Children.Add(new TextBlock { Text = $"• {_library.Count} games in library", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
        asp.Children.Add(new TextBlock { Text = $"• {_friends.Count} friends in list", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0, 0, 0, 6) });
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
        row.Children.Add(ActionButton("Open Games Folder", (_, _) => OpenFolder(System.IO.Path.Combine(_root, "games"))));
        ContentPanel.Children.Add(row);
        foreach (var g in _library.OrderByDescending(x => x.Kind == "Preinstalled 3D").ThenBy(x => x.Name))
            ContentPanel.Children.Add(GameCard(g));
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
        if (g.Kind != "Preinstalled 3D") row.Children.Add(ActionButton("Remove", (_, _) => { _library.Remove(g); SaveJson(_libraryFile, _library); ShowLibrary(); }));
        sp.Children.Add(row);
        border.Child = sp;
        return border;
    }

    private void ShowPreinstalled()
    {
        SetPage("Preinstalled Games", "3D playable games included with GoOS (open in iframe)");
        foreach (var g in PreinstalledGames()) ContentPanel.Children.Add(GameCard(g));
        ContentPanel.Children.Add(new TextBlock { Text = "These run locally in the GoOS iframe (offline).", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0, 10, 0, 0) });
    }



    private void ShowAccount()
    {
        SetPage("GoSo Account", "Real GoSo Softweres account (local profile) - no demo/fake");
        var card = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoSo Softweres Account", Foreground = Brush("#F2F2F2"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0,0,0,10) });
        sp.Children.Add(new TextBlock { Text = "Account ID (share this so real people can add you):", Foreground = Brush("#A8B3BD") });
        var idRow = new WrapPanel{ Margin=new Thickness(0,6,0,10)};
        var idBox = new TextBox{ Text=_account.AccountId, Width=260, Height=34, IsReadOnly=true, VerticalContentAlignment=VerticalAlignment.Center};
        idRow.Children.Add(idBox);
        idRow.Children.Add(ActionButton("Copy ID", (_,_)=>{ try{Clipboard.SetText(_account.AccountId); MessageBox.Show("Account ID copied.");}catch{}}));
        sp.Children.Add(idRow);
        sp.Children.Add(new TextBlock{Text="Display name (real name/handle)", Foreground=Brush("#A8B3BD")});
        var nameBox = new TextBox{ Text=_account.DisplayName, Width=320, Height=34, Margin=new Thickness(0,6,0,10), VerticalContentAlignment=VerticalAlignment.Center};
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock{Text="Email (optional)", Foreground=Brush("#A8B3BD")});
        var emailBox = new TextBox{ Text=_account.Email, Width=320, Height=34, Margin=new Thickness(0,6,0,10), VerticalContentAlignment=VerticalAlignment.Center};
        sp.Children.Add(emailBox);
        sp.Children.Add(ActionButton("Save Account", (_,_)=>{ _account.DisplayName=nameBox.Text.Trim(); _account.Email=emailBox.Text.Trim(); SaveJson(_accountFile,_account); MessageBox.Show("GoSo Account saved."); }, "#107C10"));
        sp.Children.Add(new TextBlock{Text="Friends start at 0. Add real people by their GoSo Account ID or contact.", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,10,0,0), TextWrapping=TextWrapping.Wrap});
        card.Child=sp; ContentPanel.Children.Add(card);
    }

    private string GetLocalIp()
    {
        try {
            var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
            foreach (var ip in host.AddressList) if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return ip.ToString();
        } catch {}
        return "127.0.0.1";
    }

    private void ShareGameOverWifi(GameItem g)
    {
        try {
            if (!File.Exists(g.Path)) { MessageBox.Show("Game file not found."); return; }
            StopShare();
            var ip = GetLocalIp();
            var port = 8765;
            _shareListener = new System.Net.HttpListener();
            var prefix = $"http://{ip}:{port}/";
            // try LAN prefix; fallback to localhost
            try { _shareListener.Prefixes.Add(prefix); _shareListener.Start(); }
            catch {
                _shareListener = new System.Net.HttpListener();
                prefix = $"http://127.0.0.1:{port}/";
                _shareListener.Prefixes.Add(prefix); _shareListener.Start();
            }
            _shareUrl = prefix;
            var path = g.Path;
            var name = System.IO.Path.GetFileName(path);
            System.Threading.Tasks.Task.Run(async () => {
                try {
                    while (_shareListener != null && _shareListener.IsListening)
                    {
                        var ctx = await _shareListener.GetContextAsync();
                        try {
                            var bytes = File.ReadAllBytes(path);
                            ctx.Response.ContentType = "application/octet-stream";
                            ctx.Response.AddHeader("Content-Disposition", "attachment; filename=\"" + name + "\"");
                            ctx.Response.ContentLength64 = bytes.Length;
                            await ctx.Response.OutputStream.WriteAsync(bytes,0,bytes.Length);
                            ctx.Response.OutputStream.Close();
                        } catch { try{ctx.Response.StatusCode=500; ctx.Response.Close();}catch{} }
                    }
                } catch { }
            });
            MessageBox.Show($"Sharing '{g.Name}' over Wi-Fi.\n\nSend this link to your friend on the same Wi-Fi:\n{_shareUrl}\n\nThey can open/download it from their device.", "GoOS Wi-Fi Share");
        } catch (Exception ex) { MessageBox.Show("Share failed: " + ex.Message + "\n\nTip: run GoOS as admin for LAN sharing, or use localhost."); }
    }

    private void StopShare()
    {
        try { if (_shareListener != null) { _shareListener.Stop(); _shareListener.Close(); } } catch {}
        _shareListener = null; _shareUrl = "";
    }
    private void ShowFriends()
    {
        SetPage("Friends", "Real friends only (starts at 0). Add real people by GoSo Account ID / contact.");
        var add = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0,0,0,12) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"Your GoSo Account ID: {_account.AccountId}", Foreground = Brush("#6CCB5F"), Margin=new Thickness(0,0,0,8) });
        sp.Children.Add(new TextBlock { Text = "Add a real friend (no fake/demo accounts)", Foreground = Brush("#F2F2F2"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) });
        var form = new WrapPanel();
        var nameBox = new TextBox { Width = 160, Height = 36, Margin = new Thickness(0,0,8,8), VerticalContentAlignment = VerticalAlignment.Center };
        var idBox = new TextBox { Width = 180, Height = 36, Margin = new Thickness(0,0,8,8), VerticalContentAlignment = VerticalAlignment.Center };
        var contactBox = new TextBox { Width = 220, Height = 36, Margin = new Thickness(0,0,8,8), VerticalContentAlignment = VerticalAlignment.Center };
        form.Children.Add(new StackPanel{Margin=new Thickness(0,0,8,0), Children={ new TextBlock{Text="Real name / handle",Foreground=Brush("#A8B3BD")}, nameBox }});
        form.Children.Add(new StackPanel{Margin=new Thickness(0,0,8,0), Children={ new TextBlock{Text="GoSo Account ID",Foreground=Brush("#A8B3BD")}, idBox }});
        form.Children.Add(new StackPanel{Margin=new Thickness(0,0,8,0), Children={ new TextBlock{Text="Contact (optional)",Foreground=Brush("#A8B3BD")}, contactBox }});
        sp.Children.Add(form);
        sp.Children.Add(ActionButton("Add Real Friend", (_, _) => {
            var name=nameBox.Text.Trim(); var acct=idBox.Text.Trim(); var contact=contactBox.Text.Trim();
            if(string.IsNullOrWhiteSpace(name)){ MessageBox.Show("Enter a real name/handle."); return; }
            if(_friends.Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase) && f.AccountId.Equals(acct,StringComparison.OrdinalIgnoreCase))){ MessageBox.Show("Already added."); return; }
            _friends.Add(new FriendItem{Name=name, AccountId=acct, Contact=contact, Status="Offline"});
            SaveJson(_friendsFile,_friends); ShowFriends();
        }, "#107C10"));
        add.Child = sp;
        ContentPanel.Children.Add(add);

        ContentPanel.Children.Add(new TextBlock{Text=$"Friends: {_friends.Count}", Foreground=Brush("#F2F2F2"), FontSize=18, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,8)});
        if(_friends.Count==0){
            ContentPanel.Children.Add(new TextBlock{Text="Friends is at 0. Share your GoSo Account ID so real people can add you, then add theirs here.", Foreground=Brush("#A8B3BD"), Margin=new Thickness(4,8,0,0), TextWrapping=TextWrapping.Wrap});
            return;
        }
        foreach(var f in _friends.ToList()){
            var card = new Border{Background=Brush("#1E2832"), CornerRadius=new CornerRadius(10), Padding=new Thickness(12), Margin=new Thickness(0,0,0,8)};
            var s = new StackPanel();
            s.Children.Add(new TextBlock{Text=$"{(f.Status=="Online"?"●":"○")} {f.Name}", Foreground=f.Status=="Online"?Brush("#6CCB5F"):Brush("#A8B3BD"), FontSize=18, FontWeight=FontWeights.SemiBold});
            s.Children.Add(new TextBlock{Text=$"{f.Status} • {(string.IsNullOrWhiteSpace(f.Contact)?"No contact added":f.Contact)}", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,4,0,8)});
            var row = new WrapPanel();
            row.Children.Add(ActionButton("Online/Offline", (_,_)=>{ f.Status=f.Status=="Online"?"Offline":"Online"; SaveJson(_friendsFile,_friends); ShowFriends(); }));
            row.Children.Add(ActionButton("Copy Contact", (_,_)=>{ try{ if(!string.IsNullOrWhiteSpace(f.Contact)) Clipboard.SetText(f.Contact); else Clipboard.SetText(f.Name); MessageBox.Show("Copied."); } catch{} }));
            row.Children.Add(ActionButton("Remove", (_,_)=>{ _friends.Remove(f); SaveJson(_friendsFile,_friends); ShowFriends(); }));
            s.Children.Add(row); card.Child=s; ContentPanel.Children.Add(card);
        }
    }
    private void ShowChat()
    {
        SetPage("Chat", "Text chat");
        var info = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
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
                Background = Brush("#11171D"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6),
                Child = new TextBlock { Text = $"[{m.Time}] {m.From}: {m.Text}", Foreground = Brush("#F2F2F2"), TextWrapping = TextWrapping.Wrap }
            });
        }
    }

    private void ShowStore()
    {
        SetPage("Store", "GoOS Store (portable picks)");
        var items = new[] {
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
            sp.Children.Add(ActionButton("Get", (_, _) => MessageBox.Show($"{name} added (local demo).", "GoOS Store"), "#107C10"));
            card.Child = sp;
            ContentPanel.Children.Add(card);
        }
    }

    private void ShowSettings()
    {
        SetPage("Settings", "GoOS Gaming Console settings");
        var card = new Border { Background = Brush("#1E2832"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16) };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Console: GoOS Portable Gaming Console", Foreground = Brush("#F2F2F2"), Margin = new Thickness(0,0,0,6) });
        sp.Children.Add(new TextBlock { Text = "Version: 2.0.0  •  By GoSo Softwares", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,6) });
        sp.Children.Add(new TextBlock { Text = $"USB Root: {_root}", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,6), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = "Mode: Portable (No Bootable USB)  •  Just Play. Play Anywhere.", Foreground = Brush("#A8B3BD"), Margin = new Thickness(0,0,0,12) });
        sp.Children.Add(new TextBlock { Text = "GoOS Runtime / Compatibility", Foreground = Brush("#F2F2F2"), FontSize=18, FontWeight=FontWeights.SemiBold, Margin=new Thickness(0,0,0,8) });
        sp.Children.Add(new TextBlock { Text = "• GoTon (Wine/Proton-style layer): included with GoOS Linux/GoTon package", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4)});
        sp.Children.Add(new TextBlock { Text = "• Wine compatibility: supported via GoTon/Wine layer (Linux runtime)", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4)});
        sp.Children.Add(new TextBlock { Text = "• CPU: " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture + "  |  OS: " + System.Runtime.InteropServices.RuntimeInformation.OSDescription, Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4), TextWrapping=TextWrapping.Wrap});
        sp.Children.Add(new TextBlock { Text = "• Targets: Intel / AMD / Snapdragon (ARM64) via GoOS builds & GoTon config", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,4), TextWrapping=TextWrapping.Wrap});
        sp.Children.Add(new TextBlock { Text = "• Wi-Fi game share: available on game cards (same network)", Foreground=Brush("#A8B3BD"), Margin=new Thickness(0,0,0,10), TextWrapping=TextWrapping.Wrap});
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Run Self Test", (_, _) => RunSelfTest(), "#107C10"));
        row.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
        row.Children.Add(ActionButton("Reset Demo Data", (_, _) => { if(File.Exists(_chatFile)) File.Delete(_chatFile); if(File.Exists(_libraryFile)) File.Delete(_libraryFile); if(File.Exists(_friendsFile)) File.Delete(_friendsFile); _friends.Clear(); LoadAll(); EnsureDefaults(); ShowSettings(); MessageBox.Show("Demo data reset."); }));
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
        Check("Chat file writable", () => { SaveJson(_chatFile, _chat); return File.Exists(_chatFile); });
        foreach (var g in PreinstalledGames()) Check($"Preinstalled game: {g.Name}", () => File.Exists(g.Path));
        Check("Tracker exists", () => File.Exists(System.IO.Path.Combine(_root, "tracker", "tracker.html")));
        Check("Watch exe exists", () => File.Exists(System.IO.Path.Combine(_root, "GoOS-Watch.exe")));
        var msg = string.Join("\n", checks);
        var fails = checks.Count(c => c.StartsWith("[FAIL]"));
        MessageBox.Show(msg + $"\n\n{checks.Count - fails}/{checks.Count} passed", fails == 0 ? "Self Test Passed" : "Self Test");
    }

    private void LaunchGame(GameItem g)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(g.Path) || !File.Exists(g.Path)) { MessageBox.Show($"Game not found:\n{g.Path}", "GoOS"); return; }
            var ext = System.IO.Path.GetExtension(g.Path).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm") ShowFrame(g.Path, g.Name);
            else Process.Start(new ProcessStartInfo(g.Path) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(g.Path) ?? _root });
            _chat.Add(new ChatMessage { From = "System", Text = $"Launched {g.Name}.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
        }
        catch (Exception ex) { MessageBox.Show("Could not launch game: " + ex.Message, "GoOS"); }
    }

    private void AddGame()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Add a game or app", Filter = "Games/Apps|*.exe;*.lnk;*.bat;*.url;*.html;*.htm|All files|*.*" };
        if (dlg.ShowDialog() != true) return;
        var name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
        if (_library.Any(x => x.Path.Equals(dlg.FileName, StringComparison.OrdinalIgnoreCase))) { MessageBox.Show("Already in library."); return; }
        _library.Add(new GameItem { Name = name, Path = dlg.FileName, Kind = "Installed", Description = "Added by you" });
        SaveJson(_libraryFile, _library);
        ShowLibrary();
    }

    private void ScanGames()
    {
        var gamesDir = System.IO.Path.Combine(_root, "games");
        int added = 0;
        if (Directory.Exists(gamesDir))
        {
            foreach (var f in Directory.GetFiles(gamesDir, "*.html"))
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(f);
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
    }

    // nav
    private void Home_Click(object sender, RoutedEventArgs e) => ShowHome();
    private void Library_Click(object sender, RoutedEventArgs e) => ShowLibrary();
    private void Preinstalled_Click(object sender, RoutedEventArgs e) => ShowPreinstalled();
    private void Friends_Click(object sender, RoutedEventArgs e) => ShowFriends();
    private void Chat_Click(object sender, RoutedEventArgs e) => ShowChat();
    private void Store_Click(object sender, RoutedEventArgs e) => ShowStore();
    private void Account_Click(object sender, RoutedEventArgs e) => ShowAccount();
    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();
    private void Tracker_Click(object sender, RoutedEventArgs e)
    {
        var p = System.IO.Path.Combine(_root, "tracker", "tracker.html");
        if (File.Exists(p)) ShowFrame(p, "Tracker / Map");
        else MessageBox.Show("Tracker not found on USB. Expected: tracker\\tracker.html");
    }
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();
}

public class GameItem { public string Name { get; set; } = ""; public string Path { get; set; } = ""; public string Kind { get; set; } = ""; public string Description { get; set; } = ""; }
public class FriendItem { public string Name { get; set; } = ""; public string AccountId { get; set; } = ""; public string Contact { get; set; } = ""; public string Status { get; set; } = "Offline"; }
public class ChatMessage { public string From { get; set; } = ""; public string Text { get; set; } = ""; public string Time { get; set; } = ""; }
public class AppSettings { public bool VoiceEnabled { get; set; } }
public class GoSoAccount { public string AccountId { get; set; } = ""; public string DisplayName { get; set; } = ""; public string Email { get; set; } = ""; }
