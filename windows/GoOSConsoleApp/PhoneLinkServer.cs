using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GoOSConsoleApp;

public class PhoneMessageItem
{
    public string App { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Time { get; set; } = "";
}

public class PhoneFileItem
{
    public string Name { get; set; } = "";
    public long Size { get; set; }
    public string SavedPath { get; set; } = "";
    public string Time { get; set; } = "";
}

public sealed class PhoneLinkServer : IDisposable
{
    public const int DefaultPort = 47806;
    private readonly string _root;
    private readonly string _filesDir;
    private readonly object _sync = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly Queue<string> _commands = new();
    private string _token = "";
    private string _pairCode = "";
    private bool _paired;
    private string _phoneName = "";
    private int _battery = -1;
    private string _wifi = "";
    private string _bluetooth = "";
    private string _carrier = "";
    private DateTime _lastSeen = DateTime.MinValue;
    private byte[]? _wallpaper;
    private byte[]? _phoneScreen;
    private DateTime _phoneScreenAt = DateTime.MinValue;
    private readonly List<PhoneMessageItem> _messages = new();
    private readonly List<PhoneFileItem> _files = new();
    private byte[]? _remoteFrame;
    private DateTime _remoteFrameAt = DateTime.MinValue;
    private readonly List<string> _remoteClients = new();

    public Action? UnlockRequested { get; set; }
    public bool IsRunning { get; private set; }
    public int Port { get; private set; } = DefaultPort;
    public int RemoteInputCount { get; private set; }

    public string PairCode { get { lock (_sync) return _pairCode; } }
    public bool Paired { get { lock (_sync) return _paired; } }
    public string Token { get { lock (_sync) return _token; } }
    public string PhoneName { get { lock (_sync) return _phoneName; } }
    public int Battery { get { lock (_sync) return _battery; } }
    public string PhoneWifi { get { lock (_sync) return _wifi; } }
    public string PhoneBluetooth { get { lock (_sync) return _bluetooth; } }
    public string Carrier { get { lock (_sync) return _carrier; } }
    public DateTime LastSeen { get { lock (_sync) return _lastSeen; } }
    public DateTime PhoneScreenAt { get { lock (_sync) return _phoneScreenAt; } }
    public string FilesDir => _filesDir;

    public PhoneLinkServer(string root)
    {
        _root = root;
        _filesDir = Path.Combine(root, "PhoneLink", "Files");
        try { Directory.CreateDirectory(_filesDir); } catch { }
        RegenerateCode();
    }

    public static string LocalIp()
    {
        try
        {
            string? best = null; int bestScore = -1;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var props = ni.GetIPProperties();
                bool hasGw = props.GatewayAddresses.Any(g => g.Address != null && !g.Address.Equals(IPAddress.Any) && g.Address.AddressFamily == AddressFamily.InterNetwork);
                string desc = (ni.Name + " " + ni.Description).ToLowerInvariant();
                bool virtualIf = desc.Contains("vethernet") || desc.Contains("hyper-v") || desc.Contains("wsl") || desc.Contains("virtualbox") || desc.Contains("vmware") || desc.Contains("docker") || desc.Contains("tap-") || desc.Contains("vpn") || desc.Contains("bluetooth") || desc.Contains("loopback");
                foreach (var ua in props.UnicastAddresses)
                {
                    var addr = ua.Address;
                    if (addr.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(addr)) continue;
                    var s = addr.ToString();
                    if (s.StartsWith("169.254.")) continue;
                    if (s.StartsWith("127.")) continue;
                    int score = 0;
                    if (hasGw) score += 4;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 2;
                    else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 1;
                    if (!virtualIf) score += 2;
                    if (score > bestScore) { bestScore = score; best = s; }
                }
            }
            if (best != null) return best;
        }
        catch { }
        try { return Dns.GetHostEntry(Dns.GetHostName()).AddressList.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))?.ToString() ?? "127.0.0.1"; } catch { }
        return "127.0.0.1";
    }

    public void RegenerateCode()
    {
        lock (_sync)
        {
            _pairCode = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        }
    }

    public string PairingUri()
    {
        var code = PairCode;
        return "goos://pair?host=" + Uri.EscapeDataString(LocalIp()) + "&port=" + Port + "&code=" + code;
    }

    public string PairingWebUrl()
    {
        var code = PairCode;
        return "http://" + LocalIp() + ":" + Port + "/pair?code=" + code;
    }

    public bool Start()
    {
        if (IsRunning) return true;
        try
        {
            for (int p = DefaultPort; p < DefaultPort + 12; p++)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    _listener = l;
                    Port = p;
                    break;
                }
                catch { }
            }
            if (_listener == null) return false;
            _cts = new CancellationTokenSource();
            IsRunning = true;
            _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
            return true;
        }
        catch { return false; }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        IsRunning = false;
    }

    public void Dispose() => Stop();

    public void AddCommand(object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        lock (_sync)
        {
            _commands.Enqueue(json);
            while (_commands.Count > 20) _commands.Dequeue();
        }
    }

    public void ResetPairing()
    {
        lock (_sync)
        {
            _paired = false;
            _token = "";
            _phoneName = "";
            _battery = -1;
            _wifi = "";
            _bluetooth = "";
            _carrier = "";
            _wallpaper = null;
            _phoneScreen = null;
            _phoneScreenAt = DateTime.MinValue;
            _commands.Clear();
        }
        RegenerateCode();
    }

    public byte[]? WallpaperCopy() { lock (_sync) return _wallpaper == null ? null : _wallpaper.ToArray(); }
    public byte[]? PhoneScreenCopy() { lock (_sync) return _phoneScreen == null ? null : _phoneScreen.ToArray(); }
    public List<PhoneMessageItem> MessagesCopy() { lock (_sync) return _messages.Select(m => new PhoneMessageItem { App = m.App, Title = m.Title, Text = m.Text, Time = m.Time }).ToList(); }
    public List<PhoneFileItem> FilesCopy() { lock (_sync) return _files.Select(f => new PhoneFileItem { Name = f.Name, Size = f.Size, SavedPath = f.SavedPath, Time = f.Time }).ToList(); }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client));
            }
            catch (OperationCanceledException) { break; }
            catch { try { await Task.Delay(50, ct); } catch { break; } }
        }
    }

    private static int FindHeaderEnd(byte[] buf, int len)
    {
        for (int i = 0; i + 3 < len; i++)
            if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
        return -1;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return d;
        foreach (var part in query.Split('&'))
        {
            if (part.Length == 0) continue;
            var i = part.IndexOf('=');
            var k = i >= 0 ? part[..i] : part;
            var v = i >= 0 ? part[(i + 1)..] : "";
            try { d[Uri.UnescapeDataString(k.Replace('+', ' '))] = Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { d[k] = v; }
        }
        return d;
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                using var stream = client.GetStream();
                using var ms = new MemoryStream();
                var buf = new byte[8192];
                int headerEnd = -1;
                while (headerEnd < 0)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(0, buf.Length));
                    if (n <= 0) return;
                    ms.Write(buf, 0, n);
                    headerEnd = FindHeaderEnd(ms.GetBuffer(), (int)ms.Length);
                    if (ms.Length > 128 * 1024 && headerEnd < 0) return;
                }
                var all = ms.ToArray();
                var headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
                var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var requestLine = lines[0].Split(' ');
                if (requestLine.Length < 2) return;
                string method = requestLine[0].ToUpperInvariant();
                string target = requestLine[1];
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int idx = lines[i].IndexOf(':');
                    if (idx > 0) headers[lines[i][..idx].Trim()] = lines[i][(idx + 1)..].Trim();
                }
                int contentLength = 0;
                if (headers.TryGetValue("Content-Length", out var cl)) int.TryParse(cl, out contentLength);
                if (contentLength < 0 || contentLength > 64 * 1024 * 1024)
                {
                    await WriteResponseAsync(stream, 413, Encoding.UTF8.GetBytes("{\"error\":\"Body too large\"}"), "application/json");
                    return;
                }
                byte[] body = Array.Empty<byte>();
                if (contentLength > 0)
                {
                    body = new byte[contentLength];
                    int bodyStart = headerEnd + 4;
                    int have = Math.Min(contentLength, Math.Max(0, all.Length - bodyStart));
                    if (have > 0) Buffer.BlockCopy(all, bodyStart, body, 0, have);
                    while (have < contentLength)
                    {
                        int n = await stream.ReadAsync(body.AsMemory(have, contentLength - have));
                        if (n <= 0) break;
                        have += n;
                    }
                }
                string path = target, query = "";
                int qi = target.IndexOf('?');
                if (qi >= 0) { path = target[..qi]; query = target[(qi + 1)..]; }
                var qs = ParseQuery(query);
                int status = 200;
                byte[] resp;
                string ct = "application/json";
                Dispatch(method, path, qs, headers, body, out status, out resp, out ct);
                await WriteResponseAsync(stream, status, resp, ct);
            }
            catch { }
        }
    }

    private static async Task WriteResponseAsync(NetworkStream stream, int status, byte[] body, string contentType)
    {
        try
        {
            string reason = status switch { 200 => "OK", 201 => "Created", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 413 => "Payload Too Large", 500 => "Internal Server Error", _ => "OK" };
            var head = "HTTP/1.1 " + status + " " + reason + "\r\n" +
                       "Content-Type: " + contentType + "\r\n" +
                       "Content-Length: " + body.Length + "\r\n" +
                       "Access-Control-Allow-Origin: *\r\n" +
                       "Access-Control-Allow-Methods: GET,POST,OPTIONS\r\n" +
                       "Access-Control-Allow-Headers: Content-Type\r\n" +
                       "Cache-Control: no-store\r\n" +
                       "Connection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            await stream.WriteAsync(hb, 0, hb.Length);
            if (body.Length > 0) await stream.WriteAsync(body, 0, body.Length);
            await stream.FlushAsync();
        }
        catch { }
    }

    private bool ValidToken(Dictionary<string, string> qs, out string token)
    {
        token = qs.TryGetValue("token", out var t) ? t : "";
        lock (_sync) return _paired && !string.IsNullOrEmpty(_token) && token == _token;
    }

private static string WebAppHtml() => """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<title>Link To GoOS 1™</title>
<style>
:root{--bg:#070b1c;--card:#121a36;--ink:#eef2ff;--muted:#b4c0f0;--accent:#2563eb;--good:#34d399;--bad:#f87171;--line:rgba(255,255,255,.1)}
*{box-sizing:border-box} body{margin:0;font-family:Segoe UI,system-ui,sans-serif;background:radial-gradient(circle at top left,#1d4ed8,transparent 35%),linear-gradient(135deg,#050814,#121a36 55%,#0b1030);color:var(--ink);min-height:100vh}
.wrap{max-width:1100px;margin:0 auto;padding:16px}.hero{display:flex;gap:14px;align-items:center;flex-wrap:wrap;background:rgba(18,26,54,.92);border:1px solid var(--line);border-radius:22px;padding:18px}
.logo{width:56px;height:56px;border-radius:16px;background:linear-gradient(135deg,#2563eb,#7c3aed);display:flex;align-items:center;justify-content:center;font-size:28px;font-weight:800}
h1{margin:0;font-size:28px} p{color:var(--muted);line-height:1.5} .pill{display:inline-block;padding:6px 10px;border-radius:999px;background:rgba(255,255,255,.08);border:1px solid var(--line);font-size:12px;margin:6px 6px 0 0}
.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:14px;margin-top:14px}
.card{background:rgba(18,26,54,.92);border:1px solid var(--line);border-radius:18px;padding:16px}
.card h2{margin:0 0 10px;font-size:18px} label{display:block;font-size:12px;color:var(--muted);margin:8px 0 4px}
input,button,textarea{font:inherit} input,textarea{width:100%;padding:12px;border-radius:12px;border:1px solid var(--line);background:#0b1330;color:var(--ink)}
.row{display:flex;gap:8px;flex-wrap:wrap}.row>*{flex:1}
button{padding:11px 14px;border-radius:12px;border:0;background:var(--accent);color:white;font-weight:700;cursor:pointer}
button.secondary{background:#27345f} button.good{background:#059669} button.bad{background:#dc2626}
#status{white-space:pre-wrap;font-size:13px;color:var(--muted)} .ok{color:var(--good)} .err{color:var(--bad)}
#frame{width:100%;max-height:52vh;object-fit:contain;border-radius:12px;background:#000;border:1px solid var(--line)}
.log{max-height:220px;overflow:auto;font-size:12px;color:#cbd5ff;background:#0b1330;border-radius:12px;padding:10px;border:1px solid var(--line);white-space:pre-wrap}
.small{font-size:12px;color:var(--muted)} a{color:#93c5fd}
</style>
</head>
<body>
<div class="wrap">
  <div class="hero">
    <div class="logo">G1</div>
    <div style="flex:1;min-width:240px">
      <div class="pill">GoOS 1™</div><div class="pill">Web Link</div><div class="pill">© GoSo Softwere's Copyright</div>
      <h1>Link To GoOS 1™</h1>
      <p>Web version of Link To GoOS. Pair with your PC running GoOS 1™ on the same Wi‑Fi/network, then view and control the desktop.</p>
    </div>
  </div>

  <div class="grid">
    <div class="card">
      <h2>Connect</h2>
      <label>PC host / IP</label>
      <input id="host" placeholder="192.168.1.10" />
      <div class="row">
        <div><label>Port</label><input id="port" value="47806" /></div>
        <div><label>Pair code</label><input id="code" placeholder="123456" /></div>
      </div>
      <div class="row" style="margin-top:10px">
        <button id="pairBtn">Pair / Connect</button>
        <button id="refreshBtn" class="secondary">Refresh</button>
      </div>
      <p class="small" style="margin-top:10px">Tip: open this page from GoOS (Link To GoOS page shows the web address) for same-network use. If opened from HTTPS, your browser may block HTTP local connections.</p>
      <div id="status">Not connected.</div>
    </div>

    <div class="card">
      <h2>Remote Desktop</h2>
      <img id="frame" alt="Desktop preview" />
      <div class="row" style="margin-top:10px">
        <button id="startView" class="good">Start view</button>
        <button id="stopView" class="secondary">Stop</button>
        <button id="ctrlAltDel" class="bad">Ctrl+Alt+Del</button>
      </div>
      <div class="row" style="margin-top:8px">
        <input id="textInput" placeholder="Type text to send..." />
        <button id="sendText" class="secondary" style="flex:0 0 120px">Send</button>
      </div>
      <p class="small">Tap the preview to click. Use Send for text.</p>
    </div>

    <div class="card">
      <h2>Files & Messages</h2>
      <div class="row">
        <input type="file" id="fileInput" />
        <button id="uploadBtn" class="secondary" style="flex:0 0 130px">Upload</button>
      </div>
      <div style="margin-top:10px" class="row">
        <button id="meetBtn" class="secondary">Open Meet</button>
        <button id="messengerBtn" class="secondary">Open Messenger</button>
      </div>
      <h3 style="margin:14px 0 8px;font-size:15px">Activity</h3>
      <div id="log" class="log">Ready.</div>
    </div>
  </div>
  <p class="small" style="margin-top:14px">© 2026 GoSo Softwere's Copyright. GoOS 1™ Trademark. Link To GoOS web client.</p>
</div>
<script>
(() => {
  const $ = id => document.getElementById(id);
  const host=$('host'), port=$('port'), code=$('code'), status=$('status'), frame=$('frame'), logEl=$('log');
  const st = { token: localStorage.getItem('goos_link_token')||'', host: localStorage.getItem('goos_link_host')||'', port: localStorage.getItem('goos_link_port')||'47806', viewing:false, timer:null, busy:false };
  host.value = st.host || location.hostname || '';
  port.value = st.port || (location.port || '47806');
  code.value = localStorage.getItem('goos_link_code')||'';
  function log(m){ const t=new Date().toLocaleTimeString(); logEl.textContent = '['+t+'] '+m+'\n'+logEl.textContent.slice(0,4000); }
  function base(){ const h=(host.value||'').trim().replace(/^https?:\/\//,'').replace(/\/$/,''); const p=(port.value||'47806').trim(); return 'http://'+h+':'+p; }
  function save(){ localStorage.setItem('goos_link_host',host.value.trim()); localStorage.setItem('goos_link_port',port.value.trim()); localStorage.setItem('goos_link_code',code.value.trim()); localStorage.setItem('goos_link_token',st.token); }
  async function api(path, opts={}){
    const url = base()+path;
    const r = await fetch(url, opts);
    const txt = await r.text();
    try { return JSON.parse(txt); } catch { return {ok:r.ok, raw:txt}; }
  }
  async function pair(){
    try{
      status.textContent='Connecting...';
      const body = { code: code.value.trim() };
      const j = await api('/pair', {method:'POST', headers:{'Content-Type':'application/json'}, body: JSON.stringify(body)});
      if(j && j.token){ st.token=j.token; save(); status.innerHTML='<span class="ok">Paired.</span> Token saved.'; log('Paired successfully.'); await refresh(); }
      else { status.innerHTML='<span class="err">Pair failed.</span> '+(j && (j.error||j.message||JSON.stringify(j))||'Unknown error'); log('Pair failed.'); }
    }catch(e){ status.innerHTML='<span class="err">Connection failed.</span> '+e; log('Connection error: '+e); }
  }
  async function refresh(){
    try{
      if(!st.token){ status.textContent='Enter code and pair first.'; return; }
      const s = await api('/status?token='+encodeURIComponent(st.token));
      const d = await api('/remote/info?token='+encodeURIComponent(st.token)).catch(()=>null);
      status.innerHTML = '<span class="ok">Connected.</span>\n' + JSON.stringify(s,null,2) + (d?('\nDesktop: '+JSON.stringify(d)):'');
      log('Status refreshed.');
    }catch(e){ status.innerHTML='<span class="err">Refresh failed.</span> '+e; }
  }
  async function tickFrame(){
    if(!st.viewing || st.busy || !st.token) return;
    st.busy=true;
    try{ frame.src = base()+'/remote/frame?token='+encodeURIComponent(st.token)+'&t='+Date.now(); }
    finally{ st.busy=false; }
  }
  function startView(){ if(st.viewing) return; st.viewing=true; log('Desktop view started.'); tickFrame(); st.timer=setInterval(tickFrame, 1000); }
  function stopView(){ st.viewing=false; if(st.timer){clearInterval(st.timer); st.timer=null;} log('Desktop view stopped.'); }
  async function sendInput(payload){
    if(!st.token) { log('Pair first.'); return; }
    try{ await api('/remote/input?token='+encodeURIComponent(st.token), {method:'POST', headers:{'Content-Type':'application/json'}, body: JSON.stringify(payload)}); }
    catch(e){ log('Input error: '+e); }
  }
  frame.addEventListener('click', async (ev) => {
    const r = frame.getBoundingClientRect();
    const x = (ev.clientX - r.left) / Math.max(1, r.width);
    const y = (ev.clientY - r.top) / Math.max(1, r.height);
    await sendInput({type:'click', x, y, button:'left'});
    log('Click sent.');
  });
  $('pairBtn').onclick = pair;
  $('refreshBtn').onclick = refresh;
  $('startView').onclick = startView;
  $('stopView').onclick = stopView;
  $('ctrlAltDel').onclick = () => sendInput({type:'keys', keys:['ctrl','alt','delete']}).then(()=>log('Ctrl+Alt+Del sent.'));
  $('sendText').onclick = async () => { const t=$('textInput').value; if(!t) return; await sendInput({type:'text', text:t}); $('textInput').value=''; log('Text sent.'); };
  $('uploadBtn').onclick = async () => {
    const f=$('fileInput').files && $('fileInput').files[0]; if(!f){ log('Choose a file first.'); return; }
    if(!st.token){ log('Pair first.'); return; }
    try{
      const buf = await f.arrayBuffer();
      const r = await fetch(base()+'/file?token='+encodeURIComponent(st.token)+'&name='+encodeURIComponent(f.name), {method:'POST', headers:{'Content-Type':'application/octet-stream'}, body: buf});
      const txt = await r.text();
      log('Upload: '+txt);
    }catch(e){ log('Upload failed: '+e); }
  };
  $('meetBtn').onclick = ()=> window.open('https://meet.google.com/new','_blank');
  $('messengerBtn').onclick = ()=> window.open('https://www.messenger.com','_blank');
  if(st.token) { status.textContent='Saved token found. Refreshing...'; refresh(); }
})();
</script>
</body>
</html>
""";

    private static byte[] Json(object o) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o));
    private static byte[] Err(string msg) => Json(new { ok = false, error = msg });

    private void Dispatch(string method, string path, Dictionary<string, string> qs, Dictionary<string, string> headers, byte[] body, out int status, out byte[] resp, out string contentType)
    {
        status = 200; resp = Array.Empty<byte>(); contentType = "application/json";
        if (method == "OPTIONS") { status = 204; return; }

        if (path == "/ping" && method == "GET")
        {
            resp = Json(new { ok = true, service = "goos-phonelink", version = "1.0" });
            return;
        }

        if (path == "/pair" && method == "POST")
        {
            string code = "";
            try
            {
                using var doc = JsonDocument.Parse(body);
                code = doc.RootElement.TryGetProperty("code", out var c) ? (c.GetString() ?? "") : "";
            }
            catch { }
            if (!string.Equals(code.Trim(), PairCode, StringComparison.OrdinalIgnoreCase))
            {
                status = 403; resp = Err("Invalid pairing code. Get the latest code from GoOS."); return;
            }
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            lock (_sync)
            {
                _token = token;
                _paired = true;
                _lastSeen = DateTime.Now;
                _phoneName = "Android phone";
            }
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                string Str(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
                lock (_sync)
                {
                    _phoneName = string.IsNullOrWhiteSpace(Str("name")) ? "Android phone" : Str("name");
                    _wifi = Str("wifi");
                    _bluetooth = Str("bluetooth");
                    _carrier = Str("carrier");
                    if (root.TryGetProperty("battery", out var b) && b.TryGetInt32(out var bi)) _battery = bi;
                }
            }
            catch { }
            resp = Json(new { ok = true, token, pc = "GoOS", port = Port, ip = LocalIp(), pairCode = PairCode });
            return;
        }

        if (path == "/status" && method == "GET")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            var cmds = new List<string>();
            lock (_sync)
            {
                _lastSeen = DateTime.Now;
                while (_commands.Count > 0 && cmds.Count < 6) cmds.Add(_commands.Dequeue());
            }
            resp = Json(new { ok = true, commands = cmds, paired = true });
            return;
        }

        if (path == "/heartbeat" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                string Str(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
                lock (_sync)
                {
                    _lastSeen = DateTime.Now;
                    var nm = Str("name"); if (!string.IsNullOrWhiteSpace(nm)) _phoneName = nm;
                    var wf = Str("wifi"); if (!string.IsNullOrWhiteSpace(wf)) _wifi = wf;
                    var bt = Str("bluetooth"); if (!string.IsNullOrWhiteSpace(bt)) _bluetooth = bt;
                    var ca = Str("carrier"); if (!string.IsNullOrWhiteSpace(ca)) _carrier = ca;
                    if (root.TryGetProperty("battery", out var b) && b.TryGetInt32(out var bi)) _battery = bi;
                }
            }
            catch { }
            resp = Json(new { ok = true });
            return;
        }

        if (path == "/wallpaper" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            if (body.Length > 12 * 1024 * 1024) { status = 413; resp = Err("Wallpaper too large"); return; }
            lock (_sync) { _wallpaper = body; _lastSeen = DateTime.Now; }
            resp = Json(new { ok = true, size = body.Length });
            return;
        }

        if (path == "/screen" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            if (body.Length > 16 * 1024 * 1024) { status = 413; resp = Err("Frame too large"); return; }
            lock (_sync) { _phoneScreen = body; _phoneScreenAt = DateTime.Now; _lastSeen = DateTime.Now; }
            resp = Json(new { ok = true, size = body.Length });
            return;
        }

        if (path == "/message" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                string Str(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
                var msg = new PhoneMessageItem
                {
                    App = string.IsNullOrWhiteSpace(Str("app")) ? "Meta Messenger" : Str("app"),
                    Title = Str("title").Length > 80 ? Str("title")[..80] : Str("title"),
                    Text = Str("text").Length > 1000 ? Str("text")[..1000] : Str("text"),
                    Time = string.IsNullOrWhiteSpace(Str("time")) ? DateTime.Now.ToString("HH:mm") : Str("time"),
                };
                if (msg.Text.Length > 0 || msg.Title.Length > 0)
                {
                    lock (_sync)
                    {
                        _messages.Insert(0, msg);
                        while (_messages.Count > 100) _messages.RemoveAt(_messages.Count - 1);
                        _lastSeen = DateTime.Now;
                    }
                }
            }
            catch { }
            resp = Json(new { ok = true });
            return;
        }

        if (path == "/file" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            if (body.Length > 32 * 1024 * 1024) { status = 413; resp = Err("File too large (max 32 MB)"); return; }
            string rawName = qs.TryGetValue("name", out var nm) ? nm : "phone-file.bin";
            var safe = string.Concat(rawName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
            if (string.IsNullOrWhiteSpace(safe)) safe = "phone-file.bin";
            if (safe.Length > 120) safe = safe[^120..];
            try
            {
                var dest = Path.Combine(_filesDir, safe);
                File.WriteAllBytes(dest, body);
                lock (_sync)
                {
                    _files.Insert(0, new PhoneFileItem { Name = safe, Size = body.Length, SavedPath = dest, Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
                    while (_files.Count > 100) _files.RemoveAt(_files.Count - 1);
                    _lastSeen = DateTime.Now;
                }
                resp = Json(new { ok = true, saved = dest, size = body.Length });
            }
            catch (Exception ex) { status = 500; resp = Err("Save failed: " + ex.Message); }
            return;
        }

        if (path == "/unlock" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            try { UnlockRequested?.Invoke(); } catch { }
            resp = Json(new { ok = true });
            return;
        }

        if (path == "/unpair" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            ResetPairing();
            resp = Json(new { ok = true });
            return;
        }

        if (path == "/remote/info" && method == "GET")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            resp = Json(new { ok = true, width = GetSystemMetrics(0), height = GetSystemMetrics(1), paired = true });
            return;
        }

        if ((path == "/remote/frame" || path == "/remote/frame.jpg") && method == "GET")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            byte[]? frame;
            lock (_sync)
            {
                if (_remoteFrame == null || (DateTime.Now - _remoteFrameAt).TotalMilliseconds > 200)
                {
                    try { _remoteFrame = CaptureScreenJpeg(1280, 55); _remoteFrameAt = DateTime.Now; } catch { }
                }
                frame = _remoteFrame;
            }
            if (frame == null) { status = 500; resp = Err("Screen capture unavailable"); return; }
            resp = frame; contentType = "image/jpeg";
            return;
        }

        if (path == "/remote/input" && method == "POST")
        {
            if (!ValidToken(qs, out _)) { status = 401; resp = Err("Not paired"); return; }
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                string Str(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
                double Num(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : 0;
                string type = Str("type").ToLowerInvariant();
                double nx = Num("x"), ny = Num("y");
                int sw = Math.Max(1, GetSystemMetrics(0)), sh = Math.Max(1, GetSystemMetrics(1));
                if (type is "move" or "click" or "rightclick" or "down" or "up" or "dblclick")
                {
                    int px = (int)Math.Round(Math.Clamp(nx, 0, 1) * (sw - 1));
                    int py = (int)Math.Round(Math.Clamp(ny, 0, 1) * (sh - 1));
                    SetCursorPos(px, py);
                    if (type == "click") { mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); }
                    else if (type == "rightclick") { mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero); mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero); }
                    else if (type == "dblclick") { mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); }
                    else if (type == "down") mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                    else if (type == "up") mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                    RemoteInputCount++;
                }
                else if (type == "scroll")
                {
                    int delta = (int)Num("delta");
                    if (delta == 0) delta = 120;
                    mouse_event(0x0800, 0, 0, delta, UIntPtr.Zero);
                }
                else if (type == "key")
                {
                    string key = Str("key").ToLowerInvariant();
                    int vk = key switch { "backspace" => 0x08, "enter" => 0x0D, "esc" or "escape" => 0x1B, "tab" => 0x09, "space" => 0x20, "left" => 0x25, "up" => 0x26, "right" => 0x27, "down" => 0x28, "delete" => 0x2E, "win" => 0x5B, "alt" => 0x12, "ctrl" or "control" => 0x11, "shift" => 0x10, _ => 0 };
                    if (vk == 0x5B) { keybd_event(0x5B, 0, 0, UIntPtr.Zero); keybd_event(0x5B, 0, 2, UIntPtr.Zero); }
                    else if (vk != 0) { keybd_event((byte)vk, 0, 0, UIntPtr.Zero); keybd_event((byte)vk, 0, 2, UIntPtr.Zero); }
                    RemoteInputCount++;
                }
                else if (type == "text")
                {
                    var text = Str("text");
                    foreach (var ch in text)
                    {
                        short scan = VkKeyScan(ch);
                        if (scan == -1) continue;
                        byte vk = (byte)(scan & 0xFF);
                        bool shift = (scan & 0x100) != 0;
                        if (shift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
                        keybd_event(vk, 0, 0, UIntPtr.Zero);
                        keybd_event(vk, 0, 2, UIntPtr.Zero);
                        if (shift) keybd_event(0x10, 0, 2, UIntPtr.Zero);
                    }
                    RemoteInputCount++;
                }
                else if (type == "keys")
                {
                    // support combo like ctrl+alt+delete
                    var keys = new List<byte>();
                    if (root.TryGetProperty("keys", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var it in arr.EnumerateArray())
                        {
                            var k = (it.GetString() ?? "").ToLowerInvariant();
                            int vk = k switch { "backspace" => 0x08, "enter" => 0x0D, "esc" or "escape" => 0x1B, "tab" => 0x09, "space" => 0x20, "left" => 0x25, "up" => 0x26, "right" => 0x27, "down" => 0x28, "delete" => 0x2E, "win" => 0x5B, "alt" => 0x12, "ctrl" or "control" => 0x11, "shift" => 0x10, _ => 0 };
                            if (vk != 0) keys.Add((byte)vk);
                        }
                    }
                    foreach (var vk in keys) keybd_event(vk, 0, 0, UIntPtr.Zero);
                    for (int ki = keys.Count - 1; ki >= 0; ki--) keybd_event(keys[ki], 0, 2, UIntPtr.Zero);
                    if (keys.Count > 0) RemoteInputCount++;
                }
            }
            catch { }
            resp = Json(new { ok = true });
            return;
        }

        if ((path == "/" || path == "/link" || path == "/app" || path == "/index.html") && method == "GET")
        {
            contentType = "text/html; charset=utf-8";
            resp = Encoding.UTF8.GetBytes(WebAppHtml());
            return;
        }

        status = 404; resp = Err("Not found");
    }

    // ===================== PC screen capture / input for Remote Desktop =====================
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScan(char ch);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, uint dx, uint dy, int dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public static byte[] CaptureScreenJpeg(int maxWidth = 1280, int quality = 55)
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("No display available");
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;
        try
        {
            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32, biCompression = 0, biSizeImage = (uint)(w * h * 4) };
            hBitmap = CreateDIBSection(memDc, ref bi, 0, out var bits, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
            old = SelectObject(memDc, hBitmap);
            BitBlt(memDc, 0, 0, w, h, screenDc, 0, 0, 0x00CC0020 | 0x40000000);
            var bytes = new byte[w * h * 4];
            Marshal.Copy(bits, bytes, 0, bytes.Length);
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bytes, w * 4);
            src.Freeze();
            BitmapSource output = src;
            if (w > maxWidth && maxWidth > 0)
            {
                double scale = (double)maxWidth / w;
                var tb = new TransformedBitmap(src, new ScaleTransform(scale, scale));
                tb.Freeze();
                output = tb;
            }
            var encoder = new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 10, 95) };
            encoder.Frames.Add(BitmapFrame.Create(output));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }
        finally
        {
            try { if (old != IntPtr.Zero) SelectObject(memDc, old); } catch { }
            try { if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap); } catch { }
            try { DeleteDC(memDc); } catch { }
            try { ReleaseDC(IntPtr.Zero, screenDc); } catch { }
        }
    }
}
