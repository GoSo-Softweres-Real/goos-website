using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class GoOSAuto
{
    static Process started = null;
    static string lastRoot = null;

    [STAThread]
    static void Main()
    {
        bool created;
        using (Mutex m = new Mutex(true, "GoOS_AutoLauncher_GoSoSoftwares", out created))
        {
            if (!created) return;
            Application.EnableVisualStyles();
            NotifyIcon tray = new NotifyIcon();
            tray.Icon = System.Drawing.SystemIcons.Application;
            tray.Text = "GoOS Auto Launcher (GoSo Softwares)";
            tray.Visible = true;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open GoOS", null, (s,e) => OpenGoOS());
            menu.Items.Add("Exit", null, (s,e) => { tray.Visible=false; Application.Exit(); });
            tray.ContextMenuStrip = menu;

            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 2000;
            t.Tick += (s,e) => Check();
            t.Start();
            Check();
            Application.Run();
        }
    }

    static void Check()
    {
        try {
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Removable || d.DriveType == DriveType.Fixed));
            string found = null;
            foreach (var d in drives)
            {
                string root = d.RootDirectory.FullName;
                string bat = Path.Combine(root, "GoOS-Portable", "GoOS-Portable.bat");
                string marker = Path.Combine(root, "README-GoOS.txt");
                if (File.Exists(bat) && File.Exists(marker)) { found = bat; lastRoot = root; break; }
            }

            if (found != null)
            {
                if (started == null || started.HasExited)
                {
                    started = Process.Start(new ProcessStartInfo(found) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(found) });
                }
            }
            else
            {
                // unplugged
                if (started != null && !started.HasExited)
                {
                    try { started.CloseMainWindow(); } catch {}
                    try { if (!started.HasExited) started.Kill(); } catch {}
                }
                started = null;
                lastRoot = null;
            }
        } catch {}
    }

    static void OpenGoOS()
    {
        try {
            var drives = DriveInfo.GetDrives().Where(d => d.IsReady);
            foreach (var d in drives)
            {
                string bat = Path.Combine(d.RootDirectory.FullName, "GoOS-Portable", "GoOS-Portable.bat");
                if (File.Exists(bat)) { Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat) }); return; }
            }
            MessageBox.Show("GoOS USB not found. Plug in your GoOS Portable USB.", "GoOS", MessageBoxButtons.OK, MessageBoxIcon.Information);
        } catch {}
    }
}