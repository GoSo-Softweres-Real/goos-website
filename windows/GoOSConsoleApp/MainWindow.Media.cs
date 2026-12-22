using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
    private string _weatherStatus = "Enter a city and click Load Weather.";
    private string _weatherSummary = "";
    private string _replayStatus = "Ready. Screenshots save to Pictures/GoOS Replay. Video recording uses ffmpeg if installed.";
    private Process? _replayFfmpeg;
    private string _copiedFilePath = "";
    private bool _copiedFileIsCut = false;

    private static string? PromptText(string title, string label, string def = "")
    {
        var dlg = new Window { Title = title, Width = 420, Height = 180, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.ToolWindow, Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#141D42")) };
        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, Margin = new Thickness(0,0,0,8) });
        var tb = new TextBox { Text = def, Margin = new Thickness(0,0,0,12) };
        sp.Children.Add(tb);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0,0,8,0), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        string? result = null;
        ok.Click += (_,_) => { result = tb.Text; dlg.DialogResult = true; };
        cancel.Click += (_,_) => { dlg.DialogResult = false; };
        row.Children.Add(ok); row.Children.Add(cancel); sp.Children.Add(row); dlg.Content = sp;
        return dlg.ShowDialog() == true ? result : null;
    }

    private string ReplayDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "GoOS Replay");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private void ShowWeatherPage()
    {
        SetPage("Weather", "Local weather forecast (Open-Meteo)");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Weather", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Powered by Open-Meteo (no API key). Enter a city name.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });
        var row = new WrapPanel();
        var loc = new TextBox { Width = 280, Text = _extras.WeatherLocation ?? "New York", Margin = new Thickness(0, 0, 8, 8) };
        var status = new TextBlock { Text = _weatherStatus, Foreground = Brush("#C9D5FF"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        var summary = new TextBlock { Text = _weatherSummary, Foreground = Brush("#EEF2FF"), FontSize = 16, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        async void Load()
        {
            try
            {
                _extras.WeatherLocation = (loc.Text ?? "").Trim();
                SaveExtras();
                status.Text = "Loading weather...";
                using var http = new HttpClient();
                var geoUrl = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(_extras.WeatherLocation) + "&count=1&language=en&format=json";
                var geoJson = await http.GetStringAsync(geoUrl);
                using var geoDoc = JsonDocument.Parse(geoJson);
                if (!geoDoc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0) { status.Text = "City not found."; return; }
                var place = results[0];
                var lat = place.GetProperty("latitude").GetDouble();
                var lon = place.GetProperty("longitude").GetDouble();
                var name = place.GetProperty("name").GetString() ?? _extras.WeatherLocation;
                var country = place.TryGetProperty("country", out var c) ? c.GetString() : "";
                var wxUrl = $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(CultureInfo.InvariantCulture)}&longitude={lon.ToString(CultureInfo.InvariantCulture)}&current=temperature_2m,weather_code,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min,weather_code&timezone=auto";
                var wxJson = await http.GetStringAsync(wxUrl);
                using var wxDoc = JsonDocument.Parse(wxJson);
                var cur = wxDoc.RootElement.GetProperty("current");
                var temp = cur.GetProperty("temperature_2m").GetDouble();
                var wind = cur.GetProperty("wind_speed_10m").GetDouble();
                var code = cur.GetProperty("weather_code").GetInt32();
                _weatherSummary = $"{name}, {country}: {temp:0.#}°C, wind {wind:0.#} km/h, {WeatherCodeText(code)}";
                _weatherStatus = "Updated " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                summary.Text = _weatherSummary;
                status.Text = _weatherStatus;
            }
            catch (Exception ex) { status.Text = "Weather unavailable: " + ex.Message; }
        }
        row.Children.Add(loc);
        row.Children.Add(ActionButton("Load Weather", (_, _) => Load(), "#2563EB"));
        row.Children.Add(ActionButton("Open Forecast", (_, _) => Sys.Open("https://open-meteo.com/"), "#334155"));
        sp.Children.Add(row);
        sp.Children.Add(summary);
        sp.Children.Add(status);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private static string WeatherCodeText(int code) => code switch
    {
        0 => "Clear sky",
        1 or 2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle",
        61 or 63 or 65 => "Rain",
        71 or 73 or 75 => "Snow",
        80 or 81 or 82 => "Rain showers",
        95 => "Thunderstorm",
        _ => "Weather code " + code
    };

    private void ShowReplayPage()
    {
        SetPage("GoOS Replay", "Capture screenshots and record clips");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "GoOS Replay", Foreground = Brush("#EEF2FF"), FontSize = 22, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = "Capture your GoOS screen. Video recording uses ffmpeg if installed on Windows.", Foreground = Brush("#9AA6D4"), Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });
        var status = new TextBlock { Text = _replayStatus, Foreground = Brush("#C9D5FF"), Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
        var row = new WrapPanel();

        row.Children.Add(ActionButton("Screenshot", (_, _) =>
        {
            try
            {
                var dir = ReplayDir();
                var file = Path.Combine(dir, "goos-screenshot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
                var dpi = VisualTreeHelper.GetDpi(this);
                var rtb = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(this);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(file)) enc.Save(fs);
                _replayStatus = "Screenshot saved: " + file;
                status.Text = _replayStatus;
                Notify("GoOS Replay", "Screenshot saved.", "📸");
            }
            catch (Exception ex) { status.Text = "Screenshot failed: " + ex.Message; }
        }, "#2563EB"));

        row.Children.Add(ActionButton("Start Recording", (_, _) =>
        {
            try
            {
                if (_replayFfmpeg != null && !_replayFfmpeg.HasExited) { status.Text = "Recording already running."; return; }
                var ffmpeg = FindFfmpeg();
                if (ffmpeg == null) { status.Text = "ffmpeg not found. Install ffmpeg or use Screenshot. Clips folder: " + ReplayDir(); return; }
                var dir = ReplayDir();
                var file = Path.Combine(dir, "goos-replay-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mp4");
                var psi = new ProcessStartInfo(ffmpeg, $"-y -f gdigrab -framerate 30 -i desktop \"{file}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true
                };
                _replayFfmpeg = Process.Start(psi);
                _replayStatus = "Recording to: " + file;
                status.Text = _replayStatus;
                Notify("GoOS Replay", "Recording started.", "⏺");
            }
            catch (Exception ex) { status.Text = "Recording failed: " + ex.Message; }
        }, "#DC2626"));

        row.Children.Add(ActionButton("Stop Recording", (_, _) =>
        {
            try
            {
                if (_replayFfmpeg == null || _replayFfmpeg.HasExited) { status.Text = "No active recording."; return; }
                try { _replayFfmpeg.StandardInput.WriteLine("q"); _replayFfmpeg.StandardInput.Flush(); } catch { try { _replayFfmpeg.Kill(true); } catch { } }
                _replayStatus = "Recording stopped. Check the Replay folder.";
                status.Text = _replayStatus;
                Notify("GoOS Replay", "Recording stopped.", "⏹");
            }
            catch (Exception ex) { status.Text = "Stop failed: " + ex.Message; }
        }, "#334155"));

        row.Children.Add(ActionButton("Open Replay Folder", (_, _) => Sys.Open(ReplayDir()), "#16A34A"));
        sp.Children.Add(row);
        sp.Children.Add(status);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }

    private static string? FindFfmpeg()
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo("where", "ffmpeg") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            if (p == null) return null;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(2000);
            var line = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return File.Exists(line) ? line : null;
        }
        catch { return null; }
    }

    private void ShowStoreReviews(string itemId, string itemName)
    {
        SetPage("Reviews - " + itemName, "GoSo Store reviews");
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "Reviews for " + itemName, Foreground = Brush("#EEF2FF"), FontSize = 20, FontWeight = FontWeights.SemiBold });
        var list = _extras.StoreReviews.Where(r => string.Equals(r.ItemId, itemId, StringComparison.OrdinalIgnoreCase)).ToList();
        var avg = list.Count > 0 ? list.Average(r => r.Stars) : 0;
        sp.Children.Add(new TextBlock { Text = list.Count == 0 ? "No reviews yet." : $"Average: {avg:0.0}/5 ({list.Count} review(s))", Foreground = Brush("#C9D5FF"), Margin = new Thickness(0, 4, 0, 10) });

        var nameBox = new TextBox { Width = 180, Text = _account?.Username ?? "Player", Margin = new Thickness(0, 0, 8, 8) };
        var starsBox = new ComboBox { Width = 90, Margin = new Thickness(0, 0, 8, 8) };
        foreach (var s in new[] { "5", "4", "3", "2", "1" }) starsBox.Items.Add(s);
        starsBox.SelectedIndex = 0;
        var textBox = new TextBox { Width = 420, Margin = new Thickness(0, 0, 8, 8) };
        var form = new WrapPanel();
        form.Children.Add(new StackPanel { Children = { new TextBlock { Text = "Name", Foreground = Brush("#A9B6E6"), FontSize = 12 }, nameBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(8,0,0,0), Children = { new TextBlock { Text = "Stars", Foreground = Brush("#A9B6E6"), FontSize = 12 }, starsBox } });
        form.Children.Add(new StackPanel { Margin = new Thickness(8,0,0,0), Children = { new TextBlock { Text = "Review", Foreground = Brush("#A9B6E6"), FontSize = 12 }, textBox } });
        sp.Children.Add(form);
        sp.Children.Add(ActionButton("Post Review", (_, _) =>
        {
            var txt = (textBox.Text ?? "").Trim();
            if (txt.Length < 2) { MessageBox.Show("Write a short review first."); return; }
            int stars = int.TryParse(starsBox.SelectedItem?.ToString(), out var sv) ? sv : 5;
            _extras.StoreReviews.Insert(0, new StoreReview { ItemId = itemId, Author = string.IsNullOrWhiteSpace(nameBox.Text) ? "Player" : nameBox.Text.Trim(), Stars = stars, Text = txt, Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            SaveExtras();
            ShowStoreReviews(itemId, itemName);
        }, "#7C3AED"));

        foreach (var r in list.Take(20))
        {
            var row = new Border { Background = Brush("#0F1735"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 10, 0, 0) };
            var rsp = new StackPanel();
            rsp.Children.Add(new TextBlock { Text = new string('★', Math.Clamp(r.Stars, 1, 5)) + new string('☆', 5 - Math.Clamp(r.Stars, 1, 5)) + "  " + r.Author, Foreground = Brush("#FDE68A"), FontWeight = FontWeights.SemiBold });
            rsp.Children.Add(new TextBlock { Text = r.Text, Foreground = Brush("#EEF2FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            rsp.Children.Add(new TextBlock { Text = r.Date, Foreground = Brush("#8A97C8"), FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
            row.Child = rsp;
            sp.Children.Add(row);
        }
        card.Child = sp;
        ContentPanel.Children.Add(card);
        ContentPanel.Children.Add(ActionButton("Back to Store", (_, _) => ShowGoSoStore(true), "#334155"));
    }

    private bool IsCatalogInstalled(string id) => _library.Any(x => string.Equals(x.CatalogId, id, StringComparison.OrdinalIgnoreCase));

    private void ShowStoreItemDetail(CatalogItem item)
    {
        SetPage("Store Item", item.Name);
        var card = new Border { Background = Brush("#141D42"), CornerRadius = new CornerRadius(14), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 12), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = item.Icon + " " + item.Name, Foreground = Brush("#EEF2FF"), FontSize = 26, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        sp.Children.Add(new TextBlock { Text = item.Category + " · " + item.Type + " · ★ " + item.Rating.ToString("0.0") + " · " + item.SizeMb + " MB", Foreground = Brush("#B4C0F0"), Margin = new Thickness(0, 6, 0, 6) });
        var price = item.Price > 0 ? "$" + item.Price.ToString("0.00") + " USD" : "Free";
        sp.Children.Add(new TextBlock { Text = "Price: " + price, Foreground = Brush("#FDE68A"), FontSize = 14, Margin = new Thickness(0, 0, 0, 10) });
        var desc = string.IsNullOrWhiteSpace(item.Description) ? "A GoOS " + item.Type + " from GoSo Store." : item.Description;
        sp.Children.Add(new TextBlock { Text = desc, Foreground = Brush("#D7E2FF"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });

        var actions = new WrapPanel();
        bool installed = IsCatalogInstalled(item.Id);
        bool paidOwned = item.Price <= 0 || _extras.OwnedPremium.Contains("catalog-" + item.Id);
        if (installed)
        {
            actions.Children.Add(ActionButton("Play / Open", (_, _) => { var g = _library.FirstOrDefault(x => x.CatalogId == item.Id); if (g != null) LaunchGame(g); }, "#16A34A"));
        }
        else if (paidOwned)
        {
            actions.Children.Add(ActionButton("Install", (_, _) => InstallCatalogItemNow(item), "#16A34A"));
        }
        else
        {
            actions.Children.Add(ActionButton("Buy with Stripe Checkout", async (_, _) => {
                var premiumLike = new PremiumItem { Id = "catalog-" + item.Id, Name = item.Name, Desc = desc, Icon = item.Icon, Price = item.Price, Currency = "usd" };
                await BuyWithStripeAsync(premiumLike);
                ShowStoreItemDetail(item);
            }, "#635BFF"));
            actions.Children.Add(ActionButton("I completed payment - Unlock & Install", (_, _) => {
                if (MessageBox.Show("Confirm you completed Stripe payment for " + item.Name + "? (Use this after successful checkout.)", "GoSo Store", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                var key = "catalog-" + item.Id;
                if (!_extras.OwnedPremium.Contains(key)) _extras.OwnedPremium.Add(key);
                SaveExtras();
                InstallCatalogItemNow(item);
            }, "#334155"));
        }
        actions.Children.Add(ActionButton("Reviews", (_, _) => ShowStoreReviews("catalog-" + item.Id, item.Name), "#7C3AED"));
        actions.Children.Add(ActionButton("Back to Store", (_, _) => ShowGoSoStore(true), "#334155"));
        sp.Children.Add(actions);
        card.Child = sp;
        ContentPanel.Children.Add(card);
    }
}

