using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GoOSConsoleApp;

// ===================== GoSo Store catalog (3000 games + 3000 apps) =====================
public class CatalogItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "game"; // "game" | "app"
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Publisher { get; set; } = "";
    public double Rating { get; set; }
    public int SizeMb { get; set; }
    public int Downloads { get; set; }
    public string Version { get; set; } = "1.0.0";
    public double Price { get; set; } = 0;
}

public static class GoSoCatalog
{
    public const int GamesCount = 3000;
    public const int AppsCount = 3000;

    private static List<CatalogItem>? _games;
    private static List<CatalogItem>? _apps;

    public static IReadOnlyList<CatalogItem> Games => _games ??= Build(true);
    public static IReadOnlyList<CatalogItem> Apps => _apps ??= Build(false);

    public static CatalogItem? Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return (id.StartsWith("game-") ? Games : Apps).FirstOrDefault(x => x.Id == id);
    }

    private static readonly string[] GamePrefixes = { "Neon","Shadow","Crystal","Turbo","Mega","Astro","Pixel","Cyber","Dragon","Robot","Frozen","Solar","Iron","Wild","Mystic","Quantum","Hyper","Retro","Thunder","Lunar","Blaze","Frost","Titan","Velvet","Echo","Prism","Vortex","Ember","Ocean","Skyline" };
    private static readonly string[] GameNouns = { "Drift","Runner","Arena","Legends","Quest","Odyssey","Racer","Warriors","Kingdom","Escape","Blaster","Puzzle","Tactics","Survival","Chronicles","Rivals","Strike","Sprint","Dungeon","Empire","Heroes","Frontier","Circuit","Assault","Saga" };
    private static readonly string[] GameSuffixes = { "", " 2", " Returns", " Ultra" };
    private static readonly string[] GameCategories = { "Action","Adventure","Racing","RPG","Puzzle","Sports","Strategy","Shooter","Platformer","Horror","Simulation","Fighting" };
    private static readonly string[] GameIcons = { "🎮","🚀","🏎","⚔","🧩","🏀","♟","🎯","🏃","👻","✈","🥊" };
    private static readonly string[] GameDesc =
    {
        "Fast-paced action adventure with explosive levels and boss fights.",
        "Explore a huge open world full of secrets and side quests.",
        "High-speed racing across neon cities and mountain tracks.",
        "Deep role-playing adventure with loot, skills and epic story.",
        "Clever brain-teasing puzzles for quick portable play sessions.",
        "Pick-up-and-play sports action with tournaments and challenges.",
        "Build, expand and defend your own strategy empire.",
        "Intense shooter with wave survival and upgradeable weapons.",
        "Precision platforming with creative stages and time trials.",
        "Spooky survival horror where every shadow moves.",
        "Relaxing simulation sandbox - build and manage your world.",
        "Head-to-head fighting with combos and special moves."
    };

    private static readonly string[] AppPrefixes = { "Go","Smart","Cloud","Pocket","Quick","Easy","Ultra","Micro","Mega","My","One","Pro","Neo","Daily","Bright","Swift","Simple","Prime","Snap","Zen","Flow","Pulse","Echo","Nova","Loop","Spark","Wave","Pixel","Tidy","Open" };
    private static readonly string[] AppNouns = { "Notes","Weather","Music","Photos","Chat","Mail","Maps","Calendar","Files","Camera","Clock","Fitness","News","Reader","Scanner","Recorder","Browser","Bank","Shop","Learn","Code","Draw","Paint","Radio","Podcast" };
    private static readonly string[] AppSuffixes = { "", " Pro", " Plus", " Cloud" };
    private static readonly string[] AppCategories = { "Productivity","Social","Media","Tools","Education","Lifestyle","Finance","Health","Photo","Utilities","Developer","Music" };
    private static readonly string[] AppIcons = { "📝","🌤","🎵","🖼","💬","✉","🗺","📅","📁","📷","⏰","💪","📰","📖","🔍","🎙","🌐","🏦","🛍","🎓","💻","🎨","🖌","📻","🎧" };
    private static readonly string[] AppDesc =
    {
        "Stay organized with fast notes, lists and reminders.",
        "Live forecast, radar and severe weather alerts.",
        "Your music library, playlists and streaming in one place.",
        "Browse, edit and back up your favourite photos.",
        "Private chat and group conversations in a clean layout.",
        "All your mail accounts in one simple inbox.",
        "Find places, plan routes and explore the world.",
        "Plan your week with events, tasks and reminders.",
        "Manage files, folders and storage on your device.",
        "Quick camera with filters, timer and gallery.",
        "Alarms, timers, stopwatch and world clock.",
        "Track workouts, steps, goals and healthy habits.",
        "Daily headlines from topics you actually follow.",
        "Read articles, books and feeds offline.",
        "Scan documents and QR codes in seconds.",
        "Record voice memos, meetings and ideas.",
        "Fast, private web browser for the GoOS frame.",
        "Track budgets, spending and savings goals.",
        "Shopping lists, deals and order tracking.",
        "Learn languages, skills and quick lessons daily.",
        "Write and test code snippets anywhere.",
        "Sketch ideas with brushes, layers and colours.",
        "Paint, doodle and edit images with ease.",
        "Listen to radio stations from around the world.",
        "Follow podcasts, subscribe and listen offline."
    };

    private static readonly string[] Publishers = { "GoSo Studios", "GoSo Softweres", "GoSo Interactive", "GoSo Play Labs", "GoSo Arcade", "GoSo Games" };

    private static List<CatalogItem> Build(bool games)
    {
        var list = new List<CatalogItem>(games ? GamesCount : AppsCount);
        var prefixes = games ? GamePrefixes : AppPrefixes;
        var nouns = games ? GameNouns : AppNouns;
        var suffixes = games ? GameSuffixes : AppSuffixes;
        var cats = games ? GameCategories : AppCategories;
        var icons = games ? GameIcons : AppIcons;
        var descs = games ? GameDesc : AppDesc;
        int perTier = prefixes.Length * nouns.Length;
        int total = perTier * suffixes.Length;
        total = Math.Min(total, games ? GamesCount : AppsCount);
        for (int i = 0; i < total; i++)
        {
            int tier = i / perTier;
            int rem = i % perTier;
            string prefix = prefixes[rem % prefixes.Length];
            string noun = nouns[(rem / prefixes.Length) % nouns.Length];
            string suffix = suffixes[tier % suffixes.Length];
            string name = prefix + " " + noun + suffix;
            int cat = (i * 7 + (games ? 3 : 5)) % cats.Length;
            var item = new CatalogItem
            {
                Id = (games ? "game-" : "app-") + (i + 1).ToString("0000"),
                Name = name,
                Type = games ? "game" : "app",
                Category = cats[cat],
                Description = descs[cat] + " v1." + (i % 10) + "." + (i % 7),
                Icon = icons[cat],
                Publisher = Publishers[(i * 3) % Publishers.Length],
                Rating = Math.Round(3.6 + ((i * 37) % 15) / 10.0, 1),
                SizeMb = (games ? 140 : 18) + (i * 53) % (games ? 820 : 240),
                Downloads = 1200 + (i * 7919) % 98000,
                Version = "1." + (i % 10) + "." + (i % 7)
            };
            // 2D games and all apps cost money (GoSo Store pricing)
            if (!games) item.Price = 0.99 + ((i % 9) * 0.5); // 2k apps paid
            else if (string.Equals(item.Category, "2D", StringComparison.OrdinalIgnoreCase) || string.Equals(item.Category, "Puzzle", StringComparison.OrdinalIgnoreCase) || string.Equals(item.Category, "Arcade", StringComparison.OrdinalIgnoreCase))
                item.Price = 0.99 + ((i % 7) * 0.5);
            list.Add(item);
        }
        return list;
    }
}

public class StoreState
{
    public List<string> InstalledIds { get; set; } = new();
    public List<string> WishlistIds { get; set; } = new();
}

// ===================== Accounts (local GoSo Accounts with real sign in/up) =====================
public static class AccountStore
{
    public static string HashPassword(string password, string salt)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(salt + ":" + password));
        return Convert.ToHexString(bytes);
    }

    public static string NewSalt() => Guid.NewGuid().ToString("N");

    public static List<GoSoAccount> Load(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
                return JsonSerializer.Deserialize<List<GoSoAccount>>(System.IO.File.ReadAllText(path)) ?? new List<GoSoAccount>();
        }
        catch { }
        return new List<GoSoAccount>();
    }

    public static void Save(string path, List<GoSoAccount> accounts)
    {
        try { System.IO.File.WriteAllText(path, JsonSerializer.Serialize(accounts, new JsonSerializerOptions { WriteIndented = true })); } catch { }
    }
}

// ===================== Software Update API client =====================
public class UpdateManifest
{
    public string Version { get; set; } = "";
    public string Channel { get; set; } = "stable";
    public string Notes { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string PublishedAt { get; set; } = "";
    public bool Mandatory { get; set; }
}

public class UpdateCheckResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
    public UpdateManifest? Manifest { get; set; }
    public string Source { get; set; } = "";
}

public static class UpdateService
{
    public static int CompareVersions(string a, string b)
    {
        static int[] Parts(string v) => (v ?? "").TrimStart('v', 'V').Split('-', '+')[0].Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        var pa = Parts(a); var pb = Parts(b);
        int len = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    public static async Task<UpdateCheckResult> CheckAsync(string apiUrl, string rootDir, string channel = "stable", CancellationToken ct = default)
    {
        var errors = new List<string>();
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        if (!string.IsNullOrWhiteSpace(apiUrl) && (apiUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || apiUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                var url = apiUrl;
                if (!url.Contains("channel=", StringComparison.OrdinalIgnoreCase)) url += (url.Contains('?') ? "&" : "?") + "channel=" + Uri.EscapeDataString(channel ?? "stable");
                var json = await http.GetStringAsync(url, ct).ConfigureAwait(false);
                var m = JsonSerializer.Deserialize<UpdateManifest>(json, opts);
                if (m != null && !string.IsNullOrWhiteSpace(m.Version))
                    return new UpdateCheckResult { Ok = true, Manifest = m, Source = url, Message = "Manifest received from GoOS Software Update API." };
                errors.Add("Update API returned an empty manifest.");
            }
            catch (Exception ex) { errors.Add("Update API (" + apiUrl + "): " + ex.Message); }
        }

        // local fallback: <root>\update\software-update.json
        foreach (var local in new[] { System.IO.Path.Combine(rootDir, "update", "software-update.json"), System.IO.Path.Combine(rootDir, "update", "update.json") })
        {
            try
            {
                if (System.IO.File.Exists(local))
                {
                    var m = JsonSerializer.Deserialize<UpdateManifest>(System.IO.File.ReadAllText(local), opts);
                    if (m != null && !string.IsNullOrWhiteSpace(m.Version))
                        return new UpdateCheckResult { Ok = true, Manifest = m, Source = local, Message = "Manifest loaded from local update file." };
                }
            }
            catch (Exception ex) { errors.Add(local + ": " + ex.Message); }
        }
        return new UpdateCheckResult { Ok = false, Message = errors.Count > 0 ? string.Join(" | ", errors) : "No update API URL configured and no local update manifest found." };
    }
}
