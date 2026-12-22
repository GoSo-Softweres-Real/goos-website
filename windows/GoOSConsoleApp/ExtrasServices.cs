using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GoOSConsoleApp;

// ===================== persistent extras state (data\extras.json) =====================
public class TabGroupDef
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#2563EB";
}

public class DesktopFolder { public string Name { get; set; } = "Folder"; public List<string> AppIds { get; set; } = new(); }
public class WindowTabState
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Group { get; set; } = "";
    public bool Minimized { get; set; }
    public bool Maximized { get; set; }
    public string Target { get; set; } = "";
}

public class WalletTx
{
    public string Id { get; set; } = "";
    public string Description { get; set; } = "";
    public double Amount { get; set; }
    public string Date { get; set; } = "";
    public string Kind { get; set; } = "credit"; // credit | debit | topup
    public string Method { get; set; } = "";
}

public class ExtrasState
{
    public bool OfflineMode { get; set; } = false;
    public bool FaceLockEnabled { get; set; } = false;
    public bool FingerprintLockEnabled { get; set; } = false;
    public string LockPin { get; set; } = "";
    public string PreferredPaymentMethod { get; set; } = "GoSo Pay";
    public int BrightnessLevel { get; set; } = 100;
    public bool SoundEnabled { get; set; } = true;
    public bool AirplaneMode { get; set; }
    public bool AutoRotate { get; set; }
    public bool ShowTabBar { get; set; } = true;
    public bool LockPinEnabled { get; set; }
   public bool LockPinIsPassword { get; set; }
    public bool CloudSoftEnabled { get; set; } = true;
    public string CloudSoftFolder { get; set; } = "";
    public string CloudSoftLastSync { get; set; } = "";
    public string AntiSoftLastScan { get; set; } = "";
    public bool GamingPerfMode { get; set; } = true;
    public List<WindowTabState> Tabs { get; set; } = new();
    public List<TabGroupDef> Groups { get; set; } = new()
    {
        new TabGroupDef { Name = "Work", Color = "#2563EB" },
        new TabGroupDef { Name = "Games", Color = "#9333EA" },
        new TabGroupDef { Name = "Social", Color = "#EC4899" }
    };
    public double WalletBalance { get; set; } = 25.00;
    public List<WalletTx> WalletHistory { get; set; } = new();
    public List<string> OwnedPremium { get; set; } = new();
    public bool HotspotOn { get; set; }
    public int Rotation { get; set; }
    public bool FirstBootSoundPlayed { get; set; }
    public bool WifiWasConnected { get; set; }
    public bool NotifiedLowBattery { get; set; }
    public string LastSeenVersion { get; set; } = "";
    public string StripePublishableKey { get; set; } = ""; // pk_test... (public). Never store secret keys.
    public string PaymentApiUrl { get; set; } = "https://goso-pay.goso-pay.workers.dev"; // Cloudflare Worker base URL (GoOS payments)
    public string StripePaymentLink { get; set; } = "https://buy.stripe.com/test_4gM3cu1JX3wA9rycfl8bS01";
    public string WallpaperName { get; set; } = "GoOS Wave";
    public List<DesktopFolder> DesktopFolders { get; set; } = new(); // Stripe Payment Link (simple no-backend option)
    public string CursorStyle { get; set; } = "GoOS";
    public string GamingGoPlan { get; set; } = "Free";
    public List<string> FamilyMembers { get; set; } = new();
    public bool FamilyKidSafe { get; set; }
    public bool FamilyRequirePinForPurchases { get; set; }
    public string WeatherLocation { get; set; } = "New York";
    public List<StoreReview> StoreReviews { get; set; } = new();
    public string WalletCardName { get; set; } = "";
    public string WalletCardLast4 { get; set; } = "";
    public string LastStripeSessionId { get; set; } = "";
    public string LastStripeSessionItemId { get; set; } = "";
    public List<AppFolderGroup> AppGroups { get; set; } = new(); // Start menu / launcher app groups
    public List<GameCollection> GameCollections { get; set; } = new(); // gaming console collections
    public bool WirelessChargingEnabled { get; set; } = true;
    public string LastCameraPhoto { get; set; } = "";
    public string DeviceName { get; set; } = Environment.MachineName;
    public string DeviceLocation { get; set; } = "";
    public string BuildChannel { get; set; } = "Stable"; // Stable, Beta, Nightly
    public string OemBrand { get; set; } = "GoSo Softwere's"; // GoSo Softwere's, HP, ASUS, Microsoft, Google, Sony, Nokia
    public string TaskbarAccent { get; set; } = "#E6EAF2FF";
    public string UiTheme { get; set; } = "GoOS Blue";
    public bool VrHeadsetEnabled { get; set; } = false;
    public int GoSoRewardsPoints { get; set; } = 0;
    public bool ControllerOskEnabled { get; set; } = true;
}

public class AppFolderGroup
{
    public string Name { get; set; } = "New Group";
    public List<string> AppIds { get; set; } = new();
}

public class GameCollection
{
    public string Name { get; set; } = "New Collection";
    public List<string> GameNames { get; set; } = new();
}

public class StoreReview
{
    public string ItemId { get; set; } = "";
    public string Author { get; set; } = "";
    public int Stars { get; set; } = 5;
    public string Text { get; set; } = "";
    public string Date { get; set; } = "";
}

public class PremiumItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Desc { get; set; } = "";
    public string Icon { get; set; } = "";
    public double Price { get; set; }
    public string Currency { get; set; } = "usd";
    public string StripeProductId { get; set; } = "";
    public string StripePriceId { get; set; } = "";
    public string PaymentLink { get; set; } = "";
}

public static class PremiumStore
{
    public static readonly PremiumItem[] Items =
    {
        new() { Id = "premium-001", Name = "Quantum Drift Deluxe", Desc = "4K remaster + Season Pass + 12 cars", Icon = "ðŸš€", Price = 9.99 },
        new() { Id = "premium-002", Name = "Neon Drift 3D - Ultimate", Desc = "All tracks, skins and night mode", Icon = "ðŸŽ", Price = 4.99 },
        new() { Id = "premium-003", Name = "GoOS Creator Bundle", Desc = "Dev Kit Pro templates + priority publishing", Icon = "ðŸ› ", Price = 7.99 },
        new() { Id = "premium-004", Name = "Cloud Saves 1 Year", Desc = "Sync your GoOS library across consoles", Icon = "â˜", Price = 3.99 },
        new() { Id = "premium-005", Name = "GoGaming Mode Plus", Desc = "Extra boost profiles + game boost presets", Icon = "âš¡", Price = 2.99 },
        new() { Id = "premium-006", Name = "Space Arena 3D - Nova Pack", Desc = "New arenas, bosses and co-op mode", Icon = "ðŸŒŒ", Price = 4.99 },
        new() { Id = "goso-store-aud-399", Name = "GoSo Store Item", Desc = "GoOS / GoSo Store paid app or game (Stripe test product)", Icon = "🛍️", Price = 3.99, Currency = "aud", StripeProductId = "prod_Vqydv9E8QuVFam", StripePriceId = "price_1UpGfvBbIdAMEEunNSjOquM2", PaymentLink = "https://buy.stripe.com/test_4gM3cu1JX3wA9rycfl8bS01" },
        new() { Id = "game-neon-drift-2d", Name = "Neon Drift 2D", Desc = "GoSo Store 2D game (Stripe test)", Icon = "🏎️", Price = 2.99, Currency = "aud", StripeProductId = "prod_VqzJmeubVlKDYD", StripePriceId = "price_1UpHKyBbIdAMEEunHeI3WLZI", PaymentLink = "https://buy.stripe.com/test_eVqbJ00FTgjm5bient8bS02" },
        new() { Id = "game-space-arena-2d", Name = "Space Arena 2D", Desc = "GoSo Store 2D game (Stripe test)", Icon = "🚀", Price = 3.99, Currency = "aud", StripeProductId = "prod_VqzKde2z37xaLI", StripePriceId = "price_1UpHLhBbIdAMEEunkXnTf0Ng", PaymentLink = "https://buy.stripe.com/test_3cI8wOgER6IM1Z63IP8bS03" },
        new() { Id = "game-puzzle-quest-2d", Name = "Puzzle Quest 2D", Desc = "GoSo Store 2D game (Stripe test)", Icon = "🧩", Price = 1.99, Currency = "aud", StripeProductId = "prod_VqzKzqzfFJqhYf", StripePriceId = "price_1UpHMVBbIdAMEEunqoOE19YL", PaymentLink = "https://buy.stripe.com/test_14AeVccoB1os0V27Z58bS04" },
        new() { Id = "game-retro-racer-2d", Name = "Retro Racer 2D", Desc = "GoSo Store 2D game (Stripe test)", Icon = "🏁", Price = 2.49, Currency = "aud", StripeProductId = "prod_VqzLc9AAgKAWsU", StripePriceId = "price_1UpHN6BbIdAMEEunpgxaY2vh", PaymentLink = "https://buy.stripe.com/test_5kQbJ0bkx7MQ47e0wD8bS05" },
        new() { Id = "game-cyber-runner-2d", Name = "Cyber Runner 2D", Desc = "GoSo Store 2D game (Stripe test)", Icon = "🤖", Price = 4.99, Currency = "aud", StripeProductId = "prod_VqzMtT1ArYMMqz", StripePriceId = "price_1UpHNjBbIdAMEEunSK7Bu1uo", PaymentLink = "https://buy.stripe.com/test_3cIbJ0gER8QU0V21AH8bS06" },
        new() { Id = "app-goso-notes-pro", Name = "GoSo Notes Pro", Desc = "GoSo Store app (Stripe test)", Icon = "📝", Price = 1.99, Currency = "aud", StripeProductId = "prod_VqzMQDTaVQhW5r", StripePriceId = "price_1UpHOMBbIdAMEEunOEBA2czV", PaymentLink = "https://buy.stripe.com/test_eVq9ASfAN0kobzG9398bS07" },
        new() { Id = "app-goso-paint-pro", Name = "GoSo Paint Pro", Desc = "GoSo Store app (Stripe test)", Icon = "🎨", Price = 2.99, Currency = "aud", StripeProductId = "prod_VqzNOlQ90uk9d2", StripePriceId = "price_1UpHP4BbIdAMEEunjBdVboWx", PaymentLink = "https://buy.stripe.com/test_fZubJ0ewJ4AE0V2gvB8bS08" },
        new() { Id = "app-goso-music-pro", Name = "GoSo Music Pro", Desc = "GoSo Store app (Stripe test)", Icon = "🎵", Price = 3.99, Currency = "aud", StripeProductId = "prod_VqzO5h7ePjpT7U", StripePriceId = "price_1UpHPvBbIdAMEEungan8SRMK", PaymentLink = "https://buy.stripe.com/test_3cIfZggER6IM1Z6ent8bS09" },
        new() { Id = "app-goso-video-pro", Name = "GoSo Video Pro", Desc = "GoSo Store app (Stripe test)", Icon = "🎬", Price = 4.99, Currency = "aud", StripeProductId = "prod_VqzPOST6OPZ6Aq", StripePriceId = "price_1UpHQaBbIdAMEEuni263iffa", PaymentLink = "https://buy.stripe.com/test_9B614m88lc365bi0wD8bS0a" },
        new() { Id = "app-goso-files-pro", Name = "GoSo Files Pro", Desc = "GoSo Store app (Stripe test)", Icon = "📁", Price = 1.49, Currency = "aud", StripeProductId = "prod_VqzP1c1zmGVXrh", StripePriceId = "price_1UpHRBBbIdAMEEunkXFk2IKW", PaymentLink = "https://buy.stripe.com/test_3cIdR8gER0ko5bicfl8bS0b" },
    };
    public static PremiumItem? Find(string id) => Items.FirstOrDefault(x => x.Id == id);
}

// ===================== small process helper =====================
public static class Sys
{
    public static string Run(string file, string args, int timeoutMs = 10000)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            var so = p.StandardOutput.ReadToEndAsync();
            var se = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return ""; }
            var o = so.GetAwaiter().GetResult();
            var e = se.GetAwaiter().GetResult();
            return string.IsNullOrWhiteSpace(o) ? e : o + (string.IsNullOrWhiteSpace(e) ? "" : "\n" + e);
        }
        catch { return ""; }
    }

    public static string PowerShell(string script, int timeoutMs = 15000)
        => Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"", timeoutMs);

    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    public static string FmtSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024 / 1024).ToString("0.0") + " GB";
        if (bytes >= 1024L * 1024) return (bytes / 1024.0 / 1024).ToString("0.0") + " MB";
        if (bytes >= 1024) return (bytes / 1024.0).ToString("0") + " KB";
        return bytes + " B";
    }
}

// ===================== sound effects (synthesised WAV, winmm PlaySound) =====================
public enum GoSound { Startup, Click, Toggle, Notify, Error, Unlock, Purchase, Shutdown, Lock }

public static class SoundService
{
    [DllImport("winmm.dll", SetLastError = true)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);
    private const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_MEMORY = 0x0004;

    private static readonly Dictionary<GoSound, byte[]> _cache = new();
    private static readonly List<GCHandle> _pinned = new();
    public static bool Enabled { get; set; } = true;

    public static byte[] GetWav(GoSound s)
    {
        if (_cache.TryGetValue(s, out var w)) return w;
        byte[] data = s switch
        {
            GoSound.Startup => Synth(new[] { (523.25, 0.00, 0.22, 0.55), (659.25, 0.12, 0.22, 0.55), (783.99, 0.24, 0.24, 0.6), (1046.5, 0.38, 0.5, 0.65), (1318.5, 0.5, 0.45, 0.4), (1568.0, 0.62, 0.5, 0.35) }, "bell"),
            GoSound.Click => Synth(new[] { (1250.0, 0.0, 0.035, 0.22) }, "sine"),
            GoSound.Toggle => Synth(new[] { (740.0, 0.0, 0.04, 0.3), (1100.0, 0.035, 0.05, 0.3) }, "sine"),
            GoSound.Notify => Synth(new[] { (1318.5, 0.0, 0.12, 0.4), (1760.0, 0.1, 0.28, 0.45) }, "bell"),
            GoSound.Error => Synth(new[] { (220.0, 0.0, 0.13, 0.4), (174.6, 0.12, 0.2, 0.4) }, "square"),
            GoSound.Unlock => Synth(new[] { (659.25, 0.0, 0.1, 0.4), (880.0, 0.08, 0.1, 0.4), (1318.5, 0.16, 0.25, 0.45) }, "bell"),
            GoSound.Lock => Synth(new[] { (880.0, 0.0, 0.09, 0.35), (659.25, 0.08, 0.1, 0.35), (440.0, 0.16, 0.2, 0.4) }, "bell"),
            GoSound.Purchase => Synth(new[] { (987.77, 0.0, 0.09, 0.4), (1318.5, 0.07, 0.09, 0.42), (1760.0, 0.14, 0.32, 0.5), (2637.0, 0.22, 0.25, 0.22) }, "bell"),
            GoSound.Shutdown => Synth(new[] { (783.99, 0.0, 0.16, 0.4), (659.25, 0.14, 0.16, 0.4), (523.25, 0.28, 0.2, 0.4), (392.0, 0.44, 0.45, 0.45) }, "bell"),
            _ => Array.Empty<byte>()
        };
        _cache[s] = data;
        return data;
    }

    public static void Play(GoSound s)
    {
        if (!Enabled) return;
        try
        {
            var wav = GetWav(s);
            if (wav.Length == 0) return;
            var h = GCHandle.Alloc(wav, GCHandleType.Pinned);
            _pinned.Add(h);
            if (_pinned.Count > 12) { try { _pinned[0].Free(); } catch { } _pinned.RemoveAt(0); }
            PlaySound(h.AddrOfPinnedObject(), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
        }
        catch { }
    }

    // simple additive synth -> 16-bit mono PCM WAV in memory
    private static byte[] Synth((double freq, double start, double dur, double vol)[] notes, string wave, int rate = 22050)
    {
        double total = notes.Max(n => n.start + n.dur) + 0.08;
        int count = (int)(total * rate);
        var buf = new double[count];
        foreach (var n in notes)
        {
            int s0 = (int)(n.start * rate);
            int len = (int)(n.dur * rate);
            for (int i = 0; i < len && s0 + i < count; i++)
            {
                double t = (double)i / rate;
                double p = 2 * Math.PI * n.freq * t;
                double env = Math.Min(1.0, t / 0.008) * Math.Exp(-t / (n.dur * 0.45));
                double v = wave == "bell"
                    ? Math.Sin(p) * 0.72 + Math.Sin(2 * p) * 0.22 * Math.Exp(-t * 9) + Math.Sin(3 * p) * 0.1 * Math.Exp(-t * 14)
                    : wave == "square"
                        ? Math.Sign(Math.Sin(p)) * 0.55 + Math.Sin(p) * 0.3
                        : Math.Sin(p);
                buf[s0 + i] += v * env * n.vol;
            }
        }
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        int dataLen = count * 2;
        bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + dataLen); bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
        bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(dataLen);
        for (int i = 0; i < count; i++)
        {
            double v = Math.Tanh(buf[i] * 1.1) * 0.82;
            bw.Write((short)(v * short.MaxValue));
        }
        bw.Flush();
        return ms.ToArray();
    }
}

// ===================== system volume (Core Audio) =====================
public static class VolumeService
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out int pdwState);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int GetChannelCount(out uint pnChannelCount);
        [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig] int GetMute(out bool pbMute);
    }

    private static IAudioEndpointVolume? Endpoint()
    {
        try
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (en.GetDefaultAudioEndpoint(0, 0, out var dev) != 0 || dev == null) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out var obj) != 0) return null;
            return obj as IAudioEndpointVolume;
        }
        catch { return null; }
    }

    public static (int Percent, bool Muted) GetState()
    {
        try
        {
            var ep = Endpoint();
            if (ep == null) return (50, false);
            ep.GetMasterVolumeLevelScalar(out var v);
            ep.GetMute(out var m);
            return ((int)Math.Round(v * 100), m);
        }
        catch { return (50, false); }
    }

    public static bool SetPercent(int percent)
    {
        try
        {
            var ep = Endpoint();
            if (ep == null) return false;
            percent = Math.Max(0, Math.Min(100, percent));
            var g = Guid.Empty;
            ep.SetMasterVolumeLevelScalar(percent / 100f, ref g);
            return true;
        }
        catch { return false; }
    }

    public static bool SetMuted(bool muted)
    {
        try
        {
            var ep = Endpoint();
            if (ep == null) return false;
            var g = Guid.Empty;
            ep.SetMute(muted, ref g);
            return true;
        }
        catch { return false; }
    }
}

// ===================== network extras: hotspot, rotation =====================
public static class NetworkExtras
{
    public static (bool Ok, string Message) SetHotspot(bool enable, string ssid = "GoOS-Hotspot", string key = "goos12345")
    {
        if (enable)
        {
            Sys.Run("netsh", "wlan set hostednetwork mode=allow ssid=\"" + ssid + "\" key=\"" + key + "\" keyUsage=persistent", 8000);
            var out2 = Sys.Run("netsh", "wlan start hostednetwork", 12000);
            if (out2.Contains("started", StringComparison.OrdinalIgnoreCase))
                return (true, "Mobile hotspot \"" + ssid + "\" started. Password: " + key);
            Sys.Open("ms-settings:network-mobilehotspot");
            var detail = (out2 ?? "").Trim();
            if (detail.Length > 160) detail = detail.Substring(0, 160);
            return (false, "This Wi-Fi adapter cannot host a GoOS hotspot directly. Opened Windows Mobile Hotspot settings instead." + (detail.Length > 0 ? " (" + detail + ")" : ""));
        }
        Sys.Run("netsh", "wlan stop hostednetwork", 8000);
        return (true, "Mobile hotspot stopped.");
    }
}

public static class DisplayExtras
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string? deviceName, ref DEVMODE devMode, IntPtr hwnd, uint flags, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT lprcMonitor, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    public static int MonitorCount()
    {
        int n = 0;
        try { EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref RECT r, IntPtr d) => { n++; return true; }, IntPtr.Zero); } catch { }
        return Math.Max(1, n);
    }

    public static (bool Ok, string Message) Rotate(int degrees)
    {
        try
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(null, -1, ref dm)) return (false, "Could not read the current display mode.");
            int orientation = degrees == 90 ? 1 : degrees == 180 ? 2 : degrees == 270 ? 3 : 0;
            bool swapNow = dm.dmDisplayOrientation == 1 || dm.dmDisplayOrientation == 3;
            bool swapNew = orientation == 1 || orientation == 3;
            int w = dm.dmPelsWidth, h = dm.dmPelsHeight;
            if (swapNow) (w, h) = (h, w);            // normalize to landscape base
            if (swapNew) (w, h) = (h, w);
            dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayOrientation = orientation;
            dm.dmFields = 0x80000 | 0x100000 | 0x80; // DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYORIENTATION
            int res = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, 1, IntPtr.Zero);
            return res == 0 ? (true, "Screen rotated to " + degrees + "Â°.") : (false, "This display driver does not support rotation (" + res + "). Rotation works on tablets, convertibles and drivers that support it.");
        }
        catch (Exception ex) { return (false, "Rotation failed: " + ex.Message); }
    }
}

// ===================== printers / usb / displays / drivers =====================
public class PrinterInfo { public string Name { get; set; } = ""; public string Driver { get; set; } = ""; public string Status { get; set; } = ""; public bool Default { get; set; } public string Port { get; set; } = ""; }
public class UsbDeviceInfo { public string Name { get; set; } = ""; public string Status { get; set; } = ""; }
public class GpuInfo { public string Name { get; set; } = ""; public int Width { get; set; } public int Height { get; set; } }
public class ProblemDeviceInfo { public string Name { get; set; } = ""; public string Class { get; set; } = ""; public string InstanceId { get; set; } = ""; }
public class WindowsAppInfo { public string Name { get; set; } = ""; public string Path { get; set; } = ""; public string Folder { get; set; } = ""; }

public static class DeviceExtras
{
    private static JsonElement? ParseJson(string raw)
    {
        try
        {
            var t = (raw ?? "").Trim();
            int i = t.IndexOfAny(new[] { '[', '{' });
            if (i < 0) return null;
            using var doc = JsonDocument.Parse(t.Substring(i));
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    private static IEnumerable<JsonElement> Items(JsonElement? el)
    {
        if (el == null) yield break;
        if (el.Value.ValueKind == JsonValueKind.Array) { foreach (var x in el.Value.EnumerateArray()) yield return x; }
        else if (el.Value.ValueKind == JsonValueKind.Object) yield return el.Value;
    }

    private static string Str(JsonElement el, string prop)
    {
        foreach (var p in el.EnumerateObject())
            if (string.Equals(p.Name, prop, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        return "";
    }

    public static List<PrinterInfo> GetPrinters()
    {
        var list = new List<PrinterInfo>();
        var raw = Sys.PowerShell("Get-CimInstance Win32_Printer | Select-Object Name,DriverName,PrinterStatus,Default,PortName | ConvertTo-Json -Compress", 15000);
        foreach (var el in Items(ParseJson(raw)))
        {
            var n = Str(el, "Name");
            if (n.Length == 0) continue;
            list.Add(new PrinterInfo { Name = n, Driver = Str(el, "DriverName"), Status = Str(el, "PrinterStatus"), Port = Str(el, "PortName"), Default = Str(el, "Default").Equals("True", StringComparison.OrdinalIgnoreCase) });
        }
        return list.OrderByDescending(p => p.Default).ThenBy(p => p.Name).ToList();
    }

    public static string PrintTestPage()
    {
        var raw = Sys.PowerShell("$p = Get-CimInstance Win32_Printer -Filter \"Default=TRUE\" | Select-Object -First 1; if(-not $p){ 'No default printer' } else { $r = Invoke-CimMethod -InputObject $p -MethodName PrintTestPage; if($r.ReturnValue -eq 0){ 'Test page sent to ' + $p.Name } else { 'Print test failed (' + $r.ReturnValue + ')' } }", 15000);
        return string.IsNullOrWhiteSpace(raw) ? "Could not send a test page." : raw.Trim();
    }

    public static List<UsbDeviceInfo> GetUsbDevices(int max = 16)
    {
        var list = new List<UsbDeviceInfo>();
        var raw = Sys.PowerShell("Get-PnpDevice -PresentOnly -Class USB -ErrorAction SilentlyContinue | Select-Object -First 30 FriendlyName,Status | ConvertTo-Json -Compress", 15000);
        foreach (var el in Items(ParseJson(raw)))
        {
            var n = Str(el, "FriendlyName");
            if (n.Length == 0) continue;
            list.Add(new UsbDeviceInfo { Name = n, Status = Str(el, "Status") });
            if (list.Count >= max) break;
        }
        return list;
    }

    public static List<GpuInfo> GetDisplays()
    {
        var list = new List<GpuInfo>();
        var raw = Sys.PowerShell("Get-CimInstance Win32_VideoController | Select-Object Name,CurrentHorizontalResolution,CurrentVerticalResolution | ConvertTo-Json -Compress", 12000);
        foreach (var el in Items(ParseJson(raw)))
        {
            var n = Str(el, "Name");
            if (n.Length == 0) continue;
            int.TryParse(Str(el, "CurrentHorizontalResolution"), out var w);
            int.TryParse(Str(el, "CurrentVerticalResolution"), out var h);
            list.Add(new GpuInfo { Name = n, Width = w, Height = h });
        }
        return list;
    }

    public static List<ProblemDeviceInfo> GetProblemDevices()
    {
        var list = new List<ProblemDeviceInfo>();
        var raw = Sys.PowerShell("Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Error' } | Select-Object -First 25 FriendlyName,Class,InstanceId | ConvertTo-Json -Compress", 18000);
        foreach (var el in Items(ParseJson(raw)))
        {
            var n = Str(el, "FriendlyName");
            list.Add(new ProblemDeviceInfo { Name = n.Length == 0 ? "Unknown device" : n, Class = Str(el, "Class"), InstanceId = Str(el, "InstanceId") });
        }
        return list;
    }

    public static bool ScanHardware() { try { Sys.Run("pnputil", "/scan-devices", 15000); return true; } catch { return false; } }

    public static (bool Ok, string Message) SwitchDisplay(string mode)
    {
        try
        {
            var arg = mode == "extend" ? "/extend" : mode == "duplicate" ? "/clone" : mode == "second" ? "/external" : "/internal";
            Process.Start(new ProcessStartInfo("DisplaySwitch.exe", arg) { UseShellExecute = false, CreateNoWindow = true });
            return (true, "Display mode switched: " + mode + ".");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public static List<(string Letter, string Label, long TotalGb, long FreeGb)> GetRemovableDrives()
    {
        var list = new List<(string, string, long, long)>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Removable) continue;
                    list.Add((d.Name.TrimEnd('\\'), d.VolumeLabel, (long)(d.TotalSize / 1024.0 / 1024 / 1024), (long)(d.AvailableFreeSpace / 1024.0 / 1024 / 1024)));
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    public static List<WindowsAppInfo> GetWindowsApps(int max = 220)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<WindowsAppInfo>();
        var roots = new List<(string Dir, string Label)>();
        try
        {
            var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            var user = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (!string.IsNullOrEmpty(common)) roots.Add((common, "All users"));
            if (!string.IsNullOrEmpty(user)) roots.Add((user, "This PC"));
        }
        catch { }
        foreach (var (dir, label) in roots)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileNameWithoutExtension(f);
                    if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!seen.Add(name)) continue;
                    var rel = Path.GetRelativePath(dir, f);
                    var folder = Path.GetDirectoryName(rel) ?? "";
                    if (folder.Length == 0) folder = label;
                    list.Add(new WindowsAppInfo { Name = name, Path = f, Folder = folder });
                    if (list.Count >= max) return list;
                }
            }
            catch { }
        }
        return list;
    }

    public static void LaunchWindowsApp(WindowsAppInfo app)
    {
        try { if (File.Exists(app.Path)) Process.Start(new ProcessStartInfo(app.Path) { UseShellExecute = true }); } catch { }
    }
}

// ===================== Android support =====================
public class AndroidSupportInfo
{
    public string AdbPath { get; set; } = "";
    public bool HasWsa { get; set; }
    public List<(string Name, string Exe)> Emulators { get; set; } = new();
    public string Summary { get; set; } = "";
}

public static class AndroidExtras
{
    public static AndroidSupportInfo Detect()
    {
        var info = new AndroidSupportInfo();
        // adb
        var adbCandidates = new List<string>();
        try
        {
            var where = Sys.Run("where", "adb.exe", 4000);
            foreach (var l in where.Split('\n')) { var s = l.Trim(); if (s.Length > 0 && File.Exists(s)) adbCandidates.Add(s); }
        }
        catch { }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        adbCandidates.Add(Path.Combine(local, "Android", "Sdk", "platform-tools", "adb.exe"));
        adbCandidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nox", "bin", "nox_adb.exe"));
        if (!string.IsNullOrEmpty(local)) adbCandidates.Add(Path.Combine(local, "Android", "Sdk", "platform-tools", "adb.exe"));
        info.AdbPath = adbCandidates.FirstOrDefault(File.Exists) ?? "";

        // WSA (Windows Subsystem for Android) / Google Play Games on PC
        try
        {
            var wsa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            info.HasWsa = Directory.Exists(wsa) && Directory.EnumerateDirectories(wsa, "*WindowsSubsystemForAndroid*").Any()
                          || Directory.Exists(Path.Combine(local, "Microsoft", "WindowsApps", "MicrosoftCorporationII.WindowsSubsystemForAndroid_8wekyb3d8bbwe"));
        }
        catch { info.HasWsa = false; }

        // common emulators
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var cands = new (string Name, string[] Paths)[]
        {
            ("BlueStacks 5", new[] { Path.Combine(pf, "BlueStacks_nxt", "HD-Player.exe"), Path.Combine(pf86, "BlueStacks_nxt", "HD-Player.exe") }),
            ("LDPlayer", new[] { Path.Combine(pf, "LDPlayer", "LDPlayer9", "ldplayer.exe"), Path.Combine(pf86, "LDPlayer", "LDPlayer9", "ldplayer.exe"), Path.Combine(pf, "LDPlayer", "LDPlayer9", "dnplayer.exe") }),
            ("NoxPlayer", new[] { Path.Combine(pf, "Nox", "bin", "Nox.exe"), Path.Combine(pf86, "Nox", "bin", "Nox.exe") }),
            ("MEmu", new[] { Path.Combine(pf, "Microvirt", "MEmu", "MEmu.exe"), Path.Combine(pf86, "Microvirt", "MEmu", "MEmu.exe") }),
            ("Google Play Games", new[] { Path.Combine(pf, "Google", "Play Games", "Bootstrapper.exe"), Path.Combine(local, "Google", "PlayGamesServices", "Bootstrapper.exe") }),
        };
        foreach (var (name, paths) in cands)
        {
            var exe = paths.FirstOrDefault(File.Exists);
            if (exe != null) info.Emulators.Add((name, exe));
        }
        var parts = new List<string>();
        if (info.AdbPath.Length > 0) parts.Add("ADB ready");
        if (info.Emulators.Count > 0) parts.Add(info.Emulators.Count + " Android emulator(s)");
        if (info.HasWsa) parts.Add("Windows Subsystem for Android");
        info.Summary = parts.Count > 0 ? string.Join("  -  ", parts) : "No Android runtime found yet";
        return info;
    }

    public static (bool Ok, string Message) InstallApk(string apkPath, AndroidSupportInfo info)
    {
        if (string.IsNullOrWhiteSpace(apkPath) || !File.Exists(apkPath)) return (false, "APK file not found.");
        if (info.AdbPath.Length > 0)
        {
            var raw = Sys.Run(info.AdbPath, "install -r \"" + apkPath + "\"", 90000);
            var ok = raw.Contains("Success", StringComparison.OrdinalIgnoreCase);
            return (ok, ok ? "APK installed: " + Path.GetFileName(apkPath) : "ADB install failed: " + raw.Trim());
        }
        // try opening with whatever Android runtime is registered for .apk
        try
        {
            Process.Start(new ProcessStartInfo(apkPath) { UseShellExecute = true });
            return (true, "Opened " + Path.GetFileName(apkPath) + " with the installed Android runtime.");
        }
        catch { }
        return (false, "No Android runtime found. Install Windows Subsystem for Android, Google Play Games on PC or an Android emulator (BlueStacks / LDPlayer), then try again.");
    }
}

// ===================== GoOS executable format (.gox / .gos) =====================
public class GoxManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string Entry { get; set; } = "index.html";
    public string Icon { get; set; } = "ðŸŽ®";
    public string Type { get; set; } = "web";
    public string MinGoOS { get; set; } = "2.4.0";
}

public static class GoxService
{
    public const string Extension = ".gox";
    public const string ScriptExtension = ".gos";
    private static readonly Regex IdRx = new("^[a-z0-9][a-z0-9._-]{1,40}$");

    public static (bool Ok, string Message, GoxManifest? Manifest, string? EntryPath) OpenAndExtract(string packagePath, string appsDir, string displayName = "")
    {
        try
        {
            if (!File.Exists(packagePath)) return (false, "Package not found.", null, null);
            var ext = Path.GetExtension(packagePath).ToLowerInvariant();
            Directory.CreateDirectory(appsDir);

            if (ext == GoxService.ScriptExtension)
            {
                // single-file GoOS script (.gos = standalone HTML/JS app)
                var safeName = Regex.Replace(Path.GetFileNameWithoutExtension(packagePath), "[^a-zA-Z0-9]+", "-").Trim('-').ToLowerInvariant();
                if (safeName.Length == 0) safeName = "script";
                var id = "gos-" + safeName;
                var dir = Path.Combine(appsDir, id);
                Directory.CreateDirectory(dir);
                var entry = Path.Combine(dir, "index.html");
                File.Copy(packagePath, entry, true);
                var mf = new GoxManifest { Id = id, Name = string.IsNullOrWhiteSpace(displayName) ? Path.GetFileNameWithoutExtension(packagePath) : displayName, Description = "GoOS Script (.gos)", Entry = "index.html", Icon = "ðŸ“œ", Type = "web" };
                return (true, "Loaded GoOS script " + mf.Name, mf, entry);
            }

            using var zip = ZipFile.OpenRead(packagePath);
            var manifestEntry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("manifest.json", StringComparison.OrdinalIgnoreCase));
            if (manifestEntry == null) return (false, "Invalid .gox package: manifest.json is missing.", null, null);
            GoxManifest? m;
            using (var sr = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                m = JsonSerializer.Deserialize<GoxManifest>(sr.ReadToEnd(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (m == null) return (false, "Invalid manifest.json.", null, null);
            if (string.IsNullOrWhiteSpace(m.Id) || !IdRx.IsMatch(m.Id)) return (false, "manifest.json id must be lowercase letters, digits, dot, dash or underscore (2-41 chars).", null, null);
            if (string.IsNullOrWhiteSpace(m.Name)) m.Name = m.Id;
            if (string.IsNullOrWhiteSpace(m.Entry)) m.Entry = "index.html";
            var target = Path.Combine(appsDir, m.Id);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.CreateDirectory(target);
            var fullTarget = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue; // directory entry
                var rel = e.FullName.Replace('\\', '/').TrimStart('/');
                var dest = Path.GetFullPath(Path.Combine(target, rel));
                if (!dest.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase)) continue; // zip-slip protection
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                e.ExtractToFile(dest, true);
            }
            var entryPath = Path.GetFullPath(Path.Combine(target, m.Entry.Replace('\\', '/')));
            if (!entryPath.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase) || !File.Exists(entryPath))
                return (false, "Entry file '" + m.Entry + "' not found inside the package.", null, null);
            return (true, "Installed " + m.Name + " " + m.Version + " by " + (string.IsNullOrWhiteSpace(m.Author) ? "unknown author" : m.Author), m, entryPath);
        }
        catch (Exception ex) { return (false, "Could not open .gox package: " + ex.Message, null, null); }
    }

    public static (bool Ok, string Message, string? Output) Pack(string sourceDir, string outputPath)
    {
        try
        {
            if (!Directory.Exists(sourceDir)) return (false, "Source folder not found.", null);
            var mf = Path.Combine(sourceDir, "manifest.json");
            if (!File.Exists(mf)) return (false, "manifest.json is missing in " + sourceDir + ". Add a manifest first (Dev Kit can create a template).", null);
            if (File.Exists(outputPath)) File.Delete(outputPath);
            ZipFile.CreateFromDirectory(sourceDir, outputPath, CompressionLevel.Optimal, false);
            return (true, "Packed " + Path.GetFileName(outputPath) + " (" + Sys.FmtSize(new FileInfo(outputPath).Length) + ")", outputPath);
        }
        catch (Exception ex) { return (false, "Pack failed: " + ex.Message, null); }
    }

    public static (bool Ok, string Message, string? Output) CreateTemplate(string parentDir, string name, bool game = true)
    {
        try
        {
            var id = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (id.Length == 0) id = "my-goos-app";
            if (id.Length < 2) id = "goos-" + id;
            var dir = Path.Combine(parentDir, id);
            Directory.CreateDirectory(dir);
            var manifest = new GoxManifest
            {
                Id = id, Name = name, Version = "1.0.0", Author = "GoSo Softwere's Copyright", Type = "web",
                Description = game ? "A GoOS game built with the GoOS SDK" : "A GoOS app built with the GoOS SDK", Entry = "index.html", Icon = game ? "ðŸŽ®" : "ðŸ§©"
            };
            File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
            var body = "<!doctype html><html><head><meta charset=\"utf-8\"><title>" + System.Net.WebUtility.HtmlEncode(name) + "</title><style>" +
                       "html,body{margin:0;height:100%;background:radial-gradient(circle at 30% 20%,#1d4ed8,#0b1030 70%);color:#eef2ff;font-family:'Segoe UI',sans-serif;display:flex;align-items:center;justify-content:center;flex-direction:column;overflow:hidden}" +
                       "h1{font-size:42px;margin:0 0 8px}p{color:#9aa6d4}.box{width:90px;height:90px;border-radius:22px;background:linear-gradient(135deg,#38bdf8,#7c3aed);display:flex;align-items:center;justify-content:center;font-size:44px;margin-bottom:18px;box-shadow:0 16px 40px #0007}</style></head><body>" +
                       "<div class=\"box\">" + (game ? "ðŸŽ®" : "ðŸ§©") + "</div><h1>" + System.Net.WebUtility.HtmlEncode(name) + "</h1><p>GoOS SDK app - edit index.html, then pack it as " + id + ".gox</p>" +
                       "<script>window.addEventListener('keydown',e=>{document.title='key:'+e.key});</script></body></html>";
            File.WriteAllText(Path.Combine(dir, "index.html"), body);
            var readme = "GoOS SDK project: " + name + "\n\nFiles:\n  manifest.json  - app identity (id, name, version, entry, icon)\n  index.html     - your app/game (HTML/CSS/JS)\n\nPack it:\n  GoOS Dev Kit -> Pack .gox folder  OR  goos-sdk pack . " + id + ".gox\nRun it:\n  GoOS Dev Kit -> Open .gox / .gos package, or double-click the .gox file in Windows (GoOS Installer Assistant registers the file type).\n";
            File.WriteAllText(Path.Combine(dir, "README.txt"), readme);
            return (true, "Created GoOS SDK project " + dir, dir);
        }
        catch (Exception ex) { return (false, "Could not create project: " + ex.Message, null); }
    }
}

// ===================== ISO 9660 image builder (pure managed) =====================
public static class IsoBuilder
{
    private const int Sector = 2048;

    private class Node
    {
        public string Name = "";
        public string IsoName = "";
        public bool IsDir;
        public Node? Parent;
        public List<Node> Children = new();
        public byte[] Data = Array.Empty<byte>();
        public int Lba;
        public int DirSize;
        public bool IsRoot => Parent == null;
    }

    public static string Build(string outPath, string exeDir, string? workspaceRoot, string volumeLabel = "GOOS_2_6_7")
    {
        var root = new Node { IsDir = true, IsoName = "" };
        var date = DateTime.Now;

        // files from the folder that contains GoOS.exe (publish dir)
        foreach (var f in new[] { "GoOS.exe", "GoOS-Watch.exe", "GoOS-Installer.exe", "README-GoOS.txt", "START-GOOS.bat", "autorun.inf", "Install-AutoStart.ps1", "Remove-AutoStart.ps1", "LICENSE" })
        {
            var p = Path.Combine(exeDir, f);
            if (File.Exists(p)) AddFile(root, f, File.ReadAllBytes(p));
        }
        // workspace extras
        if (!string.IsNullOrEmpty(workspaceRoot) && Directory.Exists(workspaceRoot))
        {
            foreach (var f in new[] { "README-GoOS.txt", "START-GOOS.bat", "autorun.inf", "Install-AutoStart.ps1", "Remove-AutoStart.ps1", "LICENSE" })
            {
                var p = Path.Combine(workspaceRoot, f);
                if (File.Exists(p) && !Find(root, f)) AddFile(root, f, File.ReadAllBytes(p));
            }
            foreach (var dir in new[] { "devkits", "drivers", "os-editions" })
            {
                var d = Path.Combine(workspaceRoot, dir);
                if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(workspaceRoot, f).Replace('\\', '/');
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext is ".exe" or ".dll" or ".pdb" or ".iso" && dir != "devkits") continue;
                    var bytes = File.ReadAllBytes(f);
                    if (bytes.Length > 64 * 1024 * 1024) continue;
                    AddFile(root, rel, bytes);
                }
            }
        }
        // marker + skeleton folders
        AddFile(root, "GOOS-ISO-README.TXT", Encoding.UTF8.GetBytes(
            "GoOS 1™ - ISO edition\r\n" +
            "===================================\r\n\r\n" +
            "This ISO is the portable GoOS console (same as GoOS.exe) delivered as a disc image.\r\n" +
            "Mount it in Windows (double-click the .iso) or extract it, then run GoOS.exe.\r\n\r\n" +
            "ISO mode:\r\n" +
            "  - The setup wizard / guide screens are skipped automatically so you land straight on the dashboard.\r\n" +
            "  - Data is stored next to GoOS.exe; on a read-only disc GoOS uses %LOCALAPPDATA%\\GoOS\\data instead.\r\n" +
            "  - Drivers helper: open GoOS -> Devices, Drivers & Printers (also see the drivers folder).\r\n" +
            "  - Switch OS menu: open Switch-OS.html for Windows 11 / Linux / GoOS options.\r\n\r\n" +
            "GoSo Softwere's Copyright - GoOS 1™\r\n"));
        AddFile(root, "data/README.txt", Encoding.UTF8.GetBytes("GoOS data folder. On a writable drive GoOS stores library.json, settings.json, accounts, wallet and chats here.\r\n"));
        AddFile(root, "drivers/README-Drivers.txt", Encoding.UTF8.GetBytes(
            "GoOS Drivers support\r\n====================\r\n" +
            "- GoOS -> Devices, Drivers & Printers lists devices with missing drivers.\r\n" +
            "- 'Scan for hardware changes' runs pnputil /scan-devices.\r\n" +
            "- 'Optional updates' opens Windows Update optional driver updates.\r\n" +
            "- Place vendor driver packages (.inf) in this folder for offline installs (right-click .inf -> Install).\r\n"));
        AddFile(root, "Switch-OS.html", Encoding.UTF8.GetBytes(@"<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>GoOS Switch OS</title>
<style>body{font-family:Segoe UI,system-ui,sans-serif;background:linear-gradient(135deg,#0b1030,#2563eb,#7c3aed);color:#eef2ff;margin:0;padding:32px} .card{background:rgba(10,16,40,.82);border:1px solid rgba(255,255,255,.2);border-radius:16px;padding:24px;max-width:980px;margin:0 auto 18px} h1{margin:0 0 8px;font-size:40px} h2{margin:0 0 8px} p,li{color:#dbe4ff;line-height:1.6} a.btn{display:inline-block;background:#2563eb;color:#fff;padding:12px 18px;border-radius:10px;text-decoration:none;margin:6px 8px 0 0;font-weight:600} .g{background:#16a34a}.p{background:#7c3aed}.muted{font-size:13px;color:#bfd0ff}</style></head><body>
<div class='card'><h1>GoOS Switch OS</h1><p>Choose how you want to run GoOS. This ISO is a portable GoOS package for Windows PCs, with folders ready for Windows 11 and Linux setup media.</p>
<a class='btn' href='./GoOS.exe'>Launch GoOS on Windows</a>
<a class='btn g' href='./os-linux/'>Open Linux folder</a>
<a class='btn p' href='./os-windows/'>Open Windows 11 folder</a></div>
<div class='card'><h2>Windows 11</h2><p>Run <b>GoOS.exe</b> directly on Windows 10/11. For a Windows 11 install/repair, place your official Windows 11 media in <code>os-windows/</code> and boot it from your PC firmware/boot menu.</p></div>
<div class='card'><h2>Linux / GoOS Linux</h2><p>Place a Linux ISO (Ubuntu, Fedora, Arch, or GoOS Linux build) in <code>os-linux/</code>. To boot Linux, use your PC's boot menu/UEFI and select the Linux installer media. GoOS Linux source/profile is included in the GoOS project repository.</p></div>
<div class='card'><h2>GoOS Console (Portable)</h2><p>No install required. Copy this ISO contents to a USB drive and run GoOS.exe. Your data can be stored next to GoOS.exe when the drive is writable.</p><p class='muted'>Real OS switching/dual-boot happens at PC boot/firmware level. GoOS provides the launcher/menu and setup files.</p></div></body></html>"));
        AddFile(root, "os-linux/README.txt", Encoding.UTF8.GetBytes("Place Linux / GoOS Linux boot media here.\r\n\r\nSuggested:\r\n- GoOS-Linux.iso (from the GoOS os/ build)\r\n- Ubuntu/Fedora/Arch ISO\r\n\r\nBoot from your PC firmware boot menu to install or run Linux.\r\n"));
        AddFile(root, "os-windows/README.txt", Encoding.UTF8.GetBytes("Place Windows 11 setup media here.\r\n\r\nSuggested:\r\n- Official Windows 11 ISO / installer files\r\n\r\nUse Windows settings or boot the media from your PC firmware boot menu.\r\n"));

        // ISO names
        AssignIsoNames(root);

        // layout
        var dirs = new List<Node>();
        CollectDirs(root, dirs);
        var files = new List<Node>();
        CollectFiles(root, files);
        foreach (var d in dirs) ComputeDirSize(d);

        int nextLba = 18;
        // path tables: L then M
        int pathTableSectors = (PathTableSize(dirs) + Sector - 1) / Sector;
        int pathTableLbaL = nextLba; nextLba += pathTableSectors;
        int pathTableLbaM = nextLba; nextLba += pathTableSectors;
        foreach (var d in dirs) { d.Lba = nextLba; nextLba += Math.Max(1, (d.DirSize + Sector - 1) / Sector); }
        foreach (var f in files) { f.Lba = nextLba; nextLba += Math.Max(1, (f.Data.Length + Sector - 1) / Sector); }

        using var fs = new FileStream(outPath, FileMode.Create, FileAccess.ReadWrite);
        fs.SetLength((long)MatroskaAlign(nextLba) * Sector);
        // system area zeros (already zero-filled)
        fs.Position = 16L * Sector;
        WritePvd(fs, root, volumeLabel, dirs.Count, files.Count, pathTableLbaL, pathTableLbaM, PathTableSize(dirs), date);
        WriteTerminator(fs);
        fs.Position = (long)pathTableLbaL * Sector;
        var ptL = BuildPathTable(dirs, false);
        fs.Write(ptL, 0, ptL.Length);
        fs.Position = (long)pathTableLbaM * Sector;
        var ptM = BuildPathTable(dirs, true);
        fs.Write(ptM, 0, ptM.Length);
        foreach (var d in dirs)
        {
            fs.Position = (long)d.Lba * Sector;
            var rec = BuildDirRecords(d);
            fs.Write(rec, 0, rec.Length);
        }
        foreach (var f in files)
        {
            fs.Position = (long)f.Lba * Sector;
            fs.Write(f.Data, 0, f.Data.Length);
        }
        fs.Flush();
        return outPath;
    }

    private static int MatroskaAlign(int lba) => lba;

    private static bool Find(Node dir, string name) => dir.Children.Any(c => !c.IsDir && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void AddFile(Node root, string relPath, byte[] data)
    {
        var parts = relPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var cur = root;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            var name = parts[i];
            if (last)
            {
                cur.Children.Add(new Node { Name = name, Data = data, Parent = cur });
            }
            else
            {
                var d = cur.Children.FirstOrDefault(c => c.IsDir && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (d == null) { d = new Node { Name = name, IsDir = true, Parent = cur }; cur.Children.Add(d); }
                cur = d;
            }
        }
    }

    private static void AssignIsoNames(Node dir)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in dir.Children.OrderBy(x => x.IsDir ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var clean = Regex.Replace(c.Name.ToUpperInvariant(), "[^A-Z0-9_.]", "_").TrimStart('_', '.');
            if (clean.Length == 0) clean = c.IsDir ? "DIR" : "FILE.DAT";
            string baseName = clean, extStr = "";
            if (!c.IsDir)
            {
                int dot = clean.LastIndexOf('.');
                if (dot > 0) { baseName = clean.Substring(0, dot); extStr = clean.Substring(dot + 1); }
                else { baseName = clean; extStr = ""; }
                if (baseName.Length > 24) baseName = baseName.Substring(0, 24);
                if (extStr.Length > 6) extStr = extStr.Substring(0, 6);
                clean = extStr.Length > 0 ? baseName + "." + extStr : baseName;
            }
            else if (clean.Length > 24) clean = clean.Substring(0, 24);
            var final = clean;
            int n = 2;
            while (!used.Add(final)) { final = clean + "_" + n; n++; }
            c.IsoName = final;
            if (c.IsDir) AssignIsoNames(c);
        }
    }

    private static string RecordName(Node c) => c.IsRoot ? "\0" : c.IsDir ? c.IsoName : c.IsoName + ";1";

    private static void CollectDirs(Node d, List<Node> list) { list.Add(d); foreach (var c in d.Children.Where(x => x.IsDir).OrderBy(x => x.IsoName, StringComparer.Ordinal)) CollectDirs(c, list); }
    private static void CollectFiles(Node d, List<Node> list) { foreach (var c in d.Children.OrderBy(x => x.IsoName, StringComparer.Ordinal)) { if (c.IsDir) CollectFiles(c, list); else list.Add(c); } }

    private static int RecordLength(int nameLen) => 33 + nameLen + (((33 + nameLen) % 2 == 1) ? 1 : 0);

    private static void ComputeDirSize(Node d)
    {
        int size = RecordLength(1) + RecordLength(1); // "." and ".."
        foreach (var c in d.Children)
        {
            int nameLen = c.IsDir ? 1 : c.IsoName.Length + 2;
            size += RecordLength(nameLen);
        }
        d.DirSize = size;
        int sectors = Math.Max(1, (size + Sector - 1) / Sector);
        if (sectors * Sector > size) d.DirSize = size; // record uses real byte size
    }

    private static int PathTableSize(List<Node> dirs)
    {
        int total = 0;
        foreach (var d in dirs) { int nl = d.IsRoot ? 1 : d.IsoName.Length; total += 8 + nl + (nl % 2); }
        return total;
    }

    private static byte[] BuildPathTable(List<Node> dirs, bool bigEndian)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        var ordered = dirs.ToList(); // already BFS-ish pre-order (root, then dirs...)
        for (int i = 0; i < ordered.Count; i++)
        {
            var d = ordered[i];
            int parentIndex = 1;
            if (d.Parent != null) parentIndex = ordered.FindIndex(x => ReferenceEquals(x, d.Parent)) + 1;
            var name = d.IsRoot ? new byte[] { 0 } : Encoding.ASCII.GetBytes(d.IsoName);
            bw.Write((byte)name.Length);
            bw.Write((byte)0);
            WriteBoth(bw, (uint)d.Lba, bigEndian);
            WriteBoth(bw, (ushort)parentIndex, bigEndian);
            bw.Write(name);
            if (name.Length % 2 == 1) bw.Write((byte)0);
        }
        var b = ms.ToArray();
        var padded = new byte[((b.Length + Sector - 1) / Sector) * Sector];
        Buffer.BlockCopy(b, 0, padded, 0, b.Length);
        return padded;
    }

    private static void WriteBoth(BinaryWriter bw, uint v, bool bigEndian)
    {
        if (bigEndian) { bw.Write(BitConverter.GetBytes(v).Reverse().ToArray()); return; }
        bw.Write(v);
    }
    private static void WriteBoth(BinaryWriter bw, ushort v, bool bigEndian)
    {
        if (bigEndian) { var b = BitConverter.GetBytes(v); bw.Write(b[1]); bw.Write(b[0]); return; }
        bw.Write(v);
    }

    private static void WriteBothEndian32(BinaryWriter bw, uint v)
    {
        bw.Write(v); bw.Write(BitConverter.GetBytes(v).Reverse().ToArray());
    }
    private static void WriteBothEndian16(BinaryWriter bw, ushort v)
    {
        bw.Write(v); var b = BitConverter.GetBytes(v); bw.Write(b[1]); bw.Write(b[0]);
    }

    private static byte[] DirDate(DateTime t)
    {
        int year = Math.Max(0, Math.Min(255, t.Year - 1900));
        return new byte[] { (byte)year, (byte)t.Month, (byte)t.Day, (byte)t.Hour, (byte)t.Minute, (byte)t.Second, 0 };
    }

    private static void WriteRecord(BinaryWriter bw, byte[] name, int lba, int dataLen, bool isDir)
    {
        int nameLen = name.Length;
        int recLen = RecordLength(nameLen);
        bw.Write((byte)recLen);
        bw.Write((byte)0);
        WriteBothEndian32(bw, (uint)lba);
        WriteBothEndian32(bw, (uint)dataLen);
        var dt = DirDate(DateTime.Now);
        bw.Write(dt);
        bw.Write((byte)(isDir ? 2 : 0));
        bw.Write((byte)0); bw.Write((byte)0);
        WriteBothEndian16(bw, (ushort)1);
        bw.Write((byte)nameLen);
        bw.Write(name);
        int used = 33 + nameLen;
        if (used % 2 == 1) bw.Write((byte)0);
    }

    private static byte[] BuildDirRecords(Node d)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        WriteRecord(bw, new byte[] { 0 }, d.Lba, d.DirSize, true);
        var parent = d.Parent ?? d;
        WriteRecord(bw, new byte[] { 1 }, parent.Lba, parent.DirSize, true);
        foreach (var c in d.Children.OrderBy(x => !x.IsDir).ThenBy(x => x.IsoName, StringComparer.Ordinal))
        {
            if (c.IsDir) WriteRecord(bw, Encoding.ASCII.GetBytes(c.IsoName), c.Lba, c.DirSize, true);
            else WriteRecord(bw, Encoding.ASCII.GetBytes(c.IsoName + ";1"), c.Lba, c.Data.Length, false);
        }
        var bytes = ms.ToArray();
        var padded = new byte[((bytes.Length + Sector - 1) / Sector) * Sector];
        Buffer.BlockCopy(bytes, 0, padded, 0, bytes.Length);
        return padded;
    }

    private static void WritePvd(FileStream fs, Node root, string volumeLabel, int dirCount, int fileCount, int ptL, int ptM, int ptSize, DateTime t)
    {
        var sec = new byte[Sector];
        using var ms = new MemoryStream(sec, true);
        using var bw = new BinaryWriter(ms);
        bw.Write((byte)1); bw.Write(Encoding.ASCII.GetBytes("CD001")); bw.Write((byte)1); bw.Write((byte)0);
        WritePadded(bw, "GOOS", 32);
        WritePadded(bw, volumeLabel, 32);
        bw.Write(new byte[8]);
        WriteBothEndian32(bw, (uint)(fileCount + dirCount + 1) / 1); // total sectors placeholder
        // proper volume space size
        long totalSectors = fs.Length / Sector;
        ms.Position = 80; WriteBothEndian32(bw, (uint)totalSectors);
        ms.Position = 120; WriteBothEndian16(bw, (ushort)1); // volume set size
        ms.Position = 124; WriteBothEndian16(bw, (ushort)1); // sequence number
        ms.Position = 128; WriteBothEndian16(bw, (ushort)Sector); // logical block size
        ms.Position = 132; WriteBothEndian32(bw, (uint)ptSize); // path table size
        ms.Position = 140; WriteLe32(bw, (uint)ptL);
        ms.Position = 148; WriteBe32(bw, (uint)ptM);
        ms.Position = 156;
        // root directory record (34 bytes)
        var rootRec = new byte[34];
        using (var rms = new MemoryStream(rootRec))
        using (var rbw = new BinaryWriter(rms))
        {
            rbw.Write((byte)34); rbw.Write((byte)0);
            rbw.Write(BitConverter.GetBytes((uint)root.Lba)); rbw.Write(BitConverter.GetBytes((uint)root.Lba).Reverse().ToArray());
            rbw.Write(BitConverter.GetBytes((uint)root.DirSize)); rbw.Write(BitConverter.GetBytes((uint)root.DirSize).Reverse().ToArray());
            rbw.Write(DirDate(t)); rbw.Write((byte)2); rbw.Write((byte)0); rbw.Write((byte)0);
            rbw.Write(new byte[] { 1, 0, 0, 0 });
            rbw.Write((byte)0);
        }
        bw.Write(rootRec);
        ms.Position = 190;
        WritePadded(bw, "GOOS", 128);   // volume set identifier
        WritePadded(bw, "GOSO SOFTWERE'S COPYRIGHT", 128); // publisher
        WritePadded(bw, "GOSO SOFTWERE'S COPYRIGHT", 128); // data preparer
        WritePadded(bw, "GOOS ISO BUILDER", 128); // application
        // copyright, abstract, bibliographic (37 each), creation date 17, modification 17, expiration 17, effective 17
        ms.Position = 702;
        WriteDigitsDate(bw, t);
        ms.Position = 719;
        WriteDigitsDate(bw, t);
        ms.Position = 736; bw.Write(new byte[17]);
        ms.Position = 753; bw.Write(new byte[17]);
        sec[881] = 1; // file structure version
        fs.Write(sec, 0, sec.Length);
    }

    private static void WriteDigitsDate(BinaryWriter bw, DateTime t)
    {
        var s = t.ToString("yyyyMMddHHmmss") + "00";
        bw.Write(Encoding.ASCII.GetBytes(s));
        bw.Write((byte)0);
    }

    private static void WriteLe32(BinaryWriter bw, uint v) => bw.Write(v);
    private static void WriteBe32(BinaryWriter bw, uint v) => bw.Write(BitConverter.GetBytes(v).Reverse().ToArray());

    private static void WritePadded(BinaryWriter bw, string s, int len)
    {
        var b = Encoding.ASCII.GetBytes(s);
        bw.Write(b, 0, Math.Min(b.Length, len));
        if (b.Length < len) bw.Write(new byte[len - b.Length]);
    }

    private static void WriteTerminator(FileStream fs)
    {
        var sec = new byte[Sector];
        sec[0] = 255; Encoding.ASCII.GetBytes("CD001").CopyTo(sec, 1); sec[6] = 1; sec[7] = 0;
        fs.Write(sec, 0, sec.Length);
    }
}

