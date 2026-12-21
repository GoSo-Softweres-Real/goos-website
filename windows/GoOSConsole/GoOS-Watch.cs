using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class GoOSWatch {
    static Process app = null;
    static bool wasPresent = false;
    static string logPath = "";
    [STAThread] static void Main(){
        try {
            bool created; using(Mutex m=new Mutex(true,"GoOS_USB_Watch_GoSo",out created)){
                if(!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string rootGuess = AppDomain.CurrentDomain.BaseDirectory;
                logPath = Path.Combine(rootGuess, "data", "watch.log");
                try { Directory.CreateDirectory(Path.Combine(rootGuess,"data")); } catch {}
                Log("watch start");
                NotifyIcon tray = new NotifyIcon();
                tray.Icon = System.Drawing.SystemIcons.Application;
                tray.Text = "GoOS Portable Console";
                tray.Visible = true;
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Items.Add("Open GoOS", null, (s,e)=>OpenNow());
                menu.Items.Add("Open Tracker", null, (s,e)=>OpenTracker());
                menu.Items.Add("Exit Watcher", null, (s,e)=>{ string r=FindRoot(); KillApp(); if(r!=null) UpdateStatus(r,false); tray.Visible=false; Application.Exit(); });
                tray.ContextMenuStrip = menu;
                tray.DoubleClick += (s,e)=>OpenNow();
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 2000;
                t.Tick += (s,e)=>Check();
                t.Start();
                Check();
                Application.Run();
            }
        } catch (Exception ex) {
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"watch-error.txt"), ex.ToString()); } catch {}
        }
    }
    static void Log(string msg){ try { File.AppendAllText(logPath, DateTime.Now.ToString("s") + " " + msg + Environment.NewLine); } catch {} }
    static string FindRoot(){
        try {
            string self = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string selfRoot = Path.GetPathRoot(self);
            if (!string.IsNullOrEmpty(selfRoot)) {
                string marker = Path.Combine(selfRoot, "README-GoOS.txt");
                string exe = Path.Combine(selfRoot, "GoOS.exe");
                if (File.Exists(marker) && File.Exists(exe)) return selfRoot;
            }
            foreach(DriveInfo d in DriveInfo.GetDrives().Where(d=>d.IsReady && (d.DriveType==DriveType.Removable || d.DriveType==DriveType.Fixed))){
                string root=d.RootDirectory.FullName;
                if(File.Exists(Path.Combine(root,"GoOS.exe")) && File.Exists(Path.Combine(root,"README-GoOS.txt"))) return root;
            }
        } catch {}
        return null;
    }
    static void Check(){
        try{
            string root = FindRoot();
            bool present = root!=null;
            if(present && !wasPresent){
                wasPresent=true;
                UpdateStatus(root, true);
                if(app==null||app.HasExited) Launch(root);
                Log("plugged in / present -> launch");
            } else if(!present && wasPresent){
                wasPresent=false;
                Log("unplugged -> close");
                KillApp();
            } else if (present) {
                UpdateStatus(root, true);
            }
        } catch (Exception ex) { Log("check err "+ex.Message); }
    }
    static void OpenNow(){ string r=FindRoot(); if(r!=null) { if(app==null||app.HasExited) Launch(r); } else { MessageBox.Show("GoOS USB not detected."); } }
    static void OpenTracker(){ string r=FindRoot(); if(r==null) r=AppDomain.CurrentDomain.BaseDirectory; string p=Path.Combine(r,"tracker","tracker.html"); if(File.Exists(p)) Process.Start(new ProcessStartInfo(p){UseShellExecute=true}); else MessageBox.Show("Tracker not found."); }
    static void Launch(string root){
        try{
            string exe = Path.Combine(root,"GoOS.exe");
            if(File.Exists(exe)){
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.UseShellExecute=true;
                psi.WorkingDirectory=root;
                app = Process.Start(psi);
                Log("launched "+exe);
            } else { Log("missing exe"); }
        } catch (Exception ex) { Log("launch err "+ex.Message); }
    }
    static void KillApp(){
        try{
            if(app!=null && !app.HasExited){
                try { app.CloseMainWindow(); app.WaitForExit(1500); } catch {}
                if(!app.HasExited) { try { app.Kill(); } catch {} }
                Log("killed app");
            }
        } catch (Exception ex) { Log("kill err "+ex.Message); }
        app=null;
        try { KillGoOSProcesses(); } catch {}
    }
    static void KillGoOSProcesses(){
        try {
            foreach(var p in Process.GetProcessesByName("GoOS")){
                try {
                    string path = "";
                    try { path = p.MainModule.FileName; } catch { path = ""; }
                    // kill GoOS processes that look like our console (from removable/usb or same name)
                    if(string.IsNullOrEmpty(path) || path.IndexOf("GoOS.exe", StringComparison.OrdinalIgnoreCase) >= 0){
                        try { if(!p.HasExited){ p.CloseMainWindow(); p.WaitForExit(800); if(!p.HasExited) p.Kill(); } } catch {}
                    }
                } catch {}
            }
        } catch {}
    }
    static void UpdateStatus(string root, bool pluggedIn){
        try {
            string statusPath = Path.Combine(root, "tracker", "status.json");
            string dir = Path.GetDirectoryName(statusPath);
            if(dir!=null) Directory.CreateDirectory(dir);
            string lat="null"; string lon="null";
            if (File.Exists(statusPath)) {
                string old = File.ReadAllText(statusPath);
                string la = ExtractJsonValue(old, "lat");
                string lo = ExtractJsonValue(old, "lon");
                if(la!=null) lat=la;
                if(lo!=null) lon=lo;
            }
            string json = "{\"pluggedIn\":"+(pluggedIn?"true":"false")+",\"lastSeen\":\""+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\",\"lat\":"+lat+",\"lon\":"+lon+",\"device\":\"GoOS Portable Console\"}";
            File.WriteAllText(statusPath, json);
        } catch {}
    }
    static string ExtractJsonValue(string json, string key){
        try {
            string needle = "\""+key+"\":";
            int i = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if(i<0) return null;
            i += needle.Length;
            string rest = json.Substring(i).TrimStart();
            if(rest.StartsWith("null")) return "null";
            int end = 0;
            while(end < rest.Length && "0123456789.-+eE\"".IndexOf(rest[end])>=0) end++;
            string val = rest.Substring(0,end).Trim().Trim('"');
            if(string.IsNullOrWhiteSpace(val)) return null;
            return val;
        } catch { return null; }
    }
}