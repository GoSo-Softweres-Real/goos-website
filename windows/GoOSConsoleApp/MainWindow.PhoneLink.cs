using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QRCoder;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    // ===================== Link To GoOS + Remote Desktop (state) =====================
    private PhoneLinkServer? _phoneLinkServer;
    private DispatcherTimer? _phoneTimer;
    private string _lockQrCodeLoaded = "";
    private int _lastPhoneScreenLen = -1;
    private long _lastPhoneScreenTicks;
    private int _lastWallpaperLen = -1;
    private int _lastPhoneMsgCount = -1;
    private int _lastPhoneFileCount = -1;
    private string _lastPhoneStatusLine = "";
    private string _lastRdStatusLine = "";
    private Image? _plQrImage, _plWallpaperImage, _plScreenImage, _rdQrImage, _rdPreviewImage;
    private TextBlock? _plCodeText, _plPairUriText, _plStatusText, _plPhoneName, _plBattery, _plWifi, _plBt, _plCarrier, _plScreenState, _plMessagesText, _plFilesText;
    private TextBlock? _rdStatusText, _rdCodeText, _rdStatsText;

    private void InitPhoneLink()
    {
        if (_phoneLinkServer != null) return;
        try
        {
            _phoneLinkServer = new PhoneLinkServer(_root);
            _phoneLinkServer.UnlockRequested = () => Dispatcher.BeginInvoke(new Action(() => ForceUnlockGoOS()));
            _phoneLinkServer.Start();
            _phoneTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _phoneTimer.Tick += (_, _) => PhoneLinkTick();
            _phoneTimer.Start();
        }
        catch (Exception ex) { try { Notify("Link To GoOS", "Could not start Link To GoOS server: " + ex.Message, "📱", GoSound.Error); } catch { } }
    }

    private void StopPhoneLink()
    {
        try { _phoneTimer?.Stop(); } catch { }
        try { _phoneLinkServer?.Stop(); } catch { }
    }

    private static BitmapImage? BytesToImage(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private void LoadQrInto(Image img, string data)
    {
        try
        {
            using var gen = new QRCodeGenerator();
            using var qr = gen.CreateQrCode(data, QRCodeGenerator.ECCLevel.M);
            var bytes = new PngByteQRCode(qr).GetGraphic(8);
            var bmp = BytesToImage(bytes);
            if (bmp != null) img.Source = bmp;
        }
        catch { }
    }

    private void RefreshPairingCode()
    {
        if (_phoneLinkServer == null) return;
        _phoneLinkServer.RegenerateCode();
        _lastPhoneScreenLen = -1;
        _lockQrCodeLoaded = "";
        LoadPairingQr();
        if (_currentPage == "Link To GoOS") UpdatePhoneLinkPage();
        if (_currentPage == "Remote Desktop") UpdateRemoteDesktopPage();
    }

    private void LoadPairingQr()
    {
        if (_phoneLinkServer == null) return;
        var uri = _phoneLinkServer.PairingUri();
        if (_plQrImage != null) LoadQrInto(_plQrImage, uri);
        if (_rdQrImage != null) LoadQrInto(_rdQrImage, uri);
    }

    private void LoadLockQr()
    {
        if (_phoneLinkServer == null || LockQrImage == null) return;
        var code = _phoneLinkServer.PairCode;
        LockQrCodeText.Text = "Pair code: " + code;
        if (_lockQrCodeLoaded == code) return;
        _lockQrCodeLoaded = code;
        LoadQrInto(LockQrImage, _phoneLinkServer.PairingUri());
    }

    private void ForceUnlockGoOS()
    {
        if (!_locked) return;
        try
        {
            _locked = false;
            _lockTimer?.Stop();
            LockOverlay.Visibility = Visibility.Collapsed;
            PlaySnd(GoSound.Unlock);
            Notify("Link To GoOS", "Unlocked from your paired phone.", "📱", null);
            RefreshTabStrip();
        }
        catch { }
    }

    private void PhoneLinkTick()
    {
        try
        {
            if (_locked) LoadLockQr();
            if (_currentPage == "Link To GoOS") UpdatePhoneLinkPage();
            else if (_currentPage == "Remote Desktop") UpdateRemoteDesktopPage();
        }
        catch { }
    }

    private static Border PlCard(string title, string subtitle, out StackPanel body)
    {
        var b = new Border
        {
            Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#121A36")!,
            BorderBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#334175")!,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(16), Margin = new Thickness(0, 0, 14, 12)
        };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#EEF2FF")!, FontSize = 18, FontWeight = FontWeights.SemiBold });
        if (!string.IsNullOrEmpty(subtitle))
            sp.Children.Add(new TextBlock { Text = subtitle, Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#B4C0F0")!, FontSize = 13, Margin = new Thickness(0, 3, 0, 8), TextWrapping = TextWrapping.Wrap });
        body = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        sp.Children.Add(body);
        b.Child = sp;
        return b;
    }

    // ===================== Link To GoOS page =====================
    private void ShowPhoneLink()
    {
        InitPhoneLink();
        SetPage("Link To GoOS", "Connect your Android phone over Wi-Fi — screen, files, messages, wallpaper, battery, calls and Google Meet");
        _plStatusText = null; _plQrImage = null; _plWallpaperImage = null; _plScreenImage = null;
        _lastPhoneScreenLen = -1; _lastWallpaperLen = -1; _lastPhoneMsgCount = -1; _lastPhoneFileCount = -1;

        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        sp.Children.Add(new TextBlock { Text = "📱  Link To GoOS", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Install GoOS-PhoneLink.apk on your Android phone, scan the QR over Wi-Fi and link it to GoOS. Share screen, files, Meta Messenger messages, calls via Google Meet and more. If Windows Firewall prompts, allow GoOS on private networks.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });

        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel();
        var right = new StackPanel();

        // ---- Pairing card ----
        var pairCard = PlCard("Scan QR to link your phone", "Open GoOS Link To GoOS on Android → Scan QR (or type the login code).", out var pairBody);
        var qrWrap = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(8), Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        _plQrImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_plQrImage, BitmapScalingMode.NearestNeighbor);
        qrWrap.Child = _plQrImage;
        pairBody.Children.Add(qrWrap);
        _plCodeText = new TextBlock { Text = "Pair code: ------", Foreground = Brush("#67E8F9"), FontSize = 22, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
        pairBody.Children.Add(_plCodeText);
        _plPairUriText = new TextBlock { Text = "", Foreground = Brush("#9AA6D4"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        pairBody.Children.Add(_plPairUriText);
        var pairRow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        pairRow.Children.Add(ActionButton("🔄 New Code / QR", (_, _) => RefreshPairingCode(), "#2563EB"));
        pairRow.Children.Add(ActionButton("📋 Copy Link", (_, _) =>
        {
            try { Clipboard.SetText(_phoneLinkServer?.PairingUri() ?? ""); Notify("Link To GoOS", "Pairing link copied.", "📱", null); } catch { }
        }));
        pairRow.Children.Add(ActionButton("⬇ Download APK", (_, _) => Sys.Open("https://github.com/GoSo-Softweres-Real/goos-website/releases/latest/download/GoOS-PhoneLink.apk"), "#7C3AED"));
        pairBody.Children.Add(pairRow);
        left.Children.Add(pairCard);

        // ---- Connection status ----
        var stCard = PlCard("Connection", "Wi-Fi IP + paired phone status", out var stBody);
        _plStatusText = new TextBlock { Text = "Starting Link To GoOS...", Foreground = Brush("#A7F3D0"), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        stBody.Children.Add(_plStatusText);
        _plPhoneName = new TextBlock { Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        _plBattery = new TextBlock { Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 2, 0, 2) };
        _plWifi = new TextBlock { Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 2, 0, 2) };
        _plBt = new TextBlock { Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 2, 0, 2) };
        _plCarrier = new TextBlock { Foreground = Brush("#67E8F9"), FontSize = 14, Margin = new Thickness(0, 2, 0, 2) };
        stBody.Children.Add(_plPhoneName); stBody.Children.Add(_plBattery); stBody.Children.Add(_plWifi); stBody.Children.Add(_plBt); stBody.Children.Add(_plCarrier);
        var connRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        connRow.Children.Add(ActionButton("🖥 Remote Desktop", (_, _) => ShowRemoteDesktop(), "#0EA5E9"));
        connRow.Children.Add(ActionButton("🔓 Unlock GoOS", (_, _) => { if (_locked) ForceUnlockGoOS(); else Notify("Link To GoOS", "GoOS is already unlocked.", "📱", null); }));
        connRow.Children.Add(ActionButton("📂 Phone Files", (_, _) => { try { Directory.CreateDirectory(_phoneLinkServer?.FilesDir ?? _root); OpenFolder(_phoneLinkServer!.FilesDir); } catch { } }));
        connRow.Children.Add(ActionButton("✖ Disconnect", (_, _) => { _phoneLinkServer?.ResetPairing(); _lockQrCodeLoaded = ""; ShowPhoneLink(); }));
        stBody.Children.Add(connRow);
        left.Children.Add(stCard);
        Grid.SetColumn(left, 0);
        cols.Children.Add(left);

        // ---- Right: wallpaper + screen + actions ----
        var mediaCard = PlCard("Phone preview", "Live screen share and wallpaper sent from your phone", out var mediaBody);
        var mediaCols = new Grid();
        mediaCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mediaCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var wallSp = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        wallSp.Children.Add(new TextBlock { Text = "Wallpaper preview", Foreground = Brush("#B4C0F0"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
        var wallBox = new Border { Background = Brush("#0B1230"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Height = 190, Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        _plWallpaperImage = new Image { Stretch = Stretch.UniformToFill };
        wallBox.Child = _plWallpaperImage;
        wallSp.Children.Add(wallBox);
        Grid.SetColumn(wallSp, 0);
        mediaCols.Children.Add(wallSp);
        var scrSp = new StackPanel();
        scrSp.Children.Add(new TextBlock { Text = "Screen from phone", Foreground = Brush("#B4C0F0"), FontSize = 13, Margin = new Thickness(0, 0, 0, 6) });
        var scrBox = new Border { Background = Brush("#0B1230"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Height = 190, HorizontalAlignment = HorizontalAlignment.Stretch };
        _plScreenImage = new Image { Stretch = Stretch.Uniform };
        scrBox.Child = _plScreenImage;
        scrSp.Children.Add(scrBox);
        _plScreenState = new TextBlock { Text = "No screen frames yet. Tap Share screen from phone.", Foreground = Brush("#9AA6D4"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        scrSp.Children.Add(_plScreenState);
        Grid.SetColumn(scrSp, 1);
        mediaCols.Children.Add(scrSp);
        mediaBody.Children.Add(mediaCols);
        var shareRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        shareRow.Children.Add(ActionButton("📺 Share screen from phone", (_, _) => SendPhoneCommand(new { type = "start_screen" }), "#2563EB"));
        shareRow.Children.Add(ActionButton("🖼 Share phone wallpaper", (_, _) => SendPhoneCommand(new { type = "share_wallpaper" }), "#0EA5E9"));
        shareRow.Children.Add(ActionButton("📎 Share file from phone", (_, _) => SendPhoneCommand(new { type = "pick_file" }), "#16A34A"));
        mediaBody.Children.Add(shareRow);
        right.Children.Add(mediaCard);

        // ---- Calls & messages card ----
        var commCard = PlCard("Calls & Messages", "Google Meet calls and Meta Messenger messages", out var commBody);
        var commRow = new WrapPanel();
        commRow.Children.Add(ActionButton("📞 Google Meet Call", (_, _) =>
        {
            SendPhoneCommand(new { type = "open_url", url = "https://meet.google.com/new" });
            OpenGoogleMeetApp();
        }, "#16A34A"));
        commRow.Children.Add(ActionButton("💬 Meta Messenger", (_, _) =>
        {
            SendPhoneCommand(new { type = "open_app", pkg = "com.facebook.orca", url = "https://www.messenger.com/" });
            Notify("Link To GoOS", "Asked your phone to open Meta Messenger.", "💬", null);
        }, "#7C3AED"));
        commRow.Children.Add(ActionButton("📞 Meet on phone", (_, _) =>
        {
            SendPhoneCommand(new { type = "open_url", url = "https://meet.google.com/new" });
            Notify("Link To GoOS", "Google Meet link sent to your phone.", "📞", null);
        }, "#0EA5E9"));
        commRow.Children.Add(ActionButton("🔄 Refresh", (_, _) => UpdatePhoneLinkPage(), "#5566F0"));
        commBody.Children.Add(commRow);

        commBody.Children.Add(new TextBlock { Text = "Meta Messenger messages (forwarded from phone notifications)", Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
        _plMessagesText = new TextBlock { Text = "No messages from Meta Messenger yet. Enable Notification access for GoOS Link To GoOS on your phone.", Foreground = Brush("#D7E2FF"), FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        var msgScroll = new ScrollViewer { Height = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _plMessagesText };
        commBody.Children.Add(msgScroll);

        commBody.Children.Add(new TextBlock { Text = "Shared files from phone (saved to GoOS\\PhoneLink\\Files)", Foreground = Brush("#EEF2FF"), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
        _plFilesText = new TextBlock { Text = "No files received yet.", Foreground = Brush("#D7E2FF"), FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        commBody.Children.Add(_plFilesText);
        right.Children.Add(commCard);
        Grid.SetColumn(right, 1);
        cols.Children.Add(right);

        sp.Children.Add(cols);
        ContentPanel.Children.Add(sp);
        UpdatePhoneLinkPage();
        LoadPairingQr();
    }

    private void SendPhoneCommand(object payload)
    {
        if (_phoneLinkServer == null) return;
        if (!_phoneLinkServer.Paired) { MessageBox.Show("Pair your phone first by scanning the QR code in Link To GoOS.", "Link To GoOS"); return; }
        _phoneLinkServer.AddCommand(payload);
    }

    private void OpenGoogleMeetApp()
    {
        ShowFrame("https://meet.google.com/new", "Google Meet");
    }

    private void UpdatePhoneLinkPage()
    {
        if (_phoneLinkServer == null || _plStatusText == null) return;
        try
        {
            var s = _phoneLinkServer;
            bool paired = s.Paired;
            string status = s.IsRunning
                ? (paired ? "● Connected — " + (string.IsNullOrWhiteSpace(s.PhoneName) ? "Android phone" : s.PhoneName) + "  •  Wi-Fi IP: " + PhoneLinkServer.LocalIp() + ":" + s.Port + "  •  Last seen: " + (s.LastSeen == DateTime.MinValue ? "just now" : s.LastSeen.ToString("HH:mm:ss")) : "● Server ready on " + PhoneLinkServer.LocalIp() + ":" + s.Port + " — waiting for phone to pair")
                : "● Server not running on port " + s.Port;
            if (_plStatusText.Text != status) _plStatusText.Text = status;
            if (_plCodeText != null) _plCodeText.Text = "Pair code: " + s.PairCode;
            if (_plPairUriText != null) _plPairUriText.Text = s.PairingUri();
            if (_plPhoneName != null) _plPhoneName.Text = paired ? "Phone: " + (string.IsNullOrWhiteSpace(s.PhoneName) ? "Android phone" : s.PhoneName) : "Phone: not connected";
            if (_plBattery != null) _plBattery.Text = "🔋 Battery: " + (s.Battery >= 0 ? s.Battery + "%" : "—");
            if (_plWifi != null) _plWifi.Text = "📶 Phone Wi-Fi: " + (string.IsNullOrWhiteSpace(s.PhoneWifi) ? "—" : s.PhoneWifi);
            if (_plBt != null) _plBt.Text = "🔵 Bluetooth: " + (string.IsNullOrWhiteSpace(s.PhoneBluetooth) ? "—" : s.PhoneBluetooth);
            if (_plCarrier != null) _plCarrier.Text = "📡 Network: " + (string.IsNullOrWhiteSpace(s.Carrier) ? "—" : s.Carrier);

            var wall = s.WallpaperCopy();
            if (wall != null && wall.Length != _lastWallpaperLen && _plWallpaperImage != null)
            {
                _lastWallpaperLen = wall.Length;
                var bmp = BytesToImage(wall);
                if (bmp != null) _plWallpaperImage.Source = bmp;
            }
            var scr = s.PhoneScreenCopy();
            long ticks = s.PhoneScreenAt.Ticks;
            if (scr != null && (scr.Length != _lastPhoneScreenLen || ticks != _lastPhoneScreenTicks) && _plScreenImage != null)
            {
                _lastPhoneScreenLen = scr.Length; _lastPhoneScreenTicks = ticks;
                var bmp = BytesToImage(scr);
                if (bmp != null) { _plScreenImage.Source = bmp; if (_plScreenState != null) _plScreenState.Text = "Live screen from phone • updated " + s.PhoneScreenAt.ToString("HH:mm:ss"); }
            }

            var msgs = s.MessagesCopy();
            if (_plMessagesText != null && msgs.Count != _lastPhoneMsgCount)
            {
                _lastPhoneMsgCount = msgs.Count;
                _plMessagesText.Text = msgs.Count == 0
                    ? "No messages from Meta Messenger yet. Enable Notification access for GoOS Link To GoOS on your phone."
                    : string.Join("\n", msgs.Take(30).Select(m => "[" + m.Time + "] " + m.App + " — " + (string.IsNullOrEmpty(m.Title) ? "Message" : m.Title) + ": " + m.Text));
            }
            var files = s.FilesCopy();
            if (_plFilesText != null && files.Count != _lastPhoneFileCount)
            {
                _lastPhoneFileCount = files.Count;
                _plFilesText.Text = files.Count == 0 ? "No files received yet." : string.Join("\n", files.Take(20).Select(f => "📄 " + f.Name + " — " + FmtBytes(f.Size) + "  •  " + f.Time + "  →  " + f.SavedPath));
            }
        }
        catch { }
    }

    // ===================== Connect to Desktop / Remote Desktop page =====================
    private void ShowRemoteDesktop()
    {
        InitPhoneLink();
        SetPage("Connect to Desktop", "Remote Desktop — view and control this GoOS PC from your Android phone over Wi-Fi");
        _rdQrImage = null; _rdPreviewImage = null; _rdStatusText = null; _rdCodeText = null; _rdStatsText = null;
        _lastRdStatusLine = "";

        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        sp.Children.Add(new TextBlock { Text = "🖥  Connect to Desktop / Remote Desktop", Foreground = Brush("#EEF2FF"), FontSize = 28, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "Pair your phone with GoOS Link To GoOS APK, then tap Remote Desktop on the phone to see this PC screen and control the mouse and keyboard over Wi-Fi.", Foreground = Brush("#B4C0F0"), FontSize = 14, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });

        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel();
        var pairCard = PlCard("Pair your phone", "Scan this QR in the GoOS Link To GoOS APK (Android) or type the pair code.", out var pb);
        var qrWrap = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(8), Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        _rdQrImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_rdQrImage, BitmapScalingMode.NearestNeighbor);
        qrWrap.Child = _rdQrImage;
        pb.Children.Add(qrWrap);
        _rdCodeText = new TextBlock { Text = "Pair code: ------", Foreground = Brush("#67E8F9"), FontSize = 22, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        pb.Children.Add(_rdCodeText);
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(ActionButton("🔄 New Code / QR", (_, _) => RefreshPairingCode(), "#2563EB"));
        row.Children.Add(ActionButton("📱 Link To GoOS", (_, _) => ShowPhoneLink(), "#0EA5E9"));
        row.Children.Add(ActionButton("⬇ Download APK", (_, _) => Sys.Open("https://github.com/GoSo-Softweres-Real/goos-website/releases/latest/download/GoOS-PhoneLink.apk"), "#7C3AED"));
        pb.Children.Add(row);
        left.Children.Add(pairCard);

        var helpCard = PlCard("How Remote Desktop works", "", out var hb);
        foreach (var line in new[]
        {
            "1. Install GoOS-PhoneLink.apk from the website release on your Android phone.",
            "2. Make sure the phone and PC are on the same Wi-Fi network.",
            "3. In the APK tap Scan QR and scan the QR code shown here.",
            "4. Tap Remote Desktop in the APK to view this PC screen.",
            "5. Tap or drag on the phone screen to move/click the PC mouse; use the toolbar for right-click, scroll and keys.",
            "6. Everything stays on your local Wi-Fi — no cloud account needed."
        })
        {
            hb.Children.Add(new TextBlock { Text = line, Foreground = Brush("#D7E2FF"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) });
        }
        left.Children.Add(helpCard);
        Grid.SetColumn(left, 0);
        cols.Children.Add(left);

        var right = new StackPanel();
        var previewCard = PlCard("This PC — live desktop preview", "Your phone sees this screen in Remote Desktop", out var vb);
        _rdStatusText = new TextBlock { Text = "", Foreground = Brush("#A7F3D0"), FontSize = 14, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        vb.Children.Add(_rdStatusText);
        var previewBox = new Border { Background = Brush("#050814"), BorderBrush = Brush("#334175"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Height = 360, HorizontalAlignment = HorizontalAlignment.Stretch };
        _rdPreviewImage = new Image { Stretch = Stretch.Uniform };
        previewBox.Child = _rdPreviewImage;
        vb.Children.Add(previewBox);
        _rdStatsText = new TextBlock { Text = "Screen capture ready.", Foreground = Brush("#9AA6D4"), FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        vb.Children.Add(_rdStatsText);
        var rdRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        rdRow.Children.Add(ActionButton("✖ Disconnect Phone", (_, _) => { _phoneLinkServer?.ResetPairing(); ShowRemoteDesktop(); }, "#DC2626"));
        rdRow.Children.Add(ActionButton("🔄 Refresh Preview", (_, _) => UpdateRemoteDesktopPage(true), "#5566F0"));
        vb.Children.Add(rdRow);
        right.Children.Add(previewCard);
        Grid.SetColumn(right, 1);
        cols.Children.Add(right);

        sp.Children.Add(cols);
        ContentPanel.Children.Add(sp);
        LoadPairingQr();
        UpdateRemoteDesktopPage(true);
    }

    private void UpdateRemoteDesktopPage(bool forcePreview = false)
    {
        if (_phoneLinkServer == null || _rdStatusText == null) return;
        try
        {
            var s = _phoneLinkServer;
            var status = s.IsRunning
                ? (s.Paired ? "● Phone paired: " + (string.IsNullOrWhiteSpace(s.PhoneName) ? "Android phone" : s.PhoneName) + " • Remote input events: " + s.RemoteInputCount : "● Waiting for phone to pair on " + PhoneLinkServer.LocalIp() + ":" + s.Port)
                : "● Link To GoOS server not running";
            if (_rdStatusText.Text != status) _rdStatusText.Text = status;
            if (_rdCodeText != null) _rdCodeText.Text = "Pair code: " + s.PairCode;
            if (_currentPage == "Remote Desktop" && _rdPreviewImage != null)
            {
                try
                {
                    var frame = PhoneLinkServer.CaptureScreenJpeg(720, 45);
                    var bmp = BytesToImage(frame);
                    if (bmp != null) _rdPreviewImage.Source = bmp;
                }
                catch { }
            }
            if (_rdStatsText != null) _rdStatsText.Text = "Display: " + (int)SystemParameters.PrimaryScreenWidth + " × " + (int)SystemParameters.PrimaryScreenHeight + "  •  Pairing URI: " + s.PairingUri();
        }
        catch { }
    }

    // ===================== Roblox iframe web game =====================
    private void OpenRobloxApp()
    {
        ShowFrame("https://www.roblox.com/", "Roblox");
    }

    // ===================== OSK quick search for all apps & games =====================
    private void BuildOskApps(string? initial = null)
    {
        if (OskAppsHost == null) return;
        OskAppsHost.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        head.Children.Add(new TextBlock { Text = "🔎 Quick launch — search all apps & games", Foreground = Brush("#D7E2FF"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var box = new TextBox
        {
            Height = 32, FontSize = 14, Background = Brush("#0E1630"), Foreground = Brush("#EEF2FF"), BorderBrush = Brush("#334175"),
            Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 4), Text = initial ?? "",
            ToolTip = "Search all GoOS apps and games"
        };
        var results = new WrapPanel { Orientation = Orientation.Horizontal };
        void RefreshResults()
        {
            results.Children.Clear();
            var q = (box.Text ?? "").Trim().ToLowerInvariant();
            var items = new List<(string Title, string Sub, string Icon, Action Act)>();
            foreach (var e in AppEntries()) items.Add((e.Name, e.Sub, IconForApp(e.Name), e.Act));
            foreach (var g in _library.GroupBy(g => g.Name).Select(g => g.First())) items.Add((g.Name, g.Kind, string.IsNullOrWhiteSpace(g.Icon) ? "🎮" : g.Icon, () => LaunchGame(g)));
            var list = q.Length == 0 ? items : items.Where(x => x.Title.ToLowerInvariant().Contains(q) || (x.Sub ?? "").ToLowerInvariant().Contains(q)).ToList();
            foreach (var it in list.GroupBy(x => x.Title).Select(g => g.First()).Take(16))
            {
                var b = new Button { Content = (string.IsNullOrEmpty(it.Icon) ? "📦 " : it.Icon + " ") + it.Title, Height = 30, FontSize = 12, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(2) };
                var act = it.Act;
                b.Click += (_, _) => { if (_oskOpen) ToggleOsk(); try { act(); } catch { } };
                results.Children.Add(b);
            }
            if (results.Children.Count == 0) results.Children.Add(new TextBlock { Text = "No apps or games match \"" + (box.Text ?? "") + "\".", Foreground = Brush("#9AA6D4"), FontSize = 12, Margin = new Thickness(6, 10, 0, 0) });
        }
        box.TextChanged += (_, _) => RefreshResults();
        OskAppsHost.Children.Add(head);
        OskAppsHost.Children.Add(box);
        OskAppsHost.Children.Add(new ScrollViewer { Height = 92, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = results });
        RefreshResults();
    }
}
