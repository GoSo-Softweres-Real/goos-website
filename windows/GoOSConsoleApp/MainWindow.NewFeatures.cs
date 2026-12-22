using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    private string _oskMode = "abc"; // abc | emoji | gif

    // ===================== rotation / orientation =====================
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);
    private DispatcherTimer? _orientationTimer;
    private bool _portraitMode;
    private string _cursorStyle = "GoOS";

    private void InitOrientationWatch()
    {
        try
        {
            SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(new Action(ApplyOrientationLayout));
            _orientationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _orientationTimer.Tick += (_, _) => { if (_extras.AutoRotate) ApplyOrientationLayout(); UpdatePowerStatus(); };
            _orientationTimer.Start();
        }
        catch { }
        ApplyOrientationLayout();
        UpdatePowerStatus();
    }

    private void ApplyOrientationLayout()
    {
        try
        {
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            bool portrait = sh > sw + 40;
            if (_extras.AutoRotate) _portraitMode = portrait;
            else _portraitMode = _extras.Rotation == 90 || _extras.Rotation == 270;

            if (_portraitMode)
            {
                RootGrid.Width = 900;
                RootGrid.Height = 1600;
                PageGlass.Width = 820;
                Taskbar.Width = 760;
                Taskbar.Margin = new Thickness(0, 0, 0, 18);
                Canvas.SetLeft(DesktopIconsPanel, 24);
                Canvas.SetTop(DesktopIconsPanel, 120);
                PageGlass.Margin = new Thickness(0, 10, 0, 96);
            }
            else
            {
                RootGrid.Width = 1600;
                RootGrid.Height = 900;
                PageGlass.Width = _currentPage == "Home" ? 980 : 1240;
                Taskbar.Width = 820;
                Taskbar.Margin = new Thickness(0, 0, 0, 12);
                Canvas.SetLeft(DesktopIconsPanel, 26);
                Canvas.SetTop(DesktopIconsPanel, 96);
                PageGlass.Margin = new Thickness(0, 0, 0, 88);
            }
            // keep taskbar visible and within bounds
            Taskbar.HorizontalAlignment = HorizontalAlignment.Center;
            Taskbar.VerticalAlignment = VerticalAlignment.Bottom;
        }
        catch { }
    }

    // ===================== power / charger / USB =====================
    private SystemPowerStatus _lastPower;
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SystemPowerStatus s);

    private void UpdatePowerStatus()
    {
        try
        {
            if (!GetSystemPowerStatus(out var s)) return;
            _lastPower = s;
            bool onAc = s.ACLineStatus == 1;
            bool charging = onAc && s.BatteryLifePercent < 100;
            bool hasBattery = s.BatteryFlag != 128 && s.BatteryFlag != 255;
            string txt;
            if (!hasBattery) txt = onAc ? "AC" : "—";
            else
            {
                int pct = Math.Clamp((int)s.BatteryLifePercent, 0, 100);
                txt = pct + "%";
                if (BatteryFill != null)
                {
                    BatteryFill.Width = Math.Max(0, Math.Min(15, 15.0 * pct / 100.0));
                    BatteryFill.Background = Brush(charging ? "#2563EB" : pct > 50 ? "#16A34A" : pct > 20 ? "#D97706" : "#DC2626");
                }
                if (BatteryText != null) BatteryText.Text = txt;
                if (TrayBatteryButton != null)
                {
                    var baseTip = TrayBatteryButton.ToolTip?.ToString() ?? "";
                    var powerTip = "Device power: " + (charging ? "Charging" : onAc ? "Plugged in" : "On battery") + " " + pct + "%";
                    if (!baseTip.Contains("Device power:")) TrayBatteryButton.ToolTip = baseTip + "\n" + powerTip;
                }
            }
            // charger notification suppressed after first
        }
        catch { }
    }

    // ===================== custom cursor =====================
    private void ApplyCursorStyle(string? name = null)
    {
        try
        {
            _cursorStyle = name ?? _extras.CursorStyle ?? "GoOS";
            _extras.CursorStyle = _cursorStyle;
            SaveExtras();
            Cursor = _cursorStyle switch
            {
                "Windows" => Cursors.Arrow,
                "Crosshair" => Cursors.Cross,
                "Hand" => Cursors.Hand,
                "Pen" => Cursors.Pen,
                "Gaming" => Cursors.UpArrow,
                _ => CreateGoOsCursor()
            };
        }
        catch { Cursor = Cursors.Arrow; }
    }

    private static Cursor CreateGoOsCursor()
    {
        try
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var pen = new Pen(new SolidColorBrush(Color.FromRgb(255,255,255)), 1.5);
                pen.Freeze();
                var fill = new LinearGradientBrush(Color.FromRgb(56,189,248), Color.FromRgb(124,58,237), 45);
                fill.Freeze();
                var geo = Geometry.Parse("M 2,2 L 2,22 L 8,16 L 13,26 L 17,24 L 12,14 L 20,14 Z");
                dc.DrawGeometry(fill, pen, geo);
            }
            var rtb = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            png.Save(ms);
            // Build .cur
            var pngBytes = ms.ToArray();
            using var cur = new MemoryStream();
            using var bw = new BinaryWriter(cur);
            bw.Write((short)0); bw.Write((short)2); bw.Write((short)1);
            bw.Write((byte)32); bw.Write((byte)32); bw.Write((byte)0); bw.Write((byte)0);
            bw.Write((short)2); bw.Write((short)2); // hotspot
            bw.Write(pngBytes.Length);
            bw.Write(22); // offset
            bw.Write(pngBytes);
            cur.Position = 0;
            return new Cursor(cur, true);
        }
        catch { return Cursors.Arrow; }
    }

    // ===================== Pen overlay =====================
    private void TogglePen()
    {
        try
        {
            if (PenOverlay == null) return;
            if (PenOverlay.Visibility == Visibility.Visible) { PenOverlay.Visibility = Visibility.Collapsed; return; }
            PenOverlay.Visibility = Visibility.Visible;
            if (PenCanvas != null) PenCanvas.EditingMode = InkCanvasEditingMode.Ink;
        }
        catch { }
    }
    private void PenClose_Click(object sender, RoutedEventArgs e) { if (PenOverlay != null) PenOverlay.Visibility = Visibility.Collapsed; }
    private void PenClear_Click(object sender, RoutedEventArgs e) { try { PenCanvas?.Strokes.Clear(); } catch { } }
    private void PenMode_Click(object sender, RoutedEventArgs e)
    {
        if (PenCanvas == null) return;
        var tag = (sender as FrameworkElement)?.Tag?.ToString() ?? "ink";
        PenCanvas.EditingMode = tag switch { "erase" => InkCanvasEditingMode.EraseByStroke, "select" => InkCanvasEditingMode.Select, "highlighter" => InkCanvasEditingMode.Ink, _ => InkCanvasEditingMode.Ink };
        if (tag == "highlighter") PenCanvas.DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.Yellow, Height = 18, Width = 10, IsHighlighter = true, IgnorePressure = false, FitToCurve = true };
        else if (tag == "ink") PenCanvas.DefaultDrawingAttributes = new DrawingAttributes { Color = Color.FromRgb(56,189,248), Height = 3, Width = 3, IgnorePressure = false, FitToCurve = true };
    }

    // ===================== Game Bar =====================
    private void ToggleGameBar()
    {
        try
        {
            if (GameBarOverlay == null) return;
            GameBarOverlay.Visibility = GameBarOverlay.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (GameBarOverlay.Visibility == Visibility.Visible) RefreshGameBar();
        }
        catch { }
    }
    private void GameBarClose_Click(object sender, RoutedEventArgs e) { if (GameBarOverlay != null) GameBarOverlay.Visibility = Visibility.Collapsed; }
    private void GameBarGamingMode_Click(object sender, RoutedEventArgs e) { if (GameBarOverlay != null) GameBarOverlay.Visibility = Visibility.Collapsed; ShowGamingMode(); }
    private void GameBarMusic_Click(object sender, RoutedEventArgs e) { if (GameBarOverlay != null) GameBarOverlay.Visibility = Visibility.Collapsed; ShowMusic(); }
    private void GameBarTaskMgr_Click(object sender, RoutedEventArgs e) { if (GameBarOverlay != null) GameBarOverlay.Visibility = Visibility.Collapsed; ShowTaskManager(); }
    private void GameBarScreenshot_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = System.IO.Path.Combine(_root, "captures"); Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "GoOS-capture-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            var rtb = new RenderTargetBitmap((int)RootGrid.ActualWidth, (int)RootGrid.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(RootGrid);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
            Notify("Game Bar", "Screenshot saved: " + System.IO.Path.GetFileName(path), "📸", GoSound.Notify);
        }
        catch (Exception ex) { Notify("Game Bar", "Screenshot failed: " + ex.Message, "⚠", GoSound.Error); }
    }
    private void RefreshGameBar()
    {
        try
        {
            if (GameBarClockText != null) GameBarClockText.Text = DateTime.Now.ToString("h:mm tt");
            if (GameBarPerfText != null)
            {
                var proc = Process.GetCurrentProcess();
                var memMb = proc.WorkingSet64 / 1024 / 1024;
                GameBarPerfText.Text = "GoOS RAM: " + memMb + " MB  •  CPU cores: " + Environment.ProcessorCount;
            }
            if (GameBarPowerText != null)
            {
                if (GetSystemPowerStatus(out var s))
                {
                    bool onAc = s.ACLineStatus == 1;
                    bool hasBattery = s.BatteryFlag != 128 && s.BatteryFlag != 255;
                    int pct = Math.Clamp((int)s.BatteryLifePercent, 0, 100);
                    GameBarPowerText.Text = !hasBattery ? (onAc ? "Plugged in (AC)" : "Power: unknown") : (onAc ? (pct < 100 ? "Charging " : "Plugged in ") : "On battery ") + pct + "%";
                }
            }
        }
        catch { }
    }

    // ===================== music player =====================
    private readonly System.Windows.Media.MediaPlayer _musicPlayer = new();
    private readonly List<string> _musicFiles = new();
    private int _musicIndex = -1;
    private bool _musicPlaying;
    private string _musicStatus = "No track loaded.";

    private void MusicAddFolder()
    {
        try
        {
            var dlg = new OpenFileDialog { Title = "Add music files", Filter = "Audio|*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac|All files|*.*", Multiselect = true };
            if (dlg.ShowDialog() == true)
            {
                foreach (var f in dlg.FileNames) if (!_musicFiles.Contains(f, StringComparer.OrdinalIgnoreCase)) _musicFiles.Add(f);
                if (_musicIndex < 0 && _musicFiles.Count > 0) _musicIndex = 0;
                _musicStatus = _musicFiles.Count + " track(s) in playlist.";
                ShowMusic();
            }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS Music"); }
    }
    private void MusicPlayPause()
    {
        try
        {
            if (_musicFiles.Count == 0) { MusicAddFolder(); return; }
            if (_musicIndex < 0) _musicIndex = 0;
            if (_musicPlaying) { _musicPlayer.Pause(); _musicPlaying = false; _musicStatus = "Paused: " + System.IO.Path.GetFileName(_musicFiles[_musicIndex]); }
            else
            {
                if (_musicPlayer.Source == null || !(_musicPlayer.Source?.LocalPath ?? "").Equals(_musicFiles[_musicIndex], StringComparison.OrdinalIgnoreCase))
                    _musicPlayer.Open(new Uri(_musicFiles[_musicIndex]));
                _musicPlayer.Play(); _musicPlaying = true; _musicStatus = "Playing: " + System.IO.Path.GetFileName(_musicFiles[_musicIndex]);
            }
            ShowMusic();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "GoOS Music"); }
    }
    private void MusicNext() { if (_musicFiles.Count == 0) return; _musicIndex = (_musicIndex + 1) % _musicFiles.Count; _musicPlayer.Open(new Uri(_musicFiles[_musicIndex])); _musicPlayer.Play(); _musicPlaying = true; _musicStatus = "Playing: " + System.IO.Path.GetFileName(_musicFiles[_musicIndex]); ShowMusic(); }
    private void MusicPrev() { if (_musicFiles.Count == 0) return; _musicIndex = (_musicIndex - 1 + _musicFiles.Count) % _musicFiles.Count; _musicPlayer.Open(new Uri(_musicFiles[_musicIndex])); _musicPlayer.Play(); _musicPlaying = true; _musicStatus = "Playing: " + System.IO.Path.GetFileName(_musicFiles[_musicIndex]); ShowMusic(); }
    private void MusicStop() { try { _musicPlayer.Stop(); _musicPlaying = false; _musicStatus = "Stopped."; ShowMusic(); } catch { } }

    // ===================== GamingGo subscription / family =====================
    private string GamingGoPlanName() => string.IsNullOrWhiteSpace(_extras.GamingGoPlan) ? "Free" : _extras.GamingGoPlan;

    private void ShowGamingGo()
    {
        SetPage("GamingGo Subscription", "GamingGo plans: Core, Plus, Ultimate and Family");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18), MaxWidth = 1080, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Current plan: " + GamingGoPlanName(), Foreground = Brush("#67E8F9"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "Choose a GamingGo plan for GoOS. Purchases use the existing GoSo Pay / Stripe test flow where configured.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var plans = new WrapPanel();
        void AddPlan(string name, string price, string desc, string color)
        {
            var p = new Border { Width = 240, Background = Brush("#0E1630"), BorderBrush = Brush(color), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 10, 10) };
            var ps = new StackPanel();
            ps.Children.Add(new TextBlock { Text = name, Foreground = Brush("#FFFFFF"), FontSize = 22, FontWeight = FontWeights.Bold });
            ps.Children.Add(new TextBlock { Text = price, Foreground = Brush(color), FontSize = 16, Margin = new Thickness(0, 2, 0, 8) });
            ps.Children.Add(new TextBlock { Text = desc, Foreground = Brush("#D7E2FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            var btn = ActionButton(_extras.GamingGoPlan == name ? "Current plan" : "Select " + name, (_, _) => { _extras.GamingGoPlan = name; SaveExtras(); Notify("GamingGo", name + " plan selected.", "🎮", GoSound.Notify); ShowGamingGo(); }, color);
            ps.Children.Add(btn);
            p.Child = ps; plans.Children.Add(p);
        }
        AddPlan("Core", "$4.99/mo", "Online features, cloud saves sync, basic Game Bar perks.", "#60A5FA");
        AddPlan("Plus", "$9.99/mo", "Core + GamingGo catalog perks, boosts, premium themes.", "#A78BFA");
        AddPlan("Ultimate", "$14.99/mo", "Plus + top perks, family sharing options, early features.", "#F59E0B");
        AddPlan("Family", "$19.99/mo", "Up to 5 family members, family settings, shared GamingGo perks.", "#34D399");
        sp.Children.Add(plans);
        sp.Children.Add(ActionButton("Open Family Settings", (_, _) => ShowFamilySettings(), "#34D399"));
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowFamilySettings()
    {
        SetPage("Family Settings", "Manage family members and GamingGo Family controls");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GamingGo plan: " + GamingGoPlanName(), Foreground = Brush("#67E8F9"), FontSize = 16, Margin = new Thickness(0,0,0,8) });
        sp.Children.Add(new TextBlock { Text = "Family members (local profiles on this GoOS):", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8) });
        var list = new StackPanel();
        void RenderMembers()
        {
            list.Children.Clear();
            var members = _extras.FamilyMembers ?? new List<string>();
            if (members.Count == 0) list.Children.Add(new TextBlock { Text = "No family members added yet.", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0,0,0,8) });
            foreach (var m in members.ToList())
            {
                var row = new DockPanel { Margin = new Thickness(0,0,0,6) };
                var rem = new Button { Content = "Remove", Tag = m, Margin = new Thickness(8,0,0,0) };
                rem.Click += (_,_) => { _extras.FamilyMembers.Remove(m); SaveExtras(); RenderMembers(); };
                DockPanel.SetDock(rem, Dock.Right);
                row.Children.Add(rem);
                row.Children.Add(new TextBlock { Text = "👤 " + m, Foreground = Brush("#EEF2FF"), VerticalAlignment = VerticalAlignment.Center });
                list.Children.Add(row);
            }
        }
        RenderMembers();
        sp.Children.Add(list);
        var nameBox = new TextBox { Height = 36, Width = 280, Margin = new Thickness(0,8,8,0), HorizontalAlignment = HorizontalAlignment.Left };
        WireTextBox(nameBox);
        var addRow = new WrapPanel();
        addRow.Children.Add(nameBox);
        addRow.Children.Add(ActionButton("Add family member", (_,_) => { var n=(nameBox.Text??"").Trim(); if(n.Length==0) return; _extras.FamilyMembers ??= new List<string>(); if(!_extras.FamilyMembers.Contains(n, StringComparer.OrdinalIgnoreCase)) _extras.FamilyMembers.Add(n); SaveExtras(); nameBox.Text=""; RenderMembers(); }, "#34D399"));
        sp.Children.Add(addRow);
        sp.Children.Add(new TextBlock { Text = "Family controls", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,16,0,8) });
        var kid = new CheckBox { Content = "Kid-safe mode (hide web/store purchases prompts in this profile)", IsChecked = _extras.FamilyKidSafe, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,0,0,6) };
        kid.Checked += (_,_) => { _extras.FamilyKidSafe = true; SaveExtras(); };
        kid.Unchecked += (_,_) => { _extras.FamilyKidSafe = false; SaveExtras(); };
        sp.Children.Add(kid);
        var buy = new CheckBox { Content = "Require PIN/password before purchases", IsChecked = _extras.FamilyRequirePinForPurchases, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,0,0,6) };
        buy.Checked += (_,_) => { _extras.FamilyRequirePinForPurchases = true; SaveExtras(); };
        buy.Unchecked += (_,_) => { _extras.FamilyRequirePinForPurchases = false; SaveExtras(); };
        sp.Children.Add(buy);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    // ===================== Switch OS =====================
    private void ShowSwitchOs()
    {
        SetPage("Switch OS", "Switch OS options: Windows 11, Linux (GoOS Linux), or GoOS Console");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Switch OS / Boot options", Foreground = Brush("#FFFFFF"), FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0,0,0,8) });
        sp.Children.Add(new TextBlock { Text = "This GoOS package runs on Windows. The GoOS ISO also includes a Switch-OS menu and folders for adding a Windows 11 installer and a Linux/GoOS-Linux ISO for dual-boot setup on supported PCs.", Foreground = Brush("#D7E2FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) });
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Open Windows 11 Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); } catch { } }, "#2563EB"));
        row.Children.Add(ActionButton("Open Windows 11 Recovery/Boot", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:recovery") { UseShellExecute = true }); } catch { } }, "#2563EB"));
        row.Children.Add(ActionButton("Open GoOS Linux Folder", (_,_) => { try { var p = System.IO.Path.Combine(_root, "os-linux"); Directory.CreateDirectory(p); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + p + "\"") { UseShellExecute = true }); } catch { } }, "#16A34A"));
        row.Children.Add(ActionButton("Open Switch-OS Menu", (_,_) => { try { var p = System.IO.Path.Combine(_root, "Switch-OS.html"); if(File.Exists(p)) Process.Start(new ProcessStartInfo(p){UseShellExecute=true}); else MessageBox.Show("Switch-OS.html is included in the GoOS ISO/root package.","GoOS"); } catch { } }, "#7C3AED"));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock { Text = "How to use with the ISO", Foreground = Brush("#EEF2FF"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,16,0,6) });
        sp.Children.Add(new TextBlock { Text = "• Windows 11: place your official Windows 11 installer/ISO in the iso/windows folder or use Windows settings.\n• Linux: place a Linux ISO (Ubuntu/Fedora/Arch/GoOS Linux) in iso/linux.\n• GoOS Console: run GoOS.exe from the ISO/USB on Windows.\n• Real dual-boot requires rebooting into installer/boot media; GoOS provides the menu and files for setup.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void GameBarToggle_Click(object sender, RoutedEventArgs e) => ToggleGameBar();
    private void PenToggle_Click(object sender, RoutedEventArgs e) => TogglePen();

    // ===================== Account switching =====================
    private void ShowAccounts()
    {
        SetPage("Switch Accounts", "Switch between GoSo accounts on this GoOS");
        var card = new Border { Background = Brush("#121A36"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Current: " + (string.IsNullOrWhiteSpace(_account.DisplayName)?"Guest":_account.DisplayName) + (_account.SignedIn?" (@"+_account.Username+")":" (not signed in)"), Foreground = Brush("#67E8F9"), FontSize = 16, Margin = new Thickness(0,0,0,10) });
        foreach (var a in _accounts.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(0,0,0,8) };
            var sw = new Button { Content = (_account.AccountId==a.AccountId && _account.SignedIn)?"Current":"Switch", Margin = new Thickness(8,0,0,0), Tag=a };
            sw.Click += (_,_) => { _account = a; _account.SignedIn = true; SaveJson(_accountFile,_account); UpdateUserTile(); SyncCurrentAccountToList(); Notify("Accounts","Switched to "+a.DisplayName,"👤",GoSound.Notify); ShowAccounts(); };
            DockPanel.SetDock(sw, Dock.Right);
            row.Children.Add(sw);
            row.Children.Add(new TextBlock { Text = "👤 " + a.DisplayName + "  (@" + a.Username + ")", Foreground = Brush("#EEF2FF"), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(row);
        }
        var actions = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        actions.Children.Add(ActionButton("Add / Sign In Account", (_,_) => ShowAuthPage("signin"), "#5566F0"));
        actions.Children.Add(ActionButton("Sign Out", (_,_) => { SignOutAccount(); ShowAccounts(); }));
        actions.Children.Add(ActionButton("Profile", (_,_) => ShowProfile()));
        sp.Children.Add(actions);
        card.Child = sp; ContentPanel.Children.Add(card);
    }

    // ===================== Calendar / Speed Test / Split Screen / Brightness / Offline / Save Data / Payment / Lock =====================
    private void ShowCalendarPage()
    {
        SetPage("Calendar", "Calendar and time");
        var cardBorder = new Border { Background = Brush("#121A36"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0,0,0,12) };
        var card = new StackPanel();
        cardBorder.Child = card;
        var now = DateTime.Now;
        card.Children.Add(new TextBlock { Text = now.ToString("dddd, MMMM d, yyyy"), Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        card.Children.Add(new TextBlock { Text = "Current time: " + now.ToString("h:mm:ss tt"), Foreground = Brush("#9AA6D4"), FontSize = 13, Margin = new Thickness(0,4,0,12) });
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,10) };
        var month = new DateTime(now.Year, now.Month, 1);
        var title = new TextBlock { Text = month.ToString("MMMM yyyy"), Foreground = Brush("#EEF2FF"), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10,0,10,0) };
        var gridHost = new StackPanel();
        void RenderMonth(DateTime m){
            gridHost.Children.Clear();
            title.Text = m.ToString("MMMM yyyy");
            var g = new Grid { Margin = new Thickness(0,6,0,0) };
            for(int i=0;i<7;i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            for(int r=0;r<7;r++) g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(38)});
            string[] days = {"Sun","Mon","Tue","Wed","Thu","Fri","Sat"};
            for(int i=0;i<7;i++){ var tb=new TextBlock{Text=days[i],Foreground=Brush("#A5B4FC"),FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center}; Grid.SetRow(tb,0); Grid.SetColumn(tb,i); g.Children.Add(tb); }
            int start = (int)m.DayOfWeek; int dim = DateTime.DaysInMonth(m.Year,m.Month); int row=1,col=start;
            for(int d=1; d<=dim; d++){
                bool today = (m.Year==DateTime.Now.Year && m.Month==DateTime.Now.Month && d==DateTime.Now.Day);
                var cell = new Border{CornerRadius=new CornerRadius(8), Background = today?Brush("#2563EB"):Brush("#11FFFFFF"), Margin=new Thickness(2)};
                cell.Child = new TextBlock{Text=d.ToString(), Foreground=Brush("#EEF2FF"), HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center, FontWeight=today?FontWeights.Bold:FontWeights.Normal};
                Grid.SetRow(cell,row); Grid.SetColumn(cell,col); g.Children.Add(cell);
                col++; if(col>6){col=0; row++;}
            }
            gridHost.Children.Add(g);
        }
        nav.Children.Add(ActionButton("◀", (_,_)=>{ month = month.AddMonths(-1); RenderMonth(month); }, "#334175"));
        nav.Children.Add(title);
        nav.Children.Add(ActionButton("▶", (_,_)=>{ month = month.AddMonths(1); RenderMonth(month); }, "#334175"));
        card.Children.Add(nav); RenderMonth(month); card.Children.Add(gridHost);
        ContentPanel.Children.Add(cardBorder);
    }

    private async Task RunWifiSpeedTestAsync()
    {
        try {
            Notify("Wi-Fi speed test", "Testing connection...", "📶", null);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var http = new System.Net.Http.HttpClient();
            http.Timeout = TimeSpan.FromSeconds(12);
            var bytes = await http.GetByteArrayAsync("https://www.cloudflare.com/cdn-cgi/trace");
            sw.Stop();
            var ms = Math.Max(1, sw.ElapsedMilliseconds);
            var kbps = (bytes.Length * 8.0 / ms);
            var msg = "Connection test complete.\nLatency/response: " + ms + " ms\nDownloaded: " + bytes.Length + " bytes\nApprox speed: " + kbps.ToString("F1") + " kb/s (small test)\nNetwork: " + (System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() ? "Online" : "Offline");
            Dispatcher.Invoke(()=> { MessageBox.Show(msg, "GoOS Wi-Fi Speed Test", MessageBoxButton.OK, MessageBoxImage.Information); });
        } catch (Exception ex) {
            Dispatcher.Invoke(()=> { MessageBox.Show("Speed test failed: " + ex.Message + "\n\nCheck Wi-Fi/network connection.", "GoOS Wi-Fi Speed Test", MessageBoxButton.OK, MessageBoxImage.Warning); });
        }
    }

    private bool _splitScreenMode;
    private void ToggleSplitScreenMode()
    {
        try {
            _splitScreenMode = !_splitScreenMode;
            if (_splitScreenMode)
            {
                FrameHost.HorizontalAlignment = HorizontalAlignment.Left;
                FrameHost.Width = Math.Max(420, ActualWidth / 2 - 40);
                FrameHost.Margin = new Thickness(20,8,0,18);
                Notify("Split Screen", "Split screen enabled (frame snapped left).", "🪟", null);
            }
            else
            {
                FrameHost.HorizontalAlignment = HorizontalAlignment.Stretch;
                FrameHost.Width = double.NaN;
                FrameHost.Margin = new Thickness(20,8,20,18);
                Notify("Split Screen", "Split screen disabled.", "🪟", null);
            }
        } catch (Exception ex) { Notify("Split Screen", "Split screen error: " + ex.Message, "⚠", GoSound.Error); }
    }

    private void ApplyBrightnessLevel()
    {
        try {
            var level = Math.Clamp(_extras.BrightnessLevel, 20, 100);
            _extras.BrightnessLevel = level;
            var dim = 1.0 - (level / 100.0);
            if (BrightnessOverlay != null) { BrightnessOverlay.Opacity = dim * 0.75; BrightnessOverlay.Visibility = dim > 0.01 ? Visibility.Visible : Visibility.Collapsed; }
            SaveExtras();
        } catch { }
    }

    private void ShowSaveDataPage()
    {
        SetPage("Save Data", "Where GoOS saves your data");
        var cardBorder = new Border { Background = Brush("#121A36"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0,0,0,12) };
        var card = new StackPanel();
        cardBorder.Child = card;
        card.Children.Add(new TextBlock { Text = "GoOS 1™ Save Data", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        card.Children.Add(new TextBlock { Text = "GoOS stores data on the drive/USB where GoOS.exe runs (portable).", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        void Row(string k, string v){ var sp=new StackPanel{Margin=new Thickness(0,0,0,8)}; sp.Children.Add(new TextBlock{Text=k,Foreground=Brush("#A5B4FC"),FontSize=12}); sp.Children.Add(new TextBlock{Text=v,Foreground=Brush("#EEF2FF"),TextWrapping=TextWrapping.Wrap}); card.Children.Add(sp); }
        Row("App root", _root);
        Row("Settings/data", System.IO.Path.Combine(_root, "goos-settings.json"));
        Row("Extras data", System.IO.Path.Combine(_root, "goos-extras.json"));
        Row("Games/data folder", System.IO.Path.Combine(_root, "games"));
        Row("Downloads", System.IO.Path.Combine(_root, "Downloads"));
        Row("Drive/USB", System.IO.Path.GetPathRoot(_root) ?? _root);
        try {
            var drive = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(_root) ?? "C:\\");
            Row("Storage", "Free " + (drive.AvailableFreeSpace/1024/1024/1024) + " GB / " + (drive.TotalSize/1024/1024/1024) + " GB (" + drive.DriveType + ")");
        } catch { }
        card.Children.Add(ActionButton("Open GoOS folder", (_,_) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_root){UseShellExecute=true}); } catch { } }, "#334175"));
        ContentPanel.Children.Add(cardBorder);
    }

    private void ShowPaymentMethodsPage()
    {
        SetPage("Payment Methods", "Manage payment methods and store security");
        var cardBorder = new Border { Background = Brush("#121A36"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0,0,0,12) };
        var card = new StackPanel();
        cardBorder.Child = card;
        card.Children.Add(new TextBlock { Text = "Payment Methods", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        card.Children.Add(new TextBlock { Text = "GoSo Pay is the default method. Card details are handled by Stripe/GoSo Pay (not stored in GoOS).", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        var methods = new[] { "GoSo Pay", "Credit/Debit Card (Stripe)", "PayPal (external)", "Cash App (external)", "Apple/Google Pay (external)" };
        foreach (var m in methods)
        {
            var row = new Border { Background = Brush("#0F1738"), BorderBrush = Brush("#243055"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0,0,0,8) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = (m == _extras.PreferredPaymentMethod ? "● " : "○ ") + m, Foreground = Brush("#EEF2FF"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Width = 420 });
            var btn = ActionButton(m == _extras.PreferredPaymentMethod ? "Selected" : "Select", (_,_) => { _extras.PreferredPaymentMethod = m; SaveExtras(); ShowPaymentMethodsPage(); }, m == _extras.PreferredPaymentMethod ? "#16A34A" : "#334175");
            sp.Children.Add(btn);
            row.Child = sp; card.Children.Add(row);
        }
        card.Children.Add(new TextBlock { Text = "Store security", Foreground = Brush("#EEF2FF"), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,12,0,6) });
        card.Children.Add(ActionButton(_extras.FaceLockEnabled ? "Face Lock: ON" : "Face Lock: OFF", (_,_) => { _extras.FaceLockEnabled = !_extras.FaceLockEnabled; SaveExtras(); ShowPaymentMethodsPage(); }, "#334175"));
        card.Children.Add(ActionButton(_extras.FingerprintLockEnabled ? "Fingerprint Lock: ON" : "Fingerprint Lock: OFF", (_,_) => { _extras.FingerprintLockEnabled = !_extras.FingerprintLockEnabled; SaveExtras(); ShowPaymentMethodsPage(); }, "#334175"));
        card.Children.Add(new TextBlock { Text = "Biometric lock uses Windows Hello when available on this device. PIN/password fallback is managed by Windows/GoOS lock.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,8,0,0), TextWrapping = TextWrapping.Wrap });
        ContentPanel.Children.Add(cardBorder);
    }

    private void ShowWingetPage()
    {
        SetPage("Winget / Apps", "Install apps with winget (Windows Package Manager)");
        var cardBorder = new Border { Background = Brush("#121A36"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0,0,0,12) };
        var card = new StackPanel();
        cardBorder.Child = card;
        card.Children.Add(new TextBlock { Text = "Winget", Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        card.Children.Add(new TextBlock { Text = "Use Windows Package Manager (winget) to install apps. This runs on the Windows host.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap });
        var box = new TextBox { Text = "Google.Chrome", Margin = new Thickness(0,0,0,8) };
        card.Children.Add(new TextBlock { Text = "Package ID / search", Foreground = Brush("#A5B4FC") });
        card.Children.Add(box);
        var actions = new WrapPanel();
        actions.Children.Add(ActionButton("Search", (_,_) => RunWinget("search " + box.Text), "#334175"));
        actions.Children.Add(ActionButton("Install", (_,_) => RunWinget("install --id " + box.Text + " -e --accept-package-agreements --accept-source-agreements"), "#16A34A"));
        actions.Children.Add(ActionButton("Upgrade all", (_,_) => RunWinget("upgrade --all"), "#2563EB"));
        actions.Children.Add(ActionButton("List installed", (_,_) => RunWinget("list"), "#334175"));
        card.Children.Add(actions);
        ContentPanel.Children.Add(cardBorder);
    }

    private void RunWinget(string args)
    {
        try {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("wt.exe", "winget " + args) { UseShellExecute = true });
        } catch {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoExit -Command \"winget " + args.Replace("\"","'") + "\"") { UseShellExecute = true }); } catch (Exception ex) { Notify("Winget", ex.Message, "⚠", GoSound.Error); }
        }
    }

}
