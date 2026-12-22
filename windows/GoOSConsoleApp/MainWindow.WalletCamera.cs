using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GoOSConsoleApp;

public partial class MainWindow
{
    private void ShowWalletPage()
    {
        SetPage("GoOS Wallet", "GoOS Wallet - balance, cards, payments, receipts");
        var card = new Border { Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#0F766E"), (Color)ColorConverter.ConvertFromString("#2563EB"), 45), CornerRadius = new CornerRadius(16), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoOS Wallet", Foreground = Brushes.White, FontSize = 30, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = "$" + _extras.WalletBalance.ToString("0.00") + " USD", Foreground = Brushes.White, FontSize = 24, Margin = new Thickness(0,6,0,0) });
        sp.Children.Add(new TextBlock { Text = "Card: " + (string.IsNullOrWhiteSpace(_extras.WalletCardLast4) ? "No card saved" : ((_extras.WalletCardName ?? "Card") + " â€¢â€¢â€¢â€¢ " + _extras.WalletCardLast4)), Foreground = Brush("#DBEAFE"), Margin = new Thickness(0,6,0,0) });
        card.Child = sp;
        ContentPanel.Children.Add(card);

        var actions = new WrapPanel { Margin = new Thickness(0,0,0,12) };
        actions.Children.Add(ActionButton("Add $10 (Stripe Checkout)", async (_,_) => await StartWalletTopUpCheckout(10), "#16A34A"));
        actions.Children.Add(ActionButton("Add $25 (Stripe Checkout)", async (_,_) => await StartWalletTopUpCheckout(25), "#16A34A"));
        actions.Children.Add(ActionButton("Verify Last Payment", async (_,_) => await VerifyLastStripePayment(), "#5566F0"));
        actions.Children.Add(ActionButton("Open GoSo Pay", (_,_) => ShowGoSoPay(), "#334155"));
        actions.Children.Add(ActionButton("Payment Methods", (_,_) => ShowPaymentMethodsPage(), "#334155"));
        ContentPanel.Children.Add(actions);

        AddSection("Recent Transactions");
        if (_extras.WalletHistory.Count == 0)
            ContentPanel.Children.Add(new TextBlock { Text = "No transactions yet.", Foreground = Brush("#9AA6D4") });
        foreach (var tx in _extras.WalletHistory.Take(20))
        {
            var row = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            row.Child = new TextBlock { Text = tx.Date + "  " + (tx.Amount>=0?"+":"-") + "$" + Math.Abs(tx.Amount).ToString("0.00") + "  " + tx.Description + " (" + tx.Method + ")", Foreground = Brush("#EEF2FF"), TextWrapping = TextWrapping.Wrap };
            ContentPanel.Children.Add(row);
        }
    }

    private async Task StartWalletTopUpCheckout(double amount)
    {
        try
        {
            var api = (_extras.PaymentApiUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(api)) api = "https://goso-pay.goso-pay.workers.dev";
            using var http = new HttpClient();
            var payload = new { name = "GoOS Wallet Top-Up", amountCents = (int)Math.Round(amount * 100), currency = "usd", quantity = 1, itemId = "wallet-topup-" + amount.ToString("0"), accountId = _account?.AccountId ?? "", source = "goos-wallet", successUrl = "https://goso-softweres-real.github.io/goos-website/?payment=success", cancelUrl = "https://goso-softweres-real.github.io/goos-website/?payment=cancel" };
            var json = JsonSerializer.Serialize(payload);
            var res = await http.PostAsync(api + "/create-checkout-session", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
            var body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode) { MessageBox.Show("Checkout failed: " + body, "GoOS Wallet"); return; }
            using var doc = JsonDocument.Parse(body);
            var url = doc.RootElement.TryGetProperty("url", out var u) ? u.GetString() : null;
            var id = doc.RootElement.TryGetProperty("id", out var sid) ? sid.GetString() : null;
            if (string.IsNullOrWhiteSpace(url)) { MessageBox.Show("No checkout URL returned.", "GoOS Wallet"); return; }
            _extras.LastStripeSessionId = id ?? "";
            _extras.LastStripeSessionItemId = "wallet-topup:" + amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            _extras.WalletHistory.Insert(0, new WalletTx { Id = "CS" + DateTime.Now.Ticks, Description = "Stripe checkout started: Wallet top-up $" + amount.ToString("0.00"), Amount = 0, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "stripe", Method = "Stripe Checkout" });
            SaveExtras();
            ShowFrame(url, "Stripe Checkout");
            Notify("GoOS Wallet", "Stripe checkout opened. After paying, click Verify Last Payment.", "ðŸ’³");
        }
        catch (Exception ex) { MessageBox.Show("Wallet checkout failed: " + ex.Message, "GoOS Wallet"); }
    }

    private async Task VerifyLastStripePayment()
    {
        try
        {
            var sessionId = (_extras.LastStripeSessionId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(sessionId)) { MessageBox.Show("No recent Stripe session to verify.", "GoOS Wallet"); return; }
            var api = (_extras.PaymentApiUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(api)) api = "https://goso-pay.goso-pay.workers.dev";
            using var http = new HttpClient();
            // Prefer server-side fulfillment record (webhook-verified or server-verified session lookup)
            var json = await http.GetStringAsync(api + "/fulfillment?id=" + Uri.EscapeDataString(sessionId));
            using var doc = JsonDocument.Parse(json);
            var paid = doc.RootElement.TryGetProperty("fulfilled", out var ff) && ff.ValueKind == JsonValueKind.True;
            var status = doc.RootElement.TryGetProperty("paymentStatus", out var ps) ? (ps.GetString() ?? "") : (doc.RootElement.TryGetProperty("status", out var st) ? (st.GetString() ?? "") : "");
            if (!paid) { MessageBox.Show("Payment not completed yet. status=" + status, "GoOS Wallet"); return; }
            var marker = "paid:" + sessionId;
            if (_extras.WalletHistory.Any(t => t.Id == marker)) { MessageBox.Show("This payment was already applied.", "GoOS Wallet"); return; }
            var item = _extras.LastStripeSessionItemId ?? "";
            if (item.StartsWith("wallet-topup:", StringComparison.OrdinalIgnoreCase) && double.TryParse(item.Substring("wallet-topup:".Length), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var amt))
            {
                _extras.WalletBalance += amt;
                _extras.WalletHistory.Insert(0, new WalletTx { Id = marker, Description = "Stripe payment confirmed: Wallet top-up", Amount = amt, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "topup", Method = "Stripe" });
                SaveExtras();
                Notify("GoOS Wallet", "Payment confirmed. $" + amt.ToString("0.00") + " added.", "âœ…");
                ShowWalletPage();
                return;
            }
            if (item.StartsWith("catalog-", StringComparison.OrdinalIgnoreCase) || item.StartsWith("premium-", StringComparison.OrdinalIgnoreCase))
            {
                if (!_extras.OwnedPremium.Contains(item)) _extras.OwnedPremium.Add(item);
                _extras.WalletHistory.Insert(0, new WalletTx { Id = marker, Description = "Stripe payment confirmed: " + item, Amount = 0, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "stripe", Method = "Stripe" });
                SaveExtras();
                Notify("GoOS Pay", "Payment confirmed for " + item, "âœ…");
                ShowGoSoPay();
                return;
            }
            _extras.WalletHistory.Insert(0, new WalletTx { Id = marker, Description = "Stripe payment confirmed", Amount = 0, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Kind = "stripe", Method = "Stripe" });
            SaveExtras();
            MessageBox.Show("Payment confirmed.", "GoOS Wallet");
        }
        catch (Exception ex) { MessageBox.Show("Verify failed: " + ex.Message, "GoOS Wallet"); }
    }

    private void ShowCameraPage()
    {
        SetPage("Camera", "Camera support - capture/import photos");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Camera", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Use Windows Camera, import a photo, or capture with ffmpeg (if installed).", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,4,0,10), TextWrapping = TextWrapping.Wrap });
        var status = new TextBlock { Text = "Ready.", Foreground = Brush("#C9D5FF"), Margin = new Thickness(0,8,0,8), TextWrapping = TextWrapping.Wrap };
        var preview = new Image { Height = 260, Stretch = Stretch.Uniform, Margin = new Thickness(0,8,0,0) };
        void LoadPreview()
        {
            try { if (!string.IsNullOrWhiteSpace(_extras.LastCameraPhoto) && File.Exists(_extras.LastCameraPhoto)) { var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(_extras.LastCameraPhoto); bmp.EndInit(); preview.Source = bmp; } } catch { }
        }
        var row = new WrapPanel();
        row.Children.Add(ActionButton("Open Windows Camera", (_,_) => { try { Process.Start(new ProcessStartInfo("microsoft.windows.camera:") { UseShellExecute = true }); status.Text = "Opened Windows Camera."; } catch (Exception ex) { status.Text = "Could not open Camera: " + ex.Message; } }, "#2563EB"));
        row.Children.Add(ActionButton("Import Photo", (_,_) => {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
            if (dlg.ShowDialog() == true) { _extras.LastCameraPhoto = dlg.FileName; SaveExtras(); LoadPreview(); status.Text = "Loaded: " + dlg.FileName; }
        }, "#334155"));
        row.Children.Add(ActionButton("Capture with ffmpeg", (_,_) => {
            try {
                var ff = FindFfmpeg(); if (ff == null) { status.Text = "ffmpeg not found. Use Windows Camera or Import Photo."; return; }
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "GoOS Camera"); Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, "camera-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".jpg");
                var psi = new ProcessStartInfo(ff, "-y -f dshow -i video=\"USB Video Device\" -frames:v 1 \"" + file + "\"") { UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true };
                var pr = Process.Start(psi); pr?.WaitForExit(10000);
                if (File.Exists(file)) { _extras.LastCameraPhoto = file; SaveExtras(); LoadPreview(); status.Text = "Captured: " + file; }
                else status.Text = "Capture failed (camera name may differ). Open Windows Camera instead.";
            } catch (Exception ex) { status.Text = "Capture failed: " + ex.Message; }
        }, "#7C3AED"));
        row.Children.Add(ActionButton("Open Photos Folder", (_,_) => { var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "GoOS Camera"); Directory.CreateDirectory(dir); Sys.Open(dir); }, "#16A34A"));
        sp.Children.Add(row);
        sp.Children.Add(status);
        sp.Children.Add(preview);
        card.Child = sp;
        ContentPanel.Children.Add(card);
        LoadPreview();
    }

    private void ShowWirelessChargingPage()
    {
        SetPage("Wireless Charging", "Wireless charging and power status");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Wireless Charging", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        string pct = "Unknown";
        bool charging = false;
        try {
            var psi = new ProcessStartInfo("powershell", "-NoProfile -Command \"(Get-CimInstance Win32_Battery | Select-Object -First 1 EstimatedChargeRemaining,BatteryStatus | ConvertTo-Json -Compress)\"") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            var pr = Process.Start(psi); var outp = pr?.StandardOutput.ReadToEnd() ?? ""; pr?.WaitForExit(3000);
            if(!string.IsNullOrWhiteSpace(outp) && outp.TrimStart().StartsWith("{")) { using var d = JsonDocument.Parse(outp); if(d.RootElement.TryGetProperty("EstimatedChargeRemaining", out var ecr)) pct = ecr.ToString()+"%"; if(d.RootElement.TryGetProperty("BatteryStatus", out var bs) && bs.TryGetInt32(out var bsi)) charging = bsi == 2 || bsi == 6 || bsi == 7 || bsi == 8 || bsi == 9; }
        } catch { }
        sp.Children.Add(new TextBlock { Text = "Battery: " + pct, Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,8,0,0) });
        sp.Children.Add(new TextBlock { Text = "Power: " + (charging ? "Charging / Plugged in" : "On battery / not charging"), Foreground = Brush("#D7E2FF"), Margin = new Thickness(0,4,0,0) });
        sp.Children.Add(new TextBlock { Text = "Wireless charging mode: " + (_extras.WirelessChargingEnabled ? "Enabled" : "Disabled") + " (shows wireless charging status when supported by device hardware/driver).", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,8,0,0), TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(ActionButton(_extras.WirelessChargingEnabled ? "Disable Wireless Charging Mode" : "Enable Wireless Charging Mode", (_,_) => { _extras.WirelessChargingEnabled = !_extras.WirelessChargingEnabled; SaveExtras(); ShowWirelessChargingPage(); }, "#2563EB"));
        if (charging && _extras.WirelessChargingEnabled)
            sp.Children.Add(new TextBlock { Text = "Charging active. If using a Qi/wireless charger supported by your PC, keep device centered on pad.", Foreground = Brush("#86EFAC"), Margin = new Thickness(0,10,0,0), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowAppGroupsPage()
    {
        SetPage("App Groups", "App Folders / Start Menu Folders / App Groups");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "App Groups", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Home Screen app folders, launcher groups, and Start Menu folders/app groups.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,4,0,10), TextWrapping = TextWrapping.Wrap });
        var nameBox = new TextBox { Width = 220, Margin = new Thickness(0,0,8,8), Text = "New Group" };
        var row = new WrapPanel();
        row.Children.Add(nameBox);
        row.Children.Add(ActionButton("Create Group", (_,_) => { var n=(nameBox.Text??"").Trim(); if(n.Length==0) return; _extras.AppGroups.Add(new AppFolderGroup{ Name=n }); SaveExtras(); ShowAppGroupsPage(); }, "#16A34A"));
        row.Children.Add(ActionButton("Create Desktop Folder", (_,_) => { _extras.DesktopFolders.Add(new DesktopFolder { Name = string.IsNullOrWhiteSpace(nameBox.Text)?"New Folder":nameBox.Text.Trim(), AppIds = new List<string>() }); SaveExtras(); RenderDesktopIcons(); ShowAppGroupsPage(); }, "#2563EB"));
        sp.Children.Add(row);
        foreach (var g in _extras.AppGroups.ToList())
        {
            var gLocal = g;
            var grow = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0,0,0,8) };
            var gsp = new StackPanel();
            gsp.Children.Add(new TextBlock { Text = gLocal.Name + " (" + gLocal.AppIds.Count + " apps)", Foreground = Brush("#EEF2FF"), FontWeight = FontWeights.SemiBold });
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Add Installed App", (_,_) => { var pick = _library.FirstOrDefault(); if(pick==null){ MessageBox.Show("No installed apps/games found. Install one first."); return; } var names = _library.Select(x=>x.Name).Distinct().OrderBy(x=>x).ToList(); var chosen = PromptText("Add App","Enter app/game name:", names.FirstOrDefault() ?? ""); if(string.IsNullOrWhiteSpace(chosen)) return; var match = names.FirstOrDefault(x=>string.Equals(x,chosen.Trim(),StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault(x=>x.Contains(chosen.Trim(),StringComparison.OrdinalIgnoreCase)); if(match==null){ MessageBox.Show("Not found."); return; } if(!gLocal.AppIds.Contains(match)) gLocal.AppIds.Add(match); SaveExtras(); ShowAppGroupsPage(); }, "#334155"));
            actions.Children.Add(ActionButton("Delete Group", (_,_) => { _extras.AppGroups.Remove(gLocal); SaveExtras(); ShowAppGroupsPage(); }, "#B91C1C"));
            gsp.Children.Add(actions);
            gsp.Children.Add(new TextBlock { Text = gLocal.AppIds.Count==0?"Empty group":string.Join(", ", gLocal.AppIds.Take(12)), Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,0) });
            grow.Child = gsp; sp.Children.Add(grow);
        }
        AddSection("Desktop / Home Screen Folders");
        sp.Children.Add(new TextBlock { Text = "Desktop folders: " + _extras.DesktopFolders.Count + ". Right-click desktop icons to create folders, copy/paste, and organize.", Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowGameCollectionsPage()
    {
        SetPage("Game Collections", "Gaming console game collections and libraries");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Game Collections / Game Libraries", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Organize console games into collections (Racing, RPG, Favorites, etc.).", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,4,0,10), TextWrapping = TextWrapping.Wrap });
        var nameBox = new TextBox { Width = 220, Margin = new Thickness(0,0,8,8), Text = "New Collection" };
        var row = new WrapPanel();
        row.Children.Add(nameBox);
        row.Children.Add(ActionButton("Create Collection", (_,_) => { var n=(nameBox.Text??"").Trim(); if(n.Length==0) return; _extras.GameCollections.Add(new GameCollection{ Name=n }); SaveExtras(); ShowGameCollectionsPage(); }, "#16A34A"));
        sp.Children.Add(row);
        foreach (var c0 in _extras.GameCollections.ToList())
        {
            var col = c0;
            var box = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0,0,0,8) };
            var bsp = new StackPanel();
            bsp.Children.Add(new TextBlock { Text = col.Name + " (" + col.GameNames.Count + " games)", Foreground = Brush("#EEF2FF"), FontWeight = FontWeights.SemiBold });
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Add Game", (_,_) => {
                var games = _library.Select(x=>x.Name).Distinct().OrderBy(x=>x).ToList();
                if(games.Count==0){ MessageBox.Show("No games installed yet."); return; }
                var chosen = PromptText("Add Game","Enter game name:", games.FirstOrDefault() ?? "");
                if(string.IsNullOrWhiteSpace(chosen)) return;
                var match = games.FirstOrDefault(x=>string.Equals(x,chosen.Trim(),StringComparison.OrdinalIgnoreCase)) ?? games.FirstOrDefault(x=>x.Contains(chosen.Trim(),StringComparison.OrdinalIgnoreCase));
                if(match==null){ MessageBox.Show("Game not found."); return; }
                if(!col.GameNames.Contains(match)) col.GameNames.Add(match); SaveExtras(); ShowGameCollectionsPage();
            }, "#334155"));
            actions.Children.Add(ActionButton("Delete Collection", (_,_) => { _extras.GameCollections.Remove(col); SaveExtras(); ShowGameCollectionsPage(); }, "#B91C1C"));
            bsp.Children.Add(actions);
            bsp.Children.Add(new TextBlock { Text = col.GameNames.Count==0?"Empty collection":string.Join(", ", col.GameNames.Take(12)), Foreground = Brush("#B4C0F0"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,0) });
            box.Child = bsp; sp.Children.Add(box);
        }
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private void ShowHeadphonesPage()
    {
        SetPage("Headphones & Audio", "Wireless and wired headphones / audio output support");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Headphones & Audio Devices", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Manage wireless and wired headphones/speakers. Windows controls the actual audio routing.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,4,0,10), TextWrapping = TextWrapping.Wrap });
        var list = new StackPanel { Margin = new Thickness(0,8,0,0) };
        void LoadDevices()
        {
            list.Children.Clear();
            try
            {
                var psi = new ProcessStartInfo("powershell", "-NoProfile -Command \"Get-PnpDevice -Class AudioEndpoint -Status OK | Select-Object -First 20 FriendlyName,Status,InstanceId | ConvertTo-Json -Compress\"") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                var pr = Process.Start(psi); var outp = pr?.StandardOutput.ReadToEnd() ?? ""; pr?.WaitForExit(4000);
                var items = new List<string>();
                if (!string.IsNullOrWhiteSpace(outp))
                {
                    using var doc = JsonDocument.Parse(outp);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in doc.RootElement.EnumerateArray()) { var name = el.TryGetProperty("FriendlyName", out var n) ? n.GetString() : null; if (!string.IsNullOrWhiteSpace(name)) items.Add(name!); }
                    }
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        var name = doc.RootElement.TryGetProperty("FriendlyName", out var n) ? n.GetString() : null; if (!string.IsNullOrWhiteSpace(name)) items.Add(name!);
                    }
                }
                if (items.Count == 0) { list.Children.Add(new TextBlock { Text = "No audio endpoints detected (or PowerShell unavailable). Use Windows Sound settings.", Foreground = Brush("#FCA5A5") }); return; }
                foreach (var name in items)
                {
                    var lower = name.ToLowerInvariant();
                    var kind = (lower.Contains("bluetooth") || lower.Contains("wireless") || lower.Contains("airpods") || lower.Contains("wh-") || lower.Contains("buds")) ? "Wireless" : (lower.Contains("headphone") || lower.Contains("headset") || lower.Contains("earphone") ? "Wired/Headphones" : "Audio device");
                    list.Children.Add(new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0,0,0,6), Child = new TextBlock { Text = kind + ": " + name, Foreground = Brush("#EEF2FF"), TextWrapping = TextWrapping.Wrap } });
                }
            }
            catch (Exception ex) { list.Children.Add(new TextBlock { Text = "Could not list devices: " + ex.Message, Foreground = Brush("#FCA5A5") }); }
        }
        var actions = new WrapPanel();
        actions.Children.Add(ActionButton("Refresh Devices", (_,_) => LoadDevices(), "#2563EB"));
        actions.Children.Add(ActionButton("Open Sound Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch { } }, "#334155"));
        actions.Children.Add(ActionButton("Open Bluetooth Settings", (_,_) => { try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); } catch { } }, "#334155"));
        actions.Children.Add(ActionButton("Open Volume Mixer", (_,_) => { try { Process.Start(new ProcessStartInfo("sndvol.exe") { UseShellExecute = true }); } catch { } }, "#334155"));
        actions.Children.Add(ActionButton("Test Sound", (_,_) => { try { System.Media.SystemSounds.Asterisk.Play(); } catch { } }, "#16A34A"));
        sp.Children.Add(actions);
        sp.Children.Add(list);
        card.Child = sp;
        ContentPanel.Children.Add(card);
        LoadDevices();
    }

    public static string GoOsOwner => "GoSo Softwere's";
    public static string GoOsAdmin => "GoSo Softwere's (Dev/Owner/Admin)";

    private void ShowDeviceBuildsPage()
    {
        SetPage("Device & Builds", "Device name, location, build channel, OEM branding");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0,0,0,12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Device & Builds", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Owner/Admin: " + GoOsAdmin, Foreground = Brush("#93C5FD"), Margin = new Thickness(0,4,0,10) });

        sp.Children.Add(new TextBlock { Text = "Device name", Foreground = Brush("#A9B6E6") });
        var nameBox = new TextBox { Text = _extras.DeviceName ?? Environment.MachineName, Width = 320, Margin = new Thickness(0,4,0,8) };
        sp.Children.Add(nameBox);
        sp.Children.Add(new TextBlock { Text = "Location", Foreground = Brush("#A9B6E6") });
        var locBox = new TextBox { Text = _extras.DeviceLocation ?? "", Width = 320, Margin = new Thickness(0,4,0,8) };
        sp.Children.Add(locBox);

        sp.Children.Add(new TextBlock { Text = "Build channel", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,8,0,4) });
        var channel = new ComboBox { Width = 220, Margin = new Thickness(0,0,0,8) };
        foreach (var b in new[] { "Stable", "Beta", "Nightly" }) channel.Items.Add(b);
        channel.SelectedItem = _extras.BuildChannel ?? "Stable";
        sp.Children.Add(channel);

        sp.Children.Add(new TextBlock { Text = "OEM / Company UI branding", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,8,0,4) });
        var oem = new ComboBox { Width = 260, Margin = new Thickness(0,0,0,8) };
        foreach (var b in new[] { "GoSo Softwere's", "HP", "ASUS", "Microsoft", "Google", "Sony", "Nokia" }) oem.Items.Add(b);
        oem.SelectedItem = string.IsNullOrWhiteSpace(_extras.OemBrand) ? "GoSo Softwere's" : _extras.OemBrand;
        sp.Children.Add(oem);

        sp.Children.Add(new TextBlock { Text = "Wallpaper (name/path)", Foreground = Brush("#A9B6E6"), Margin = new Thickness(0,8,0,4) });
        var wp = new TextBox { Text = _extras.WallpaperName ?? "", Width = 420, Margin = new Thickness(0,0,0,8) };
        sp.Children.Add(wp);

        var row = new WrapPanel();
        row.Children.Add(ActionButton("Save", (_,_) => {
            _extras.DeviceName = string.IsNullOrWhiteSpace(nameBox.Text) ? Environment.MachineName : nameBox.Text.Trim();
            _extras.DeviceLocation = (locBox.Text ?? "").Trim();
            _extras.BuildChannel = channel.SelectedItem?.ToString() ?? "Stable";
            _extras.OemBrand = oem.SelectedItem?.ToString() ?? "GoSo Softwere's";
            _extras.WallpaperName = (wp.Text ?? "").Trim();
            SaveExtras();
            Notify("GoOS", "Device/build/OEM settings saved.", "⚙");
            ShowDeviceBuildsPage();
        }, "#16A34A"));
        row.Children.Add(ActionButton("Apply Wallpaper", (_,_) => { _extras.WallpaperName = (wp.Text ?? "").Trim(); SaveExtras(); ApplyWallpaper(); }, "#2563EB"));
        sp.Children.Add(row);

        sp.Children.Add(new TextBlock { Text = "Builds: Stable (recommended), Beta (early features), Nightly (latest dev). OEM branding lets companies customize GoOS UI (taskbar/wallpaper/theme) while GoSo Softwere's remains dev/owner/admin.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0,10,0,0), TextWrapping = TextWrapping.Wrap });
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }
}
