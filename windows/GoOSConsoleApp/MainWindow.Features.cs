using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    public const string GoOsVersion = "26G03";

    // ---- feature state ----
    private AppSettings _settings = new();
    private List<GoSoAccount> _accounts = new();
    private StoreState _storeState = new();
    private string _accountsFile = "";
    private string _storeFile = "";
    private string _aiHistoryFile = "";
    private bool _suppressTileClick;
    private Point _tileDragStart;

    // store UI state
    private string _storeType = "games";
    private int _storePage = 1;
    private string _storeQuery = "";
    private string _storeCategory = "All";
    private const int StorePageSize = 48;

    // AI state
    private readonly List<AiMessage> _aiHistory = new();
    private TextBox? _aiBox;
    private StackPanel? _aiOutput;

    // update state
    private UpdateCheckResult? _lastUpdateResult;
    private bool _updateChecking;
    private TextBox? _updateApiBox;
    private TextBlock? _updateStatusText;
    private StackPanel? _updateManifestPanel;

    // setup wizard
    private Border? _setupOverlay;
    private int _setupStep;
    private TextBox? _wizUserBox, _wizNameBox, _wizEmailBox, _wizBioBox, _wizApiBox;
    private PasswordBox? _wizPassBox;
    private string _wizUserText = "", _wizNameText = "", _wizEmailText = "", _wizPassText = "", _wizBioText = "";
    private const int SetupStepCount = 9;

    // ============================================================
    //  SETTINGS / DATA HELPERS
    // ============================================================
    private void SaveSettings() => SaveJson(_settingsFile, _settings);

    private void EnsureSettingsDefaults()
    {
        if (_settings.Groups == null) _settings.Groups = new List<string>();
        foreach (var g in new[] { "Games", "Apps", "Social", "Tools" })
            if (!_settings.Groups.Any(x => x.Equals(g, StringComparison.OrdinalIgnoreCase))) _settings.Groups.Add(g);
        if (string.IsNullOrWhiteSpace(_settings.Language)) _settings.Language = "English (US)";
        if (string.IsNullOrWhiteSpace(_settings.Region)) _settings.Region = "United States";
        if (string.IsNullOrWhiteSpace(_settings.ThemeName)) _settings.ThemeName = "Blue + Purple (GoOS)";
        if (string.IsNullOrWhiteSpace(_settings.UpdateChannel)) _settings.UpdateChannel = "stable";
        if (string.IsNullOrWhiteSpace(_settings.UpdateApiUrl)) _settings.UpdateApiUrl = DefaultUpdateApiUrl;
        if (_storeState == null) _storeState = new StoreState();
        if (_storeState.InstalledIds == null) _storeState.InstalledIds = new List<string>();
        if (_storeState.WishlistIds == null) _storeState.WishlistIds = new List<string>();
        int order = 0;
        foreach (var g in _library)
        {
            if (string.IsNullOrWhiteSpace(g.Group)) g.Group = IsGameItem(g) ? "Games" : "Apps";
            if (g.Order == 0) g.Order = ++order;
            else order = Math.Max(order, g.Order);
        }
        if (_settings.Groups != null)
            foreach (var g in _library)
                if (!_settings.Groups.Any(x => x.Equals(g.Group, StringComparison.OrdinalIgnoreCase))) _settings.Groups.Add(g.Group);
        SaveSettings();
    }

    private const string DefaultUpdateApiUrl = "https://raw.githubusercontent.com/GoSo-Softweres-Real/goos-website/main/api/software-update.json";

    private static bool IsGameItem(GameItem g)
    {
        var k = (g.Kind ?? "") + " " + (g.Description ?? "");
        return k.Contains("Game", StringComparison.OrdinalIgnoreCase) || k.Contains("3D", StringComparison.OrdinalIgnoreCase);
    }

    private string GroupOf(GameItem g) => string.IsNullOrWhiteSpace(g.Group) ? (IsGameItem(g) ? "Games" : "Apps") : g.Group;

    private void NormalizeLibraryOrder()
    {
        foreach (var grp in _library.GroupBy(GroupOf))
        {
            int i = 1;
            foreach (var g in grp.OrderBy(x => x.Order == 0 ? int.MaxValue : x.Order).ThenBy(x => x.Name))
            {
                g.Group = grp.Key;
                g.Order = i++;
            }
        }
        SaveJson(_libraryFile, _library);
    }

    private static string Initials(string name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) return "GS";
        var parts = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2) return (parts[0].Substring(0, 1) + parts[1].Substring(0, 1)).ToUpperInvariant();
        return n.Length >= 2 ? n.Substring(0, 2).ToUpperInvariant() : n.ToUpperInvariant();
    }

    private void SyncCurrentAccountToList()
    {
        var idx = _accounts.FindIndex(a => a.AccountId == _account.AccountId);
        if (idx >= 0) _accounts[idx] = _account; else _accounts.Add(_account);
        AccountStore.Save(_accountsFile, _accounts);
        SaveJson(_accountFile, _account);
    }

    // ============================================================
    //  ACCOUNTS: SIGN UP / SIGN IN / SIGN OUT / PROFILE
    // ============================================================
    private bool CreateAccount(string username, string displayName, string email, string password, out string message)
    {
        username = (username ?? "").Trim();
        displayName = (displayName ?? "").Trim();
        email = (email ?? "").Trim();
        if (!Regex.IsMatch(username, "^[A-Za-z0-9_.-]{3,20}$")) { message = "Username must be 3-20 characters (letters, numbers, _ . -)."; return false; }
        if (string.IsNullOrWhiteSpace(password) || password.Length < 4) { message = "Password must be at least 4 characters."; return false; }
        if (_accounts.Any(a => a.Username.Equals(username, StringComparison.OrdinalIgnoreCase))) { message = "That username is already taken. Try signing in."; return false; }
        var salt = AccountStore.NewSalt();
        var acct = new GoSoAccount
        {
            AccountId = "GOSO-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
            Username = username,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName,
            Email = email,
            Salt = salt,
            PasswordHash = AccountStore.HashPassword(password, salt),
            Bio = "",
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd"),
            SignedIn = true
        };
        _accounts.Add(acct);
        AccountStore.Save(_accountsFile, _accounts);
        _account = acct;
        SaveJson(_accountFile, _account);
        UpdateUserTile();
        message = "Account created. Welcome, " + _account.DisplayName + "!";
        return true;
    }

    private bool SignInAccount(string username, string password, out string message)
    {
        username = (username ?? "").Trim();
        var acct = _accounts.FirstOrDefault(a => a.Username.Equals(username, StringComparison.OrdinalIgnoreCase));
        if (acct == null) { message = "No account found for that username. Create one first."; return false; }
        if (acct.PasswordHash != AccountStore.HashPassword(password ?? "", acct.Salt)) { message = "Wrong password. Try again."; return false; }
        acct.SignedIn = true;
        _account = acct;
        SaveJson(_accountFile, _account);
        UpdateUserTile();
        message = "Signed in as " + _account.DisplayName + ".";
        return true;
    }

    private void SignOutAccount()
    {
        _account.SignedIn = false;
        SyncCurrentAccountToList();
        UpdateUserTile();
    }

    private void ShowAuthPage(string focusMode = "signin")
    {
        SetPage("Sign In / Sign Up", "GoSo Account - sign in or create your profile (stored locally on the GoOS USB)");
        var wrap = new WrapPanel();

        // ---- Sign in card ----
        var inCard = new Border { Width = 440, Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(20), Margin = new Thickness(0, 0, 16, 16), VerticalAlignment = VerticalAlignment.Top };
        var inSp = new StackPanel();
        inSp.Children.Add(new TextBlock { Text = "Sign In", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
        inSp.Children.Add(new TextBlock { Text = "Username", Foreground = Brush("#B4C0F0") });
        var inUser = new TextBox { Height = 38, Margin = new Thickness(0, 4, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(inUser);
        inSp.Children.Add(inUser);
        inSp.Children.Add(new TextBlock { Text = "Password", Foreground = Brush("#B4C0F0") });
        var inPass = new PasswordBox { Height = 38, Margin = new Thickness(0, 4, 0, 10) };
        inSp.Children.Add(inPass);
        var inMsg = new TextBlock { Foreground = Brush("#FCA5A5"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        inSp.Children.Add(inMsg);
        var inBtn = ActionButton("Sign In", (_, _) =>
        {
            if (SignInAccount(inUser.Text, inPass.Password, out var msg)) { ShowProfile(); }
            else inMsg.Text = msg;
        }, "#5566F0");
        inSp.Children.Add(inBtn);
        inCard.Child = inSp;
        wrap.Children.Add(inCard);

        // ---- Sign up card ----
        var upCard = new Border { Width = 440, Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 16), VerticalAlignment = VerticalAlignment.Top };
        var upSp = new StackPanel();
        upSp.Children.Add(new TextBlock { Text = "Create GoSo Account", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
        TextBox AddField(StackPanel parent, string label, string hint = "")
        {
            parent.Children.Add(new TextBlock { Text = label, Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 0) });
            var tb = new TextBox { Height = 38, Margin = new Thickness(0, 4, 0, 10), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = hint };
            WireTextBox(tb);
            parent.Children.Add(tb);
            return tb;
        }
        var upUser = AddField(upSp, "Username (3-20 chars)");
        var upName = AddField(upSp, "Display name");
        var upEmail = AddField(upSp, "Email (optional)");
        upSp.Children.Add(new TextBlock { Text = "Password (min 4 chars)", Foreground = Brush("#B4C0F0") });
        var upPass = new PasswordBox { Height = 38, Margin = new Thickness(0, 4, 0, 10) };
        upSp.Children.Add(upPass);
        var upMsg = new TextBlock { Foreground = Brush("#FCA5A5"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        upSp.Children.Add(upMsg);
        upSp.Children.Add(ActionButton("Sign Up", (_, _) =>
        {
            if (CreateAccount(upUser.Text, upName.Text, upEmail.Text, upPass.Password, out var msg)) { ShowProfile(); }
            else upMsg.Text = msg;
        }, "#5566F0"));
        upCard.Child = upSp;
        wrap.Children.Add(upCard);

        ContentPanel.Children.Add(wrap);
        ContentPanel.Children.Add(new TextBlock { Text = "Accounts are real local GoSo Accounts on this USB: your username, profile and salted SHA-256 password hash are stored in data\\accounts.json. Nothing is uploaded.", Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }

    private void ShowProfile()
    {
        SetPage("Profile & GoSo Account", _account.SignedIn ? "Your GoSo profile" : "You are browsing as a guest - sign in or create a GoSo Account");
        var header = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var avatar = new Border
        {
            Width = 84, Height = 84, CornerRadius = new CornerRadius(42), Margin = new Thickness(0, 0, 16, 0),
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#1E3A8A"), (Color)ColorConverter.ConvertFromString("#8B5CF6"), 45),
            BorderBrush = Brush("#FFFFFF"), BorderThickness = new Thickness(2),
            Child = new TextBlock { Text = Initials(_account.DisplayName), Foreground = Brushes.White, FontSize = 30, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        header.Children.Add(avatar);
        var hs = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleName = _account.SignedIn ? _account.DisplayName : "Guest";
        hs.Children.Add(new TextBlock { Text = titleName, Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.Bold });
        hs.Children.Add(new TextBlock { Text = _account.SignedIn ? "@" + _account.Username : "Not signed in", Foreground = Brush("#67E8F9"), FontSize = 15 });
        hs.Children.Add(new TextBlock { Text = "GoSo Account ID: " + _account.AccountId, Foreground = Brush("#B4C0F0"), FontSize = 13, Margin = new Thickness(0, 2, 0, 0) });
        header.Children.Add(hs);
        ContentPanel.Children.Add(header);

        if (!_account.SignedIn)
        {
            var guestRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            guestRow.Children.Add(ActionButton("Sign In", (_, _) => ShowAuthPage("signin"), "#5566F0"));
            guestRow.Children.Add(ActionButton("Sign Up", (_, _) => ShowAuthPage("signup"), "#7C3AED"));
            guestRow.Children.Add(ActionButton("Friends", (_, _) => ShowFriends()));
            guestRow.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
            ContentPanel.Children.Add(guestRow);
        }

        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Profile details", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "Display name", Foreground = Brush("#B4C0F0") });
        var nameBox = new TextBox { Text = _account.DisplayName, Width = 360, Height = 38, Margin = new Thickness(0, 4, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(nameBox);
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock { Text = "Bio / status", Foreground = Brush("#B4C0F0") });
        var bioBox = new TextBox { Text = _account.Bio, Width = 520, Height = 38, Margin = new Thickness(0, 4, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(bioBox);
        sp.Children.Add(bioBox);
        sp.Children.Add(new TextBlock { Text = "Email (optional)", Foreground = Brush("#B4C0F0") });
        var emailBox = new TextBox { Text = _account.Email, Width = 360, Height = 38, Margin = new Thickness(0, 4, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(emailBox);
        sp.Children.Add(emailBox);
        if (_account.SignedIn)
            sp.Children.Add(new TextBlock { Text = "Username: @" + _account.Username + "   -   Member since: " + _account.CreatedAt, Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 0, 0, 10) });

        var row = new WrapPanel();
        row.Children.Add(ActionButton("Save Profile", (_, _) =>
        {
            _account.DisplayName = nameBox.Text.Trim();
            _account.Bio = bioBox.Text.Trim();
            _account.Email = emailBox.Text.Trim();
            SyncCurrentAccountToList();
            UpdateUserTile();
            MessageBox.Show("Profile saved.", "GoOS Profile");
            ShowProfile();
        }, "#5566F0"));
        row.Children.Add(ActionButton("Copy Account ID", (_, _) => { try { Clipboard.SetText(_account.AccountId); MessageBox.Show("Account ID copied."); } catch { } }));
        row.Children.Add(ActionButton("Friends", (_, _) => ShowFriends()));
        row.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        if (_account.SignedIn) row.Children.Add(ActionButton("Sign Out", (_, _) => { SignOutAccount(); ShowProfile(); }));
        else { row.Children.Add(ActionButton("Sign In", (_, _) => ShowAuthPage("signin"), "#5566F0")); row.Children.Add(ActionButton("Sign Up", (_, _) => ShowAuthPage("signup"), "#7C3AED")); }
        sp.Children.Add(row);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    // ============================================================
    //  9-STEP SETUP WIZARD
    // ============================================================
    private void StartupAfterLoad()
    {
        if (File.Exists(Path.Combine(_dataDir, "safemode.flag"))) { ShowHome(); Notify("Safe Mode", "Safe Mode is on - startup apps skipped.", "OK"); return; }
        if (!string.IsNullOrWhiteSpace(_launchFile)) { StartupExtras(_launchFile); return; }
        if (!_settings.SetupComplete) ShowSetupWizard(0);
        else StartupExtras(null);
    }

    private void CompleteSetup(bool skipped = false)
    {
        _settings.SetupComplete = true;
        SaveSettings();
        if (_setupOverlay != null)
        {
            try { RootGrid.Children.Remove(_setupOverlay); } catch { }
            _setupOverlay = null;
        }
        ShowHome();
        StartupExtras(null);
    }

    private static readonly string[] SetupLanguages = { "English (US)", "English (UK)", "Espa\u00f1ol", "Fran\u00e7ais", "Deutsch", "Portugu\u00eas", "\u7b80\u4f53\u4e2d\u6587", "\u65e5\u672c\u8a9e", "\ud55c\uad6d\uc5b4", "\u0627\u0644\u0639\u0631\u0628\u064a\u0629" };
    private static readonly string[] SetupRegions = { "United States", "United Kingdom", "European Union", "Canada", "Australia", "India", "Japan", "Brazil", "Worldwide" };
    private static readonly string[] SetupThemes = { "Blue + Purple (GoOS)", "Dark Blue", "Light Purple" };
    private static readonly string[] SetupChannels = { "stable", "beta", "nightly" };

    private void ShowSetupWizard(int step)
    {
        _setupStep = Math.Max(0, Math.Min(SetupStepCount - 1, step));
        CloseOskIfOpen();
        var root = RootGrid;
        if (_setupOverlay != null) { try { root.Children.Remove(_setupOverlay); } catch { } _setupOverlay = null; }

        var overlay = new Border { Background = Brush("#F5070B1C") };
        Panel.SetZIndex(overlay, 100);
        var card = new Border
        {
            Width = 940, Background = Brush("#101838"), BorderBrush = Brush("#5566F0"), BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(30, 24, 30, 20),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var dock = new DockPanel();

        // ---- footer ----
        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < SetupStepCount; i++)
        {
            var on = i == _setupStep;
            dots.Children.Add(new Border
            {
                Width = on ? 26 : 10, Height = 10, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 6, 0),
                Background = on ? Brush("#67E8F9") : (i < _setupStep ? Brush("#5566F0") : Brush("#334175"))
            });
        }
        dots.Children.Add(new TextBlock { Text = "  Step " + (_setupStep + 1) + " of " + SetupStepCount, Foreground = Brush("#B4C0F0"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        Grid.SetColumn(dots, 0);
        footer.Children.Add(dots);
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        if (_setupStep > 0) btns.Children.Add(ActionButton("← Back", (_, _) => { ApplySetupProfileStep(); ShowSetupWizard(_setupStep - 1); }));
        if (_setupStep < SetupStepCount - 1)
        {
            btns.Children.Add(ActionButton("Skip Setup", (_, _) => { ApplySetupProfileStep(); CompleteSetup(true); }));
            btns.Children.Add(ActionButton("Next \u2192", (_, _) => { ApplySetupProfileStep(); ShowSetupWizard(_setupStep + 1); }, "#5566F0"));
        }
        else btns.Children.Add(ActionButton("\u2714 Enter GoOS", (_, _) => { ApplySetupProfileStep(); CompleteSetup(false); }, "#5566F0"));
        Grid.SetColumn(btns, 1);
        footer.Children.Add(btns);
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);

        // ---- body ----
        var body = new StackPanel();
        dock.Children.Add(body);
        void Title(string t, string sub)
        {
            body.Children.Add(new TextBlock { Text = t, Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(new TextBlock { Text = sub, Foreground = Brush("#B4C0F0"), FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        }
        void Para(string t, string color = "#B4C0F0", double size = 15)
            => body.Children.Add(new TextBlock { Text = t, Foreground = Brush(color), FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

        switch (_setupStep)
        {
            case 0:
                Title("Welcome to GoOS", "Let's set up GoOS 1™ - 9 quick steps.");
                body.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/hero-banner.png")), Height = 260, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });
                Para("This wizard sets up language, theme, your GoSo Account profile, network and update channel, controller test, privacy and your local data store.", "#DCE4FF", 16);
                Para("GoOS is portable: everything lives on this USB (data\\ folder). This is NOT a bootable USB.");
                break;

            case 1:
                Title("Language & Region", "Choose how GoOS labels your console and which store region you prefer.");
                Para("Language: " + _settings.Language, "#EEF2FF", 18);
                var langRow = new WrapPanel();
                foreach (var l in SetupLanguages)
                {
                    var lang = l;
                    langRow.Children.Add(ActionButton(lang, (_, _) => { _settings.Language = lang; SaveSettings(); ShowSetupWizard(1); }, string.Equals(lang, _settings.Language) ? "#5566F0" : null));
                }
                body.Children.Add(langRow);
                body.Children.Add(new TextBlock { Text = "Region: " + _settings.Region, Foreground = Brush("#EEF2FF"), FontSize = 18, Margin = new Thickness(0, 12, 0, 8) });
                var regRow = new WrapPanel();
                foreach (var r0 in SetupRegions)
                {
                    var r = r0;
                    regRow.Children.Add(ActionButton(r, (_, _) => { _settings.Region = r; SaveSettings(); ShowSetupWizard(1); }, string.Equals(r, _settings.Region) ? "#5566F0" : null));
                }
                body.Children.Add(regRow);
                break;

            case 2:
                Title("Display & Theme", "Pick the GoOS look. The default mixes light blue, dark blue, light purple and dark purple.");
                var themeRow = new WrapPanel();
                foreach (var t0 in SetupThemes)
                {
                    var t = t0;
                    themeRow.Children.Add(ActionButton(t, (_, _) => { _settings.ThemeName = t; SaveSettings(); ShowSetupWizard(2); }, string.Equals(t, _settings.ThemeName) ? "#5566F0" : null));
                }
                body.Children.Add(themeRow);
                body.Children.Add(new Border
                {
                    Height = 150, Margin = new Thickness(0, 16, 0, 0), CornerRadius = new CornerRadius(8),
                    Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#1E3A8A"), (Color)ColorConverter.ConvertFromString("#8B5CF6"), 0),
                    Child = new TextBlock { Text = "Theme preview - " + _settings.ThemeName, Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                });
                break;

            case 3:
                Title("GoSo Account", "Sign up or sign in. Your account is stored locally on this USB; nothing is uploaded.");
                body.Children.Add(new TextBlock { Text = "Username", Foreground = Brush("#B4C0F0") });
                _wizUserBox = new TextBox { Text = _wizUserText, Width = 340, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8), VerticalContentAlignment = VerticalAlignment.Center };
                _wizUserBox.TextChanged += (_, _) => _wizUserText = _wizUserBox.Text;
                WireTextBox(_wizUserBox);
                body.Children.Add(_wizUserBox);
                body.Children.Add(new TextBlock { Text = "Display name (for Sign Up)", Foreground = Brush("#B4C0F0") });
                _wizNameBox = new TextBox { Text = _wizNameText, Width = 340, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8), VerticalContentAlignment = VerticalAlignment.Center };
                _wizNameBox.TextChanged += (_, _) => _wizNameText = _wizNameBox.Text;
                WireTextBox(_wizNameBox);
                body.Children.Add(_wizNameBox);
                body.Children.Add(new TextBlock { Text = "Email (optional)", Foreground = Brush("#B4C0F0") });
                _wizEmailBox = new TextBox { Text = _wizEmailText, Width = 340, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8), VerticalContentAlignment = VerticalAlignment.Center };
                _wizEmailBox.TextChanged += (_, _) => _wizEmailText = _wizEmailBox.Text;
                WireTextBox(_wizEmailBox);
                body.Children.Add(_wizEmailBox);
                body.Children.Add(new TextBlock { Text = "Password (min 4 chars)", Foreground = Brush("#B4C0F0") });
                _wizPassBox = new PasswordBox { Password = _wizPassText, Width = 340, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) };
                _wizPassBox.PasswordChanged += (_, _) => _wizPassText = _wizPassBox.Password;
                body.Children.Add(_wizPassBox);
                Para(_account.SignedIn ? "Currently signed in as " + _account.DisplayName + " (@" + _account.Username + ")." : "No account signed in yet.", "#67E8F9", 14);
                var accRow = new WrapPanel();
                accRow.Children.Add(ActionButton("Sign Up", (_, _) =>
                {
                    if (CreateAccount(_wizUserText, _wizNameText, _wizEmailText, _wizPassText, out var msg)) { MessageBox.Show(msg, "GoOS Setup"); ShowSetupWizard(4); }
                    else MessageBox.Show(msg, "GoOS Setup");
                }, "#5566F0"));
                accRow.Children.Add(ActionButton("Sign In", (_, _) =>
                {
                    if (SignInAccount(_wizUserText, _wizPassText, out var msg)) { MessageBox.Show(msg, "GoOS Setup"); ShowSetupWizard(4); }
                    else MessageBox.Show(msg, "GoOS Setup");
                }));
                accRow.Children.Add(ActionButton("Continue as Guest \u2192", (_, _) => ShowSetupWizard(4)));
                body.Children.Add(accRow);
                break;

            case 4:
                Title("Your Profile", "Set the name and status shown on your dashboard and to friends.");
                Para("Signed in as: " + (_account.SignedIn ? "@" + _account.Username : "Guest"));
                body.Children.Add(new TextBlock { Text = "Display name", Foreground = Brush("#B4C0F0") });
                _wizNameBox = new TextBox { Text = string.IsNullOrEmpty(_wizNameText) ? _account.DisplayName : _wizNameText, Width = 340, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
                _wizNameText = _wizNameBox.Text;
                _wizNameBox.TextChanged += (_, _) => _wizNameText = _wizNameBox.Text;
                WireTextBox(_wizNameBox);
                body.Children.Add(_wizNameBox);
                body.Children.Add(new TextBlock { Text = "Bio / status", Foreground = Brush("#B4C0F0") });
                var bio = new TextBox { Text = string.IsNullOrEmpty(_account.Bio) ? "Ready to play on GoOS" : _account.Bio, Width = 520, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 12) };
                WireTextBox(bio);
                _setupBioBox = bio;
                body.Children.Add(bio);
                body.Children.Add(new TextBlock { Text = "GoSo Account ID: " + _account.AccountId + "   -   change these later in Profile.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 4, 0, 0) });
                body.Children.Add(new TextBlock { Text = " " });
                break;

            case 5:
                Title("Network & Updates", "Check your connection and choose how GoOS receives software updates.");
                Para("GoOS Software Update API: fetches a JSON manifest (version, notes, download URL) and tells you when a new GoOS build is available.");
                body.Children.Add(new TextBlock { Text = "Update API URL", Foreground = Brush("#B4C0F0") });
                _wizApiBox = new TextBox { Text = string.IsNullOrEmpty(_settings.UpdateApiUrl) ? DefaultUpdateApiUrl : _settings.UpdateApiUrl, Width = 760, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) };
                _wizApiBox.TextChanged += (_, _) => _settings.UpdateApiUrl = _wizApiBox.Text.Trim();
                WireTextBox(_wizApiBox);
                body.Children.Add(_wizApiBox);
                body.Children.Add(new TextBlock { Text = "Update channel: " + _settings.UpdateChannel, Foreground = Brush("#EEF2FF"), FontSize = 17, Margin = new Thickness(0, 0, 0, 6) });
                var chRow = new WrapPanel();
                foreach (var c0 in SetupChannels)
                {
                    var c = c0;
                    chRow.Children.Add(ActionButton(c, (_, _) => { _settings.UpdateChannel = c; SaveSettings(); ShowSetupWizard(5); }, string.Equals(c, _settings.UpdateChannel) ? "#5566F0" : null));
                }
                body.Children.Add(chRow);
                var testRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                var testResult = new TextBlock { Foreground = Brush("#67E8F9"), Margin = new Thickness(10, 8, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                testRow.Children.Add(ActionButton("Test Update API", async (_, _) =>
                {
                    testResult.Text = "Checking...";
                    var res = await UpdateService.CheckAsync(_settings.UpdateApiUrl, _root, _settings.UpdateChannel);
                    testResult.Text = res.Ok && res.Manifest != null ? "OK - latest v" + res.Manifest.Version + " (" + res.Manifest.Channel + ")" : "Failed: " + res.Message;
                }, "#5566F0"));
                testRow.Children.Add(testResult);
                body.Children.Add(testRow);
                break;

            case 6:
                Title("Controller & Input Test", "Keyboard, mouse, touch and Xbox-layout controllers (XInput) all work in GoOS.");
                var ctrlOk = _controllerIndex >= 0;
                body.Children.Add(new Border
                {
                    Padding = new Thickness(16), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 12), Background = Brush(ctrlOk ? "#123B2A" : "#1A2448"),
                    Child = new TextBlock { Text = ctrlOk ? "\u2714 Controller detected on port " + (_controllerIndex + 1) + " - press D-pad / A / B to test." : "No controller detected right now. Plug in a controller and press any button (optional - you can continue).", Foreground = Brush("#EEF2FF"), FontSize = 16, TextWrapping = TextWrapping.Wrap }
                });
                Para("\u2022 D-pad / Left stick = move white selection outline", "#DCE4FF");
                Para("\u2022 A = select   \u2022 B = back   \u2022 Start = Guide menu   \u2022 X = On-screen keyboard   \u2022 Y = Search");
                Para("\u2022 LB / RB = switch tabs");
                Para("You can re-run this setup later from Settings \u2192 Setup Wizard.", "#9AA6D4");
                break;

            case 7:
                Title("Privacy & Data Store", "You are in control of your data.");
                Para("Everything GoOS stores lives in the data\\ folder on this USB:");
                Para("\u2022 library.json - games and apps   \u2022 accounts.json - GoSo Accounts (salted hashes)\r\n\u2022 friends.json / chat.json   \u2022 settings.json   \u2022 store.json   \u2022 ai-history.json", "#DCE4FF");
                Para("No analytics, no telemetry. GoOS only contacts the internet when you open online apps (YouTube, ChatGPT, Chrome, GoSo Store page) or when you check for software updates.");
                var prRow = new WrapPanel();
                prRow.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
                prRow.Children.Add(ActionButton("Open Data Store Page", (_, _) => { CompleteSetup(); ShowDataStore(); }));
                prRow.Children.Add(ActionButton("Run Self Test", (_, _) => RunSelfTest()));
                body.Children.Add(prRow);
                break;

            case 8:
                Title("You're all set!", "GoOS 1™ is ready.");
                Para("Language: " + _settings.Language + "   -   Region: " + _settings.Region);
                Para("Theme: " + _settings.ThemeName + "   -   Update channel: " + _settings.UpdateChannel);
                Para("Account: " + (_account.SignedIn ? _account.DisplayName + " (@" + _account.Username + ")" : "Guest - you can sign in any time from the GS button"));
                Para("GoSo Store: 3000 games + 3000 apps. Say things like \"open YouTube\" or \"play Neon Drift 3D\" to the AI Assistant.", "#67E8F9");
                Para("Tip: press Esc for the Guide menu (desktop windows, restart, shut down, exit). F2 opens the on-screen keyboard.");
                break;
        }

        card.Child = dock;
        overlay.Child = card;

        // capture profile step values before advancing / finishing
        overlay.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; } };
        var origComplete = _setupStep;
        _setupOverlay = overlay;

        // Capture-on-leave for profile step by wrapping navigation via footer buttons:
        // simplest: apply live values whenever leaving step 4
        if (_setupStep == 4)
        {
            _setupNameBox = _wizNameBox;
        }
        root.Children.Add(overlay);
        _ = origComplete;
    }

    private TextBox? _setupNameBox;
    private TextBox? _setupBioBox;

    private void CloseOskIfOpen()
    {
        if (_oskOpen) { try { ToggleOsk(); } catch { } }
    }

    private void ApplySetupProfileStep()
    {
        try
        {
            if (_setupStep == 4)
            {
                if (!string.IsNullOrWhiteSpace(_wizNameText)) _account.DisplayName = _wizNameText.Trim();
                if (_setupBioBox != null && !string.IsNullOrWhiteSpace(_setupBioBox.Text)) _account.Bio = _setupBioBox.Text.Trim();
                SyncCurrentAccountToList();
                UpdateUserTile();
            }
            if (_setupStep == 5 && _wizApiBox != null && !string.IsNullOrWhiteSpace(_wizApiBox.Text))
            {
                _settings.UpdateApiUrl = _wizApiBox.Text.Trim();
                SaveSettings();
            }
        }
        catch { }
    }
}


// ============================================================
//  PART B: GoSo Store, AI Assistant, Updates, Data Store, Dev Kit, Library grouping / drag-drop
// ============================================================
public partial class MainWindow
{
    // ------------------------------------------------------------
    //  GoSo Store (3000 games + 3000 apps)
    // ------------------------------------------------------------
    private void ShowGoSoStore(bool reset = true)
    {
        if (reset)
        {
            _storeType = "games";
            _storePage = 1;
            _storeQuery = "";
            _storeCategory = "All";
        }
        RenderGoSoStore();
    }

    private List<CatalogItem> StoreCatalogFiltered(out string label)
    {
        label = "";
        if (_storeType == "classic" || _storeType == "installed") return new List<CatalogItem>();
        var query = _storeQuery.Trim().ToLowerInvariant();
        IEnumerable<CatalogItem> src;
        if (query.Length > 0)
        {
            src = GoSoCatalog.Games.Concat(GoSoCatalog.Apps);
            label = "Search: \"" + _storeQuery.Trim() + "\"";
        }
        else
        {
            src = _storeType == "apps" ? GoSoCatalog.Apps : GoSoCatalog.Games;
            label = _storeType == "apps" ? "Apps" : "Games";
        }
        if (!string.Equals(_storeCategory, "All", StringComparison.OrdinalIgnoreCase) && query.Length == 0)
            src = src.Where(x => x.Category == _storeCategory);
        if (query.Length > 0)
            src = src.Where(x => x.Name.ToLowerInvariant().Contains(query) || x.Category.ToLowerInvariant().Contains(query) || x.Publisher.ToLowerInvariant().Contains(query) || x.Description.ToLowerInvariant().Contains(query));
        return src.ToList();
    }

    private void RenderGoSoStore()
    {
        SetPage("GoSo Store", "GoSo Store - " + GoSoCatalog.GamesCount + " games + " + GoSoCatalog.AppsCount + " apps. 2D games and apps are paid via Stripe; 3D games/classics include free items.");
        var installed = _library.Count(x => !string.IsNullOrEmpty(x.CatalogId));
        var classicOwned = StoreCatalog().Count(i => File.Exists(Path.Combine(_root, "games", i.FileName)));
        ContentPanel.Children.Add(new TextBlock { Text = "GoSo Store catalog: " + GoSoCatalog.GamesCount + " games + " + GoSoCatalog.AppsCount + " apps   -   Installed from GoSo Store: " + installed + "   -   Classic games installed: " + classicOwned, Foreground = Brush("#67E8F9"), Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });

        // tabs
        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        void Tab(string label, string type)
        {
            var t = type;
            tabs.Children.Add(ActionButton(label, (_, _) => { _storeType = t; _storeCategory = "All"; _storeQuery = ""; _storePage = 1; RenderGoSoStore(); }, _storeType == t ? "#5566F0" : null));
        }
        Tab("🎮 Games (" + GoSoCatalog.GamesCount + ")", "games");
        Tab("🧩 Apps (" + GoSoCatalog.AppsCount + ")", "apps");
        Tab("🕹 Classic (" + StoreCatalog().Count + ")", "classic");
        Tab("📦 Installed (" + installed + ")", "installed");
        ContentPanel.Children.Add(tabs);

        // search
        if (_storeType == "games" || _storeType == "apps" || _storeQuery.Length > 0)
        {
            var searchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var sb = new TextBox { Text = _storeQuery, Width = 380, Height = 38, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
            WireTextBox(sb);
            void DoSearch()
            {
                _storeQuery = sb.Text.Trim();
                _storePage = 1;
                _storeCategory = "All";
                RenderGoSoStore();
            }
            sb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; DoSearch(); } };
            searchRow.Children.Add(sb);
            searchRow.Children.Add(ActionButton("Search", (_, _) => DoSearch(), "#5566F0"));
            if (_storeQuery.Length > 0)
                searchRow.Children.Add(ActionButton("Clear", (_, _) => { _storeQuery = ""; _storePage = 1; RenderGoSoStore(); }));
            if (_storeType != "installed")
                searchRow.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
            ContentPanel.Children.Add(searchRow);
        }

        if (_storeType == "classic") { RenderClassicStore(); return; }
        if (_storeType == "installed") { RenderInstalledStore(); return; }

        // category chips (only for Games / Apps without search)
        if (_storeQuery.Length == 0 && (_storeType == "games" || _storeType == "apps"))
        {
            var cats = (_storeType == "apps" ? GoSoCatalog.Apps : GoSoCatalog.Games).Select(x => x.Category).Distinct().ToList();
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            chips.Children.Add(ActionButton("All", (_, _) => { _storeCategory = "All"; _storePage = 1; RenderGoSoStore(); }, _storeCategory == "All" ? "#5566F0" : null));
            foreach (var c0 in cats)
            {
                var c = c0;
                chips.Children.Add(ActionButton(c, (_, _) => { _storeCategory = c; _storePage = 1; RenderGoSoStore(); }, _storeCategory == c ? "#5566F0" : null));
            }
            ContentPanel.Children.Add(chips);
        }

        var items = StoreCatalogFiltered(out var label);
        int totalPages = Math.Max(1, (items.Count + StorePageSize - 1) / StorePageSize);
        if (_storePage > totalPages) _storePage = totalPages;
        if (_storePage < 1) _storePage = 1;
        int start = (_storePage - 1) * StorePageSize;
        var pageItems = items.Skip(start).Take(StorePageSize).ToList();

        ContentPanel.Children.Add(new TextBlock
        {
            Text = (label.StartsWith("Search") ? label : _storeCategory == "All" ? label : label + " / " + _storeCategory) +
                   "   -   showing " + (items.Count == 0 ? 0 : start + 1) + "-" + (start + pageItems.Count) + " of " + items.Count,
            Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 0, 0, 8)
        });

        if (items.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "No GoSo Store items match your search.", Foreground = Brush("#EEF2FF"), FontSize = 18, Margin = new Thickness(0, 8, 0, 8) });
            return;
        }

        // pager top
        ContentPanel.Children.Add(BuildStorePager(totalPages));
        var grid = TileGrid();
        foreach (var item in pageItems)
        {
            var it = item;
            bool isInstalled = _library.Any(x => x.CatalogId == it.Id);
            var priceText = it.Price > 0 ? ("$" + it.Price.ToString("0.00")) : "Free";
            string sub = (isInstalled ? "Installed - " : "") + it.Category + " - * " + it.Rating.ToString("0.0") + " - " + it.SizeMb + " MB - " + priceText;
            var bg = it.Type == "app" ? "#3B1D8F" : "#312E81";
            grid.Children.Add(Tile(it.Name, sub, bg, () => InstallAndOpenCatalogItem(it), 300, 150, it.Icon, 20));
        }
        ContentPanel.Children.Add(grid);
        ContentPanel.Children.Add(BuildStorePager(totalPages));
        ContentPanel.Children.Add(new TextBlock { Text = "Click a tile to view details. Free items install instantly; paid items use Stripe Checkout, then install. Reviews are available on each item.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
    }

    private FrameworkElement BuildStorePager(int totalPages)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("◀ Prev", (_, _) => { if (_storePage > 1) { _storePage--; RenderGoSoStore(); } }));
        row.Children.Add(new TextBlock { Text = "  Page " + _storePage + " of " + totalPages + "  ", Foreground = Brush("#EEF2FF"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(ActionButton("Next ▶", (_, _) => { if (_storePage < totalPages) { _storePage++; RenderGoSoStore(); } }, "#5566F0"));
        return row;
    }

    private void RenderClassicStore()
    {
        var grid = TileGrid();
        foreach (var item in StoreCatalog())
        {
            var full = Path.Combine(_root, "games", item.FileName);
            var owned = File.Exists(full);
            grid.Children.Add(Tile(item.Name, owned ? "Owned - Installed" : item.Desc, owned ? "#1E3A8A" : "#312E81", () => GetStoreItem(item), 300, 170, owned ? "✅" : "🕹", 24));
        }
        ContentPanel.Children.Add(grid);
        ContentPanel.Children.Add(new TextBlock { Text = "Classic free GoOS games - click a tile to install locally. Installed classic games appear in Library, Games and Pins.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
    }

    private void RenderInstalledStore()
    {
        var list = _library.Where(x => !string.IsNullOrEmpty(x.CatalogId)).OrderBy(x => x.Name).ToList();
        if (list.Count == 0)
        {
            ContentPanel.Children.Add(new TextBlock { Text = "Nothing installed from GoSo Store yet. Open Games or Apps and click a tile to install.", Foreground = Brush("#B4C0F0"), FontSize = 16, Margin = new Thickness(0, 6, 0, 6), TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var g0 in list)
        {
            var g = g0;
            var row = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 8) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = (string.IsNullOrEmpty(g.Icon) ? "🎮" : g.Icon) + "  " + g.Name, Foreground = Brush("#EEF2FF"), FontSize = 19, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = g.Kind + " - " + g.Description, Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap });
            var btns = new WrapPanel();
            btns.Children.Add(ActionButton("▶ Play", (_, _) => LaunchGame(g), "#5566F0"));
            btns.Children.Add(ActionButton("Uninstall", (_, _) => UninstallCatalogItem(g)));
            btns.Children.Add(ActionButton("Copy Name", (_, _) => { try { Clipboard.SetText(g.Name); MessageBox.Show("Copied: " + g.Name, "GoSo Store"); } catch { } }));
            sp.Children.Add(btns);
            row.Child = sp;
            ContentPanel.Children.Add(row);
        }
    }

    private static string HtmlEscape(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private string BuildCatalogHtml(CatalogItem item)
    {
        var n = HtmlEscape(item.Name);
        var d = HtmlEscape(item.Description);
        var p = HtmlEscape(item.Publisher);
        var c = HtmlEscape(item.Category);
        var head = "<!doctype html><html><head><meta charset=\"utf-8\"/><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"/><title>" + n + "</title><style>" +
                   "html,body{margin:0;height:100%;font-family:'Segoe UI',Arial,sans-serif;color:#eef2ff;background:linear-gradient(135deg,#0a1030,#1e1b4b 55%,#3b1d8f);overflow:hidden}" +
                   ".wrap{height:100%;display:flex;align-items:center;justify-content:center}.card{width:620px;max-width:88%;background:rgba(10,16,48,.72);border:1px solid #5566f0;border-radius:14px;padding:28px 32px;box-shadow:0 12px 40px rgba(0,0,0,.45)}" +
                   ".ic{font-size:52px}.nm{font-size:32px;font-weight:700;margin:6px 0 4px}.meta{color:#a5b4fc;font-size:14px;margin-bottom:12px}.ds{color:#dce4ff;font-size:16px;line-height:1.45;margin-bottom:16px}" +
                   ".tag{display:inline-block;background:#5566f0;border-radius:20px;padding:3px 12px;font-size:12px;font-weight:600;margin-right:6px}" +
                   "button{background:#5566f0;color:#fff;border:0;border-radius:8px;padding:12px 20px;font-size:16px;font-weight:600;cursor:pointer;margin-right:8px}" +
                   "button:hover{background:#6d7cff}textarea{width:100%;height:130px;box-sizing:border-box;background:#0c1330;color:#eef2ff;border:1px solid #334175;border-radius:8px;padding:10px;font-size:15px;font-family:Segoe UI,Arial,sans-serif}" +
                   ".foot{margin-top:16px;color:#9aa6d4;font-size:12px}</style></head><body><div class=\"wrap\"><div class=\"card\">";
        string body;
        if (item.Type == "game")
        {
            body = "<div class=\"ic\">" + item.Icon + "</div><div class=\"nm\">" + n + "</div><div class=\"meta\"><span class=\"tag\">" + c + "</span> ⭐ " + item.Rating.ToString("0.0") + " · " + item.SizeMb + " MB · v" + item.Version + " · " + p + "</div>" +
                   "<div class=\"ds\">" + d + "</div>" +
                   "<div id=\"stage\" style=\"position:relative;height:170px;background:#0c1330;border:1px solid #334175;border-radius:10px;overflow:hidden;cursor:crosshair\">" +
                   "<div id=\"orb\" style=\"position:absolute;width:58px;height:58px;border-radius:50%;background:radial-gradient(circle at 35% 35%,#a5b4fc,#5566f0 60%,#3b1d8f);box-shadow:0 0 22px #5566f0\"></div>" +
                   "<div style=\"position:absolute;left:12px;top:10px;font-size:15px;font-weight:700\">Score: <span id=\"sc\">0</span></div></div>" +
                   "<div class=\"foot\">Tap / click the glowing orb to score. Installed from GoSo Store on GoOS.</div>" +
                   "<script>(function(){var sc=0,left=120,top=50,vx=2.2,vy=1.6,orb=document.getElementById('orb'),stage=document.getElementById('stage'),el=document.getElementById('sc');" +
                   "function tick(){var w=stage.clientWidth||560,h=stage.clientHeight||170;left+=vx;top+=vy;if(left<0||left>w-58)vx=-vx;if(top<0||top>h-58)vy=-vy;orb.style.left=Math.max(0,Math.min(w-58,left))+'px';orb.style.top=Math.max(0,Math.min(h-58,top))+'px';}" +
                   "setInterval(tick,30);stage.onclick=function(e){var r=stage.getBoundingClientRect();var x=(e.clientX||e.pageX)-r.left,y=(e.clientY||e.pageY)-r.top;x-=left+29;y-=top+29;if(x*x+y*y<45*45){sc++;el.innerHTML=sc;vx*=1.06;vy*=1.06;}};" +
                   "})();</script>";
        }
        else
        {
            body = "<div class=\"ic\">" + item.Icon + "</div><div class=\"nm\">" + n + "</div><div class=\"meta\"><span class=\"tag\">" + c + "</span> ⭐ " + item.Rating.ToString("0.0") + " · " + item.SizeMb + " MB · v" + item.Version + " · " + p + "</div>" +
                   "<div class=\"ds\">" + d + "</div>" +
                   "<div style=\"font-size:13px;color:#a5b4fc;margin-bottom:6px\">Quick notes (saved on this console)</div>" +
                   "<textarea id=\"notes\" placeholder=\"Type your notes here...\"></textarea>" +
                   "<div style=\"margin-top:12px\"><span id=\"saved\" style=\"color:#67e8f9;font-size:13px\"></span></div>" +
                   "<div class=\"foot\">GoSo Store app - works inside the GoOS frame.</div>" +
                   "<script>(function(){var t=document.getElementById('notes'),s=document.getElementById('saved'),k='goos.store.'+'" + item.Id + "';try{t.value=localStorage.getItem(k)||'';}catch(e){}" +
                   "t.oninput=function(){try{localStorage.setItem(k,t.value);s.innerHTML='Saved';setTimeout(function(){s.innerHTML='';},900);}catch(e){}};})();</script>";
        }
        return head + body + "</div></div></body></html>";
    }

    private GameItem InstallCatalogItem(CatalogItem item)
    {
        var existing = _library.FirstOrDefault(x => x.CatalogId == item.Id);
        if (existing != null && File.Exists(existing.Path)) return existing;
        var dir = Path.Combine(_root, "games", "goos-store", item.Type);
        Directory.CreateDirectory(dir);
        var full = Path.Combine(dir, item.Id + ".html");
        File.WriteAllText(full, BuildCatalogHtml(item), new UTF8Encoding(false));
        if (existing == null)
        {
            int maxOrder = _library.Count == 0 ? 0 : _library.Max(x => x.Order);
            existing = new GameItem
            {
                Name = item.Name,
                Path = full,
                Kind = item.Type == "game" ? "GoSo Store Game" : "GoSo Store App",
                Description = item.Category + " - " + item.Publisher + " - v" + item.Version,
                Group = item.Type == "game" ? "Games" : "Apps",
                CatalogId = item.Id,
                Icon = item.Icon,
                Order = maxOrder + 1
            };
            _library.Add(existing);
        }
        else existing.Path = full;
        if (!_storeState.InstalledIds.Contains(item.Id)) _storeState.InstalledIds.Add(item.Id);
        if (!_settings.Groups.Any(g => g.Equals(existing.Group, StringComparison.OrdinalIgnoreCase))) _settings.Groups.Add(existing.Group);
        SaveJson(_storeFile, _storeState);
        SaveJson(_libraryFile, _library);
        SaveSettings();
        return existing;
    }

    private void InstallAndOpenCatalogItem(CatalogItem item)
    {
        ShowStoreItemDetail(item);
    }

    private void InstallCatalogItemNow(CatalogItem item)
    {
        try
        {
            var g = InstallCatalogItem(item);
            try { AddDesktopShortcutForGame(g); } catch { }
            _chat.Add(new ChatMessage { From = "GoSo Store", Text = "Installed " + item.Name + " (" + item.Type + "). Added to desktop.", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
            try { RenderDesktopIcons(); } catch { }
            LaunchGame(g);
        }
        catch (Exception ex) { MessageBox.Show("Install failed: " + ex.Message, "GoSo Store"); }
    }

    private void UninstallCatalogItem(GameItem g)
    {
        try
        {
            var item = GoSoCatalog.Find(g.CatalogId);
            if (item != null) _storeState.InstalledIds.Remove(item.Id);
            _library.Remove(g);
            try { if (File.Exists(g.Path) && g.Path.IndexOf("goos-store", StringComparison.OrdinalIgnoreCase) >= 0) File.Delete(g.Path); } catch { }
            SaveJson(_libraryFile, _library);
            SaveJson(_storeFile, _storeState);
            _chat.Add(new ChatMessage { From = "GoSo Store", Text = "Uninstalled " + g.Name + ".", Time = DateTime.Now.ToString("HH:mm") });
            SaveJson(_chatFile, _chat);
            RenderGoSoStore();
        }
        catch (Exception ex) { MessageBox.Show("Uninstall failed: " + ex.Message, "GoSo Store"); }
    }

    // ------------------------------------------------------------
    //  AI Assistant - opens apps/games from natural language
    // ------------------------------------------------------------
    private void ShowAiAssistant()
    {
        SetPage("AI Assistant", "GoOS AI Assistant - say or type an app or game and I will open it");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 1040, HorizontalAlignment = HorizontalAlignment.Left };
        var csp = new StackPanel();
        csp.Children.Add(new TextBlock { Text = "🤖 GoOS AI Assistant", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.Bold });
        csp.Children.Add(new TextBlock { Text = "Try: \"open YouTube\", \"play Neon Drift 3D\", \"open ChatGPT\", \"install Space Arena\", \"open GoSo Store\", \"check for updates\", \"sign in\", \"open settings\"", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
        var chips = new WrapPanel();
        foreach (var chip in new[] { "Open YouTube", "Play Neon Drift 3D", "Open Google Chrome", "Open ChatGPT", "Open GoSo Store", "Open Software Update", "Open Settings" })
        {
            var text = chip;
            chips.Children.Add(ActionButton(chip, (_, _) => AiSubmit(text)));
        }
        csp.Children.Add(chips);
        card.Child = csp;
        ContentPanel.Children.Add(card);

        var outBorder = new Border { Background = Brush("#0C1330"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10), MaxWidth = 1040, HorizontalAlignment = HorizontalAlignment.Left };
        _aiOutput = new StackPanel();
        outBorder.Child = _aiOutput;
        ContentPanel.Children.Add(outBorder);
        RenderAiHistory();

        var inputRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8), MaxWidth = 1040, HorizontalAlignment = HorizontalAlignment.Left };
        var sendBtn = new Button { Content = "Send", Padding = new Thickness(18, 10, 18, 10), Margin = new Thickness(8, 0, 0, 0), Background = Brush("#5566F0") };
        DockPanel.SetDock(sendBtn, Dock.Right);
        _aiBox = new TextBox { Name = "AiInputBox", Height = 42, FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center, Width = 860 };
        WireTextBox(_aiBox);
        _aiBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; AiSubmit(_aiBox.Text); } };
        sendBtn.Click += (_, _) => AiSubmit(_aiBox?.Text ?? "");
        inputRow.Children.Add(sendBtn);
        inputRow.Children.Add(_aiBox);
        ContentPanel.Children.Add(inputRow);

        var row = new WrapPanel();
        row.Children.Add(ActionButton("Clear Conversation", (_, _) => { _aiHistory.Clear(); SaveJson(_aiHistoryFile, _aiHistory); ShowAiAssistant(); }));
        row.Children.Add(ActionButton("On-Screen Keyboard", (_, _) => ToggleOsk()));
        row.Children.Add(ActionButton("Open GoSo Store", (_, _) => ShowGoSoStore()));
        ContentPanel.Children.Add(row);
        Dispatcher.BeginInvoke(new Action(() => { try { _aiBox?.Focus(); } catch { } }), DispatcherPriority.Input);
    }

    private void RenderAiHistory()
    {
        if (_aiOutput == null) return;
        _aiOutput.Children.Clear();
        if (_aiHistory.Count == 0)
        {
            _aiOutput.Children.Add(new TextBlock { Text = "Assistant: Hi! I'm the GoOS AI Assistant. Tell me which app or game to open - I can launch anything installed on your console.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var m in _aiHistory.Skip(Math.Max(0, _aiHistory.Count - 40)))
        {
            var isUser = m.Role == "user";
            _aiOutput.Children.Add(new TextBlock
            {
                Text = (isUser ? "You: " : "Assistant: ") + m.Text,
                Foreground = Brush(isUser ? "#67E8F9" : "#EEF2FF"),
                FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
            });
        }
    }

    private void AiSubmit(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return;
        var (reply, act) = AiRespond(text);
        _aiHistory.Add(new AiMessage { Role = "user", Text = text });
        _aiHistory.Add(new AiMessage { Role = "assistant", Text = reply });
        if (_aiHistory.Count > 100) _aiHistory.RemoveRange(0, _aiHistory.Count - 100);
        SaveJson(_aiHistoryFile, _aiHistory);
        if (_aiBox != null) _aiBox.Text = "";
        RenderAiHistory();
        if (act != null)
        {
            Dispatcher.BeginInvoke(new Action(() => { try { act(); } catch (Exception ex) { MessageBox.Show("Assistant could not complete that: " + ex.Message, "GoOS AI Assistant"); } }), DispatcherPriority.Background);
        }
    }

    private static readonly Dictionary<string, string> AiAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        { "yt", "YouTube" }, { "youtube", "YouTube" }, { "chrome", "Google Chrome" }, { "google", "Google Chrome" }, { "browser", "Google Chrome" },
        { "gpt", "ChatGPT" }, { "chatgpt", "ChatGPT" }, { "chat gpt", "ChatGPT" }, { "openai", "ChatGPT" }, { "ai chat", "ChatGPT" },
        { "store", "GoSo Store" }, { "shop", "GoSo Store" }, { "gosso store", "GoSo Store" }, { "goso store", "GoSo Store" }, { "gosostore", "GoSo Store" },
        { "settings", "Settings" }, { "setting", "Settings" }, { "update", "Software Update" }, { "updates", "Software Update" }, { "software update", "Software Update" },
        { "profile", "Profile & GoSo Account" }, { "account", "Profile & GoSo Account" }, { "sign in", "Sign In" }, { "sign up", "Sign Up" }, { "login", "Sign In" }, { "register", "Sign Up" },
        { "data", "Data Store" }, { "data store", "Data Store" }, { "dev kit", "GoOS Dev Kit" }, { "devkit", "GoOS Dev Kit" }, { "developer", "GoOS Dev Kit" },
        { "setup", "Setup Wizard" }, { "wizard", "Setup Wizard" }, { "voice", "Voice Chat" }, { "voice chat", "Voice Chat" }, { "friends", "Friends" },
        { "tracker", "Tracker / Map" }, { "map", "Tracker / Map" }, { "keyboard", "On-Screen Keyboard" }, { "osk", "On-Screen Keyboard" },
        { "home", "Home" }, { "pins", "Pins" }, { "pinned", "Pins" }, { "games", "Games" }, { "apps", "Apps" }, { "library", "Library" }, { "music", "Music" },
        { "organize", "Organize Library" }, { "assistant", "AI Assistant" }, { "ai assistant", "AI Assistant" }
    };

    private (string Reply, Action? Act) AiRespond(string input)
    {
        var raw = input.Trim();
        var low = raw.ToLowerInvariant();
        if (low == "help" || low == "?" || low.Contains("what can you do") || low.Contains("commands"))
            return ("I can open apps and games for you. Try \"open YouTube\", \"play Neon Drift 3D\", \"open Google Chrome\", \"open ChatGPT\", \"install <name>\" for GoSo Store items, \"open GoSo Store\", \"check for updates\", \"sign in\", \"open settings\", or \"open data store\".", null);

        bool wantsInstall = low.StartsWith("install ") || low.StartsWith("download ") || low.StartsWith("get ") || low.Contains(" install ");
        bool wantsPlay = low.Contains("play ") || low.StartsWith("play") || low.Contains("game");
        var cleaned = Regex.Replace(low, @"[?!.,;:]+", " ");
        cleaned = Regex.Replace(cleaned, @"\b(please|can you|could you|would you|hey goos|hey|goos|for me|now|thanks|thank you|i want to|i wanna|let'?s|lets)\b", " ");
        cleaned = Regex.Replace(cleaned, @"^\s*(open|launch|play|start|run|show|go to|switch to|install|download|get|find|search for|search)\s+", " ");
        cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();

        // 1) install from GoSo Store catalog
        if (wantsInstall && cleaned.Length >= 2)
        {
            CatalogItem? bestCat = null; int bestScore = 0;
            foreach (var c in GoSoCatalog.Games.Concat(GoSoCatalog.Apps))
            {
                var n = c.Name.ToLowerInvariant();
                int score = 0;
                if (n == cleaned) score = 120;
                else if (n.Contains(cleaned) || cleaned.Contains(n)) score = 80 + Math.Min(10, n.Length);
                else if (c.Id.Equals(cleaned, StringComparison.OrdinalIgnoreCase)) score = 130;
                if (score > bestScore) { bestScore = score; bestCat = c; }
            }
            if (bestCat != null && bestScore >= 70)
            {
                var item = bestCat;
                return ("Installing " + item.Name + " (" + item.Category + ", " + item.Type + ") from GoSo Store and opening it in the GoOS frame.", () => InstallAndOpenCatalogItem(item));
            }
            return ("I couldn't find \"" + cleaned + "\" in GoSo Store. Try a simpler name, or open GoSo Store to browse 3000 games and 3000 apps.", null);
        }

        // 2) explicit aliases present in input
        string? aliasTarget = null;
        foreach (var kv in AiAliases.OrderByDescending(k => k.Key.Length))
        {
            if (Regex.IsMatch(low, @"\b" + Regex.Escape(kv.Key) + @"\b")) { aliasTarget = kv.Value; break; }
        }
        if (aliasTarget == "Sign In") return ("Opening Sign In / Sign Up so you can sign in to your GoSo Account.", () => ShowAuthPage("signin"));
        if (aliasTarget == "Sign Up") return ("Opening Sign In / Sign Up so you can create a GoSo Account.", () => ShowAuthPage("signup"));

        // 3) score all launchable targets
        var targets = new List<(string Name, Action Act, bool IsGame)>();
        foreach (var app in AppEntries()) targets.Add((app.Name, app.Act, false));
        foreach (var g in _library) targets.Add((g.Name, () => LaunchGame(g), IsGameItem(g)));
        // classic store games not installed yet
        foreach (var s in StoreCatalog()) if (!_library.Any(x => x.Name == s.Name)) { var it = s; targets.Add((it.Name, () => GetStoreItem(it), true)); }

        (string Name, Action Act, bool IsGame)? best = null; int bestScore2 = 0;
        var inputTokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var t in targets)
        {
            var n = t.Name.ToLowerInvariant();
            int score = 0;
            if (n == cleaned || n == low) score = 120;
            else if (cleaned.Contains(n) && n.Length >= 3) score = 88 + Math.Min(10, n.Length);
            else if (low.Contains(n) && n.Length >= 3) score = 85 + Math.Min(10, n.Length);
            else if (n.Contains(cleaned) && cleaned.Length >= 3) score = 75 + Math.Min(10, cleaned.Length);
            else
            {
                var nameTokens = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int hit = nameTokens.Count(nt => nt.Length >= 2 && inputTokens.Any(it => it == nt || (nt.Length >= 4 && it.StartsWith(nt)) || (nt.Length >= 4 && nt.StartsWith(it) && it.Length >= 3)));
                if (hit > 0 && nameTokens.Length > 0 && hit >= Math.Min(2, nameTokens.Length)) score = 55 + hit * 6 + (hit == nameTokens.Length ? 8 : 0);
            }
            if (score == 0) continue;
            if (aliasTarget != null && t.Name.Equals(aliasTarget, StringComparison.OrdinalIgnoreCase)) score += 100;
            if (wantsPlay && t.IsGame) score += 7;
            if (!wantsPlay && !t.IsGame) score += 2;
            if (score > bestScore2) { bestScore2 = score; best = t; }
        }
        if (best.HasValue && bestScore2 >= (aliasTarget != null ? 60 : 55))
        {
            var b = best.Value;
            return ("Opening " + b.Name + " for you now.", b.Act);
        }
        if (aliasTarget != null)
        {
            // alias pointed to an entry in AppEntries (e.g. "Home", "Pins", "GoSo Store")
            foreach (var app in AppEntries())
                if (app.Name.Equals(aliasTarget, StringComparison.OrdinalIgnoreCase))
                    return ("Opening " + app.Name + ".", app.Act);
        }
        if (low.Contains("update"))
            return ("Opening Software Update to check for the latest GoOS version.", () => ShowSoftwareUpdate());

        var suggestions = targets.Where(t => t.IsGame).Take(3).Select(t => t.Name).Concat(targets.Where(t => !t.IsGame).Take(3).Select(t => t.Name));
        return ("I couldn't match that to an app or game. Try: " + string.Join(", ", suggestions) + ", or say \"open GoSo Store\".", null);
    }

    // ------------------------------------------------------------
    //  Software Update screen + API
    // ------------------------------------------------------------
    private void ShowSoftwareUpdate()
    {
        SetPage("Software Update", "GoOS Software Update - official update manifest via the GoOS Update API");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Current version: GoOS " + GoOsVersion + "  (Windows console app)", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Build: " + RuntimeInformation.ProcessArchitecture + "  -  Channel: " + _settings.UpdateChannel + (_settings.UpdateApiUrl != DefaultUpdateApiUrl ? "  (custom API)" : ""), Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });

        sp.Children.Add(new TextBlock { Text = "Update API URL (returns the software update manifest JSON)", Foreground = Brush("#B4C0F0") });
        _updateApiBox = new TextBox { Text = _settings.UpdateApiUrl, Width = 820, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(_updateApiBox);
        sp.Children.Add(_updateApiBox);

        var chRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        chRow.Children.Add(new TextBlock { Text = "Channel: ", Foreground = Brush("#B4C0F0"), VerticalAlignment = VerticalAlignment.Center });
        foreach (var c0 in SetupChannels)
        {
            var c = c0;
            chRow.Children.Add(ActionButton(c, (_, _) => { _settings.UpdateChannel = c; SaveSettings(); ShowSoftwareUpdate(); }, _settings.UpdateChannel == c ? "#5566F0" : null));
        }
        sp.Children.Add(chRow);

        _updateStatusText = new TextBlock { Text = string.IsNullOrEmpty(_settings.LastUpdateCheck) ? "Not checked yet. Click Check for Updates." : "Last checked: " + _settings.LastUpdateCheck + (_lastUpdateResult != null && _lastUpdateResult.Manifest != null ? "  -  latest v" + _lastUpdateResult.Manifest.Version : ""), Foreground = Brush("#67E8F9"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
        sp.Children.Add(_updateStatusText);

        var row = new WrapPanel();
        row.Children.Add(ActionButton("🔄 Check for Updates", async (_, _) => await CheckForUpdatesAsync(), "#5566F0"));
        row.Children.Add(ActionButton("Save API Settings", (_, _) =>
        {
            if (_updateApiBox != null && !string.IsNullOrWhiteSpace(_updateApiBox.Text)) _settings.UpdateApiUrl = _updateApiBox.Text.Trim();
            SaveSettings();
            MessageBox.Show("Update API settings saved.", "Software Update");
        }));
        row.Children.Add(ActionButton("Open Update Folder", (_, _) => OpenFolder(Path.Combine(_root, "update"))));
        sp.Children.Add(row);

        _updateManifestPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        sp.Children.Add(_updateManifestPanel);

        card.Child = sp;
        ContentPanel.Children.Add(card);

        var info = new Border { Background = Brush("#0C1330"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0, 12, 0, 0), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        info.Child = new TextBlock
        {
            Text = "Software Update API\nGET <Update API URL>?channel=stable|beta|nightly  ->  JSON manifest:\n{ \"version\": \"2.3.0\", \"channel\": \"stable\", \"notes\": \"...\", \"downloadUrl\": \"...\", \"sha256\": \"...\", \"sizeBytes\": 72795712 }\n\nGoOS also reads a local manifest from <USB>\\update\\software-update.json when the online API is unreachable (offline-friendly). The manifest is stored in the repo at api/software-update.json and served by the GoOS website at /api/software-update.json.",
            Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap
        };
        ContentPanel.Children.Add(info);

        if (_lastUpdateResult != null && _lastUpdateResult.Manifest != null)
        {
            RenderUpdateManifest(_lastUpdateResult);
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_updateChecking) return;
        _updateChecking = true;
        try
        {
            if (_updateApiBox != null && !string.IsNullOrWhiteSpace(_updateApiBox.Text)) _settings.UpdateApiUrl = _updateApiBox.Text.Trim();
            SaveSettings();
            if (_updateStatusText != null) _updateStatusText.Text = "Checking for updates...";
            var res = await UpdateService.CheckAsync(_settings.UpdateApiUrl, _root, _settings.UpdateChannel);
            _lastUpdateResult = res;
            _settings.LastUpdateCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (res.Ok && res.Manifest != null) _settings.LastUpdateVersion = res.Manifest.Version;
            SaveSettings();
            if (_updateStatusText != null)
            {
                if (res.Ok && res.Manifest != null)
                {
                    bool newer = UpdateService.CompareVersions(res.Manifest.Version, GoOsVersion) > 0;
                    _updateStatusText.Text = "Last checked: " + _settings.LastUpdateCheck + "  -  " + (newer ? "Update available: v" + res.Manifest.Version : "You're up to date (latest v" + res.Manifest.Version + ")") + "  [" + res.Source + "]";
                }
                else _updateStatusText.Text = "Update check failed: " + res.Message;
            }
            RenderUpdateManifest(res);
        }
        catch (Exception ex) { if (_updateStatusText != null) _updateStatusText.Text = "Update check failed: " + ex.Message; }
        finally { _updateChecking = false; }
    }

    private void RenderUpdateManifest(UpdateCheckResult res)
    {
        if (_updateManifestPanel == null) return;
        _updateManifestPanel.Children.Clear();
        if (!res.Ok || res.Manifest == null)
        {
            _updateManifestPanel.Children.Add(new TextBlock { Text = "No manifest: " + res.Message, Foreground = Brush("#FCA5A5"), TextWrapping = TextWrapping.Wrap });
            return;
        }
        var m = res.Manifest;
        bool newer = UpdateService.CompareVersions(m.Version, GoOsVersion) > 0;
        _updateManifestPanel.Children.Add(new TextBlock { Text = (newer ? "🚀 Update available: v" + m.Version : "✔ You are on the latest version (manifest v" + m.Version + ")"), Foreground = Brush(newer ? "#67E8F9" : "#EEF2FF"), FontSize = 19, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        _updateManifestPanel.Children.Add(new TextBlock { Text = "Channel: " + m.Channel + "   -   Published: " + m.PublishedAt + (m.SizeBytes > 0 ? "   -   Size: " + (m.SizeBytes / 1024 / 1024) + " MB" : ""), Foreground = Brush("#B4C0F0") });
        if (!string.IsNullOrWhiteSpace(m.Notes))
            _updateManifestPanel.Children.Add(new TextBlock { Text = "Release notes:\n" + m.Notes, Foreground = Brush("#DCE4FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) });
        if (!string.IsNullOrWhiteSpace(m.Sha256))
            _updateManifestPanel.Children.Add(new TextBlock { Text = "SHA-256: " + m.Sha256, Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap });
        var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (!string.IsNullOrWhiteSpace(m.DownloadUrl))
        {
            btns.Children.Add(ActionButton("Open Download Page", (_, _) => { try { Process.Start(new ProcessStartInfo(m.DownloadUrl) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); } }, "#5566F0"));
            var ext = "";
            try { ext = Path.GetExtension(new Uri(m.DownloadUrl).AbsolutePath).ToLowerInvariant(); } catch { }
            if (ext == ".exe" || ext == ".zip" || ext == ".msi")
                btns.Children.Add(ActionButton("Download Update", async (_, _) => await DownloadUpdateAsync(m)));
        }
        _updateManifestPanel.Children.Add(btns);
    }

    private async Task DownloadUpdateAsync(UpdateManifest m)
    {
        try
        {
            var dir = Path.Combine(_root, "update");
            Directory.CreateDirectory(dir);
            var ext = "";
            try { ext = Path.GetExtension(new Uri(m.DownloadUrl).AbsolutePath); } catch { ext = ".bin"; }
            var file = Path.Combine(dir, "GoOS-" + m.Version + ext);
            if (_updateStatusText != null) _updateStatusText.Text = "Downloading update v" + m.Version + "...";
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            var bytes = await http.GetByteArrayAsync(m.DownloadUrl);
            File.WriteAllBytes(file, bytes);
            string shaMsg = "";
            if (!string.IsNullOrWhiteSpace(m.Sha256))
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                var hash = Convert.ToHexString(sha.ComputeHash(bytes));
                shaMsg = hash.Equals(m.Sha256, StringComparison.OrdinalIgnoreCase) ? "  SHA-256 verified." : "  WARNING: SHA-256 mismatch!";
            }
            if (_updateStatusText != null) _updateStatusText.Text = "Update downloaded to " + file + shaMsg;
            MessageBox.Show("Update downloaded to:\n" + file + shaMsg + "\n\nClose GoOS and run the downloaded file to update.", "Software Update");
        }
        catch (Exception ex)
        {
            if (_updateStatusText != null) _updateStatusText.Text = "Download failed: " + ex.Message;
        }
    }

    private async void StartupUpdateCheck()
    {
        try
        {
            var res = await UpdateService.CheckAsync(_settings.UpdateApiUrl, _root, _settings.UpdateChannel);
            _lastUpdateResult = res;
            _settings.LastUpdateCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (res.Ok && res.Manifest != null) _settings.LastUpdateVersion = res.Manifest.Version;
            SaveSettings();
        }
        catch { }
    }

    // ------------------------------------------------------------
    //  Data Store
    // ------------------------------------------------------------
    private void ShowDataStore()
    {
        SetPage("Data Store", "GoOS Data Store - local JSON data sets stored on your USB (data\\)");
        var stats = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var ssp = new StackPanel();
        ssp.Children.Add(new TextBlock { Text = "GoOS Data Store", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        ssp.Children.Add(new TextBlock
        {
            Text = "Folder: " + _dataDir + "\nLibrary items: " + _library.Count + "   -   GoSo Accounts: " + _accounts.Count + "   -   Friends: " + _friends.Count + "   -   Chat messages: " + _chat.Count + "   -   GoSo Store installed: " + _library.Count(x => !string.IsNullOrEmpty(x.CatalogId)) + "   -   Catalog: " + GoSoCatalog.GamesCount + " games + " + GoSoCatalog.AppsCount + " apps",
            Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap
        });
        var btns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        btns.Children.Add(ActionButton("Refresh", (_, _) => ShowDataStore(), "#5566F0"));
        btns.Children.Add(ActionButton("Backup Data Store", (_, _) => BackupDataStore(), "#5566F0"));
        btns.Children.Add(ActionButton("Open Data Folder", (_, _) => OpenFolder(_dataDir)));
        btns.Children.Add(ActionButton("Reset Local Data", (_, _) =>
        {
            if (File.Exists(_chatFile)) File.Delete(_chatFile);
            if (File.Exists(_libraryFile)) File.Delete(_libraryFile);
            if (File.Exists(_friendsFile)) File.Delete(_friendsFile);
            if (File.Exists(_storeFile)) File.Delete(_storeFile);
            _friends.Clear(); _chat.Clear(); _library.Clear(); _storeState = new StoreState();
            LoadAll(); EnsureDefaults(); EnsureSettingsDefaults(); ShowDataStore();
            MessageBox.Show("Library, chat, friends and GoSo Store state reset. Accounts and settings kept.", "GoOS Data Store");
        }));
        ssp.Children.Add(btns);
        stats.Child = ssp;
        ContentPanel.Children.Add(stats);

        AddSection("Data sets");
        var files = Directory.Exists(_dataDir) ? Directory.GetFiles(_dataDir, "*.json").OrderBy(f => Path.GetFileName(f)).ToList() : new List<string>();
        foreach (var f0 in files)
        {
            var f = f0;
            var fi = new FileInfo(f);
            string desc = Path.GetFileName(f) switch
            {
                "library.json" => "Installed games and apps (with groups + order)",
                "accounts.json" => "GoSo Accounts (salted SHA-256 password hashes)",
                "account.json" => "Currently signed-in account",
                "friends.json" => "Real friends list",
                "chat.json" => "Text chat history",
                "settings.json" => "Console settings (setup, groups, update API, channel)",
                "store.json" => "GoSo Store installed / wishlist state",
                "ai-history.json" => "AI Assistant conversation history",
                _ => "GoOS data set"
            };
            var row = new Border { Background = Brush("#111A38"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 6), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var name = new TextBlock { Text = "🗄 " + Path.GetFileName(f), Foreground = Brush("#EEF2FF"), FontWeight = FontWeights.SemiBold };
            var detail = new TextBlock { Text = desc + "   -   " + Math.Max(1, fi.Length / 1024) + " KB   -   modified " + fi.LastWriteTime.ToString("MMM d, HH:mm"), Foreground = Brush("#B4C0F0"), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(name, 0); Grid.SetColumn(detail, 1);
            g.Children.Add(name); g.Children.Add(detail);
            row.Child = g;
            ContentPanel.Children.Add(row);
        }
        ContentPanel.Children.Add(new TextBlock
        {
            Text = "Data Store API for developers: apps and games built with the GoOS Dev Kit can read/write their own namespaced data with GoOS.data.get(key) / GoOS.data.set(key, value) (stored locally in the frame). Console-wide data sets are plain JSON files in the data\\ folder shown above.",
            Foreground = Brush("#9AA6D4"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
        });
    }

    private void BackupDataStore()
    {
        try
        {
            var backupDir = Path.Combine(_dataDir, "backups", "backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(backupDir);
            int n = 0;
            foreach (var f in Directory.GetFiles(_dataDir, "*.json"))
            {
                File.Copy(f, Path.Combine(backupDir, Path.GetFileName(f)), true);
                n++;
            }
            MessageBox.Show("Backed up " + n + " data set(s) to:\n" + backupDir, "GoOS Data Store");
        }
        catch (Exception ex) { MessageBox.Show("Backup failed: " + ex.Message, "GoOS Data Store"); }
    }

    // ------------------------------------------------------------
    //  Dev Kit page
    // ------------------------------------------------------------
    private void ShowDevKit()
    {
        SetPage("GoOS Dev Kit", "Build apps and games for GoOS - SDK, templates, manifest schema and packager");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18), MaxWidth = 1040, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "🛠 GoOS Dev Kit", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(new TextBlock
        {
            Text = "Dev Kit folder: " + Path.Combine(_root, "devkits") + "\n\n" +
                   "• devkits/README.md - full guide\n" +
                   "• devkits/goos-sdk.js - JavaScript SDK (data store, theme, open apps, close frame)\n" +
                   "• devkits/manifest.schema.json - package manifest format\n" +
                   "• devkits/templates/app + templates/game - starter HTML5 packages\n" +
                   "• devkits/cli/goos-dev.mjs - scaffold and validate packages\n\n" +
                   "A GoOS app/game package is a folder with manifest.json + index.html. HTML apps and games run inside the GoOS frame (WebView2 Chromium).",
            Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap
        });
        var row1 = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        row1.Children.Add(ActionButton("Open Dev Kit Folder", (_, _) => OpenFolder(Path.Combine(_root, "devkits")), "#5566F0"));
        row1.Children.Add(ActionButton("Open Dev Kit README", (_, _) => OpenTextFile(Path.Combine(_root, "devkits", "README.md"))));
        row1.Children.Add(ActionButton("Install Dev Package (manifest.json)", (_, _) => InstallDevPackage(), "#7C3AED"));
        sp.Children.Add(row1);
        var row2 = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        row2.Children.Add(ActionButton("Create App From Template", (_, _) => CreateDevTemplate(false)));
        row2.Children.Add(ActionButton("Create Game From Template", (_, _) => CreateDevTemplate(true)));
        row2.Children.Add(ActionButton("Open Games Folder", (_, _) => OpenFolder(Path.Combine(_root, "games"))));
        sp.Children.Add(row2);
        card.Child = sp;
        ContentPanel.Children.Add(card);

        AddSection("Installed Dev Kit packages");
        var devItems = _library.Where(x => x.Kind.StartsWith("Dev Kit", StringComparison.OrdinalIgnoreCase)).ToList();
        if (devItems.Count == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "No Dev Kit packages installed yet. Use \"Install Dev Package\" and pick a folder containing manifest.json.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(4, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        foreach (var g in devItems)
        {
            var gg = g;
            var row = new WrapPanel();
            row.Children.Add(ActionButton("▶ " + gg.Name, (_, _) => LaunchGame(gg), "#5566F0"));
            row.Children.Add(ActionButton("Remove", (_, _) => { _library.Remove(gg); SaveJson(_libraryFile, _library); ShowDevKit(); }));
            ContentPanel.Children.Add(row);
        }
    }

    private void OpenTextFile(string path)
    {
        if (!File.Exists(path)) { MessageBox.Show("File not found: " + path, "GoOS"); return; }
        try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void InstallDevPackage()
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select a GoOS dev package folder (contains manifest.json)" };
            if (dlg.ShowDialog() != true) return;
            var dir = dlg.FolderName;
            var manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath)) { MessageBox.Show("No manifest.json found in that folder.", "GoOS Dev Kit"); return; }
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            string Get(string name, string fallback = "")
            {
                foreach (var p in root.EnumerateObject())
                    if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? fallback : p.Value.ToString();
                return fallback;
            }
            var name = Get("name", Path.GetFileName(dir));
            var type = Get("type", "app").ToLowerInvariant();
            var entry = Get("entry", "index.html");
            var icon = Get("icon", type == "game" ? "🎮" : "🧩");
            var description = Get("description", "Dev Kit package");
            var devId = Get("id", Path.GetFileName(dir));
            var entryPath = Path.Combine(dir, entry.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(entryPath)) { MessageBox.Show("Entry file not found: " + entryPath, "GoOS Dev Kit"); return; }
            var existing = _library.FirstOrDefault(x => x.Kind.StartsWith("Dev Kit", StringComparison.OrdinalIgnoreCase) && x.Path.Equals(entryPath, StringComparison.OrdinalIgnoreCase));
            if (existing != null) { existing.Name = name; existing.Description = description; existing.Icon = icon; }
            else
            {
                var group = type == "game" ? "Games" : "Apps";
                _library.Add(new GameItem
                {
                    Name = name, Path = entryPath, Kind = type == "game" ? "Dev Kit Game" : "Dev Kit App",
                    Description = description, Group = group, Icon = icon, CatalogId = "",
                    Order = (_library.Count == 0 ? 0 : _library.Max(x => x.Order)) + 1
                });
                if (!_settings.Groups.Any(g => g.Equals(group, StringComparison.OrdinalIgnoreCase))) _settings.Groups.Add(group);
            }
            SaveJson(_libraryFile, _library);
            SaveSettings();
            MessageBox.Show("Installed Dev Kit package \"" + name + "\" (" + type + "). Find it in Library and " + (type == "game" ? "Games" : "Apps") + ".", "GoOS Dev Kit");
            ShowDevKit();
        }
        catch (Exception ex) { MessageBox.Show("Could not install dev package: " + ex.Message, "GoOS Dev Kit"); }
    }

    private void CreateDevTemplate(bool game)
    {
        try
        {
            var templateDir = Path.Combine(_root, "devkits", "templates", game ? "game" : "app");
            if (!Directory.Exists(templateDir)) { MessageBox.Show("Template not found: " + templateDir, "GoOS Dev Kit"); return; }
            var baseName = game ? "my-goos-game" : "my-goos-app";
            var dest = Path.Combine(_root, "devkits", "projects", baseName + "-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.GetFiles(templateDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(templateDir, f);
                var target = Path.Combine(dest, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(f, target, true);
            }
            var manifest = Path.Combine(dest, "manifest.json");
            if (File.Exists(manifest))
            {
                var txt = File.ReadAllText(manifest).Replace("My GoOS App", game ? "My GoOS Game" : "My GoOS App").Replace("My GoOS Game", game ? "My GoOS Game" : "My GoOS App");
                File.WriteAllText(manifest, txt);
            }
            MessageBox.Show("Created project at:\n" + dest + "\n\nEdit manifest.json and index.html, then use Install Dev Package.", "GoOS Dev Kit");
            OpenFolder(dest);
        }
        catch (Exception ex) { MessageBox.Show("Could not create project: " + ex.Message, "GoOS Dev Kit"); }
    }

    // ------------------------------------------------------------
    //  Library: grouping + drag & drop sorting + organizer
    // ------------------------------------------------------------
    private void ShowLibraryGrouped()
    {
        SetPage("Library", "Your games and apps - grouped, drag tiles to reorder, use Organize for touch/controller");
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(ActionButton("Add Game/App", (_, _) => AddGame(), "#5566F0"));
        row.Children.Add(ActionButton("Scan USB for Games", (_, _) => ScanGames()));
        row.Children.Add(ActionButton("Open Games Folder", (_, _) => OpenFolder(Path.Combine(_root, "games"))));
        row.Children.Add(ActionButton("Organize (buttons)", (_, _) => ShowOrganizeLibrary(), "#7C3AED"));
        ContentPanel.Children.Add(row);

        var newGroupRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        newGroupRow.Children.Add(new TextBlock { Text = "New group: ", Foreground = Brush("#B4C0F0"), VerticalAlignment = VerticalAlignment.Center });
        var groupBox = new TextBox { Width = 200, Height = 36, Margin = new Thickness(4, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        WireTextBox(groupBox);
        newGroupRow.Children.Add(groupBox);
        newGroupRow.Children.Add(ActionButton("Add Group", (_, _) =>
        {
            var name = groupBox.Text.Trim();
            if (name.Length == 0) return;
            if (!_settings.Groups.Any(g => g.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                _settings.Groups.Add(name);
                SaveSettings();
            }
            ShowLibraryGrouped();
        }, "#5566F0"));
        newGroupRow.Children.Add(new TextBlock { Text = "  Drag tiles with the mouse to reorder, or drop a tile onto another group header to move it.", Foreground = Brush("#9AA6D4"), VerticalAlignment = VerticalAlignment.Center });
        ContentPanel.Children.Add(newGroupRow);

        var allGroups = new List<string>(_settings.Groups);
        foreach (var g in _library.Select(GroupOf).Distinct())
            if (!allGroups.Any(x => x.Equals(g, StringComparison.OrdinalIgnoreCase))) allGroups.Add(g);

        int shown = 0;
        foreach (var grp in allGroups)
        {
            var items = _library.Where(x => GroupOf(x).Equals(grp, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Order).ThenBy(x => x.Name).ToList();
            if (items.Count == 0) continue;
            shown++;

            var header = new Border
            {
                Background = Brush("#16204A"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 4, 0, 8),
                AllowDrop = true, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 420
            };
            var hsp = new StackPanel { Orientation = Orientation.Horizontal };
            hsp.Children.Add(new TextBlock { Text = "📁 " + grp, Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.SemiBold });
            hsp.Children.Add(new TextBlock { Text = "  " + items.Count + " item" + (items.Count == 1 ? "" : "s"), Foreground = Brush("#9AA6D4"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            header.Child = hsp;
            var grpName = grp;
            header.DragOver += (_, e) => { if (e.Data.GetDataPresent("GoOS.GameItem")) { e.Effects = DragDropEffects.Move; header.BorderBrush = Brushes.White; header.BorderThickness = new Thickness(2); } e.Handled = true; };
            header.DragLeave += (_, _) => { header.BorderBrush = null; header.BorderThickness = new Thickness(0); };
            header.Drop += (_, e) =>
            {
                header.BorderBrush = null; header.BorderThickness = new Thickness(0);
                if (e.Data.GetData("GoOS.GameItem") is not GameItem src) return;
                src.Group = grpName;
                src.Order = (_library.Where(x => GroupOf(x).Equals(grpName, StringComparison.OrdinalIgnoreCase)).Select(x => x.Order).DefaultIfEmpty(0).Max()) + 1;
                NormalizeLibraryOrder();
                Dispatcher.BeginInvoke(new Action(ShowLibraryGrouped), DispatcherPriority.Background);
                e.Handled = true;
            };
            ContentPanel.Children.Add(header);

            var grid = TileGrid();
            foreach (var item in items) grid.Children.Add(LibraryTile(item));
            ContentPanel.Children.Add(grid);
        }
        if (shown == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "Library is empty. Add a game/app or install something from GoSo Store.", Foreground = Brush("#B4C0F0"), FontSize = 16, Margin = new Thickness(4, 8, 0, 0) });
    }

    private Border LibraryTile(GameItem g)
    {
        var icon = string.IsNullOrEmpty(g.Icon) ? (IsGameItem(g) ? "🎮" : "🧩") : g.Icon;
        var subtitle = g.Kind + (string.IsNullOrWhiteSpace(g.Description) ? "" : " - " + g.Description);
        if (subtitle.Length > 58) subtitle = subtitle.Substring(0, 55) + "...";
        var border = Tile(g.Name, subtitle, "#5566F0", () =>
        {
            if (_suppressTileClick) return;
            try { LaunchGame(g); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }, 300, 160, icon, 21);

        border.AllowDrop = true;
        border.ToolTip = "Click to play. Drag with the mouse to reorder; drop on a group header to move it.";
        Point start = new Point(); bool down = false;
        border.PreviewMouseLeftButtonDown += (_, e) => { start = e.GetPosition(null); down = true; _suppressTileClick = false; };
        border.PreviewMouseMove += (_, e) =>
        {
            if (!down || e.LeftButton != MouseButtonState.Pressed) return;
            var d = e.GetPosition(null) - start;
            if (Math.Abs(d.X) < 10 && Math.Abs(d.Y) < 10) return;
            down = false;
            _suppressTileClick = true;
            try { DragDrop.DoDragDrop(border, new DataObject("GoOS.GameItem", g), DragDropEffects.Move); } catch { }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            t.Tick += (_, _) => { t.Stop(); _suppressTileClick = false; };
            t.Start();
        };
        border.PreviewMouseLeftButtonUp += (_, _) => { down = false; };
        border.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent("GoOS.GameItem")) { e.Effects = DragDropEffects.Move; border.BorderBrush = Brushes.White; border.BorderThickness = new Thickness(3); }
            e.Handled = true;
        };
        border.DragLeave += (_, _) => { if (border.IsKeyboardFocused) border.BorderBrush = Brushes.White; else border.BorderBrush = Brushes.Transparent; };
        border.Drop += (_, e) =>
        {
            border.BorderBrush = border.IsKeyboardFocused ? Brushes.White : Brushes.Transparent;
            if (e.Data.GetData("GoOS.GameItem") is not GameItem src || ReferenceEquals(src, g)) return;
            var targetGroup = GroupOf(g);
            src.Group = targetGroup;
            var list = _library.Where(x => GroupOf(x).Equals(targetGroup, StringComparison.OrdinalIgnoreCase) && !ReferenceEquals(x, src))
                               .OrderBy(x => x.Order).ThenBy(x => x.Name).ToList();
            int idx = list.IndexOf(g);
            if (idx < 0) idx = list.Count;
            list.Insert(idx, src);
            for (int i = 0; i < list.Count; i++) list[i].Order = i + 1;
            SaveJson(_libraryFile, _library);
            Dispatcher.BeginInvoke(new Action(ShowLibraryGrouped), DispatcherPriority.Background);
            e.Handled = true;
        };
        return border;
    }

    private void ShowOrganizeLibrary()
    {
        SetPage("Organize Library", "Move items up/down and change groups with buttons - works with keyboard, controller, touch and mouse");
        var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        top.Children.Add(ActionButton("⬅ Back to Library", (_, _) => ShowLibraryGrouped(), "#5566F0"));
        top.Children.Add(ActionButton("Open GoSo Store", (_, _) => ShowGoSoStore()));
        ContentPanel.Children.Add(top);

        var groups = new List<string>(_settings.Groups);
        foreach (var g in _library.Select(GroupOf).Distinct())
            if (!groups.Any(x => x.Equals(g, StringComparison.OrdinalIgnoreCase))) groups.Add(g);

        foreach (var grp0 in groups)
        {
            var grp = grp0;
            var items = _library.Where(x => GroupOf(x).Equals(grp, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Order).ThenBy(x => x.Name).ToList();
            if (items.Count == 0) continue;
            AddSection("📁 " + grp + " (" + items.Count + ")");
            for (int i = 0; i < items.Count; i++)
            {
                var g = items[i];
                int index = i;
                var row = new Border { Background = Brush("#111A38"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6), MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = (string.IsNullOrEmpty(g.Icon) ? "🎮" : g.Icon) + "  " + g.Name + "   (" + g.Kind + ")", Foreground = Brush("#EEF2FF"), FontSize = 17, FontWeight = FontWeights.SemiBold });
                var btns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                btns.Children.Add(ActionButton("◀ Up", (_, _) =>
                {
                    var ordered = _library.Where(x => GroupOf(x).Equals(grp, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Order).ThenBy(x => x.Name).ToList();
                    int idx = ordered.IndexOf(g);
                    if (idx > 0)
                    {
                        (ordered[idx - 1].Order, ordered[idx].Order) = (ordered[idx].Order, ordered[idx - 1].Order);
                        if (ordered[idx - 1].Order == ordered[idx].Order) { for (int k = 0; k < ordered.Count; k++) ordered[k].Order = k + 1; (ordered[idx - 1].Order, ordered[idx].Order) = (idx, idx + 1); }
                        SaveJson(_libraryFile, _library);
                    }
                    ShowOrganizeLibrary();
                }, index > 0 ? "#5566F0" : null));
                btns.Children.Add(ActionButton("Down ▶", (_, _) =>
                {
                    var ordered = _library.Where(x => GroupOf(x).Equals(grp, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Order).ThenBy(x => x.Name).ToList();
                    int idx = ordered.IndexOf(g);
                    if (idx >= 0 && idx < ordered.Count - 1)
                    {
                        (ordered[idx + 1].Order, ordered[idx].Order) = (ordered[idx].Order, ordered[idx + 1].Order);
                        if (ordered[idx + 1].Order == ordered[idx].Order) { for (int k = 0; k < ordered.Count; k++) ordered[k].Order = k + 1; (ordered[idx + 1].Order, ordered[idx].Order) = (idx + 2, idx + 1); }
                        SaveJson(_libraryFile, _library);
                    }
                    ShowOrganizeLibrary();
                }, index < items.Count - 1 ? "#5566F0" : null));
                btns.Children.Add(ActionButton("Change Group \u27f3", (_, _) =>
                {
                    var current = GroupOf(g);
                    int ci = groups.FindIndex(x => x.Equals(current, StringComparison.OrdinalIgnoreCase));
                    var next = groups.Count > 0 ? groups[(ci + 1) % groups.Count] : "Apps";
                    g.Group = next;
                    g.Order = (_library.Where(x => GroupOf(x).Equals(next, StringComparison.OrdinalIgnoreCase) && !ReferenceEquals(x, g)).Select(x => x.Order).DefaultIfEmpty(0).Max()) + 1;
                    SaveJson(_libraryFile, _library);
                    ShowOrganizeLibrary();
                }));
                btns.Children.Add(ActionButton("▶ Play", (_, _) => LaunchGame(g), "#7C3AED"));
                sp.Children.Add(btns);
                row.Child = sp;
                ContentPanel.Children.Add(row);
                _ = index;
            }
        }
        if (_library.Count == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "Library is empty.", Foreground = Brush("#B4C0F0"), FontSize = 16 });
    }
}

public class AiMessage
{
    public string Role { get; set; } = "";
    public string Text { get; set; } = "";
}
