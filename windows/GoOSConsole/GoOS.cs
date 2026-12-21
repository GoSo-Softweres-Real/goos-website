using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;

class GoOSConsole {
    static string Root = AppDomain.CurrentDomain.BaseDirectory;
    static string DataDir = Path.Combine(Root, "data");
    static string LibFile = Path.Combine(DataDir, "library.json");
    static JavaScriptSerializer J = new JavaScriptSerializer();
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Directory.CreateDirectory(DataDir);
        Application.Run(new ConsoleForm());
    }
    class Game { public string name=""; public string path=""; }
    class ConsoleForm : Form {
        ListBox list = new ListBox(); List<Game> games = new List<Game>(); Label status = new Label();
        public ConsoleForm(){
            Text="GoOS - Gaming Console (GoSo Softwares)"; Width=1280; Height=720; StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(10,16,20); ForeColor=Color.FromArgb(234,242,247); FormBorderStyle=FormBorderStyle.None; WindowState=FormWindowState.Maximized;
            Panel top = new Panel(){Dock=DockStyle.Top, Height=90, BackColor=Color.FromArgb(16,24,30)};
            Label brand = new Label(){Text="GoOS", Font=new Font("Segoe UI",34,FontStyle.Bold), ForeColor=Color.FromArgb(126,215,167), AutoSize=true, Location=new Point(30,18)};
            Label sub = new Label(){Text="Gaming Console  •  Just Play. Play Anywhere.  •  GoSo Softwares", Font=new Font("Segoe UI",12), ForeColor=Color.FromArgb(154,168,179), AutoSize=true, Location=new Point(160,40)};
            top.Controls.Add(brand); top.Controls.Add(sub);
            Panel left = new Panel(){Dock=DockStyle.Left, Width=360, BackColor=Color.FromArgb(16,24,30), Padding=new Padding(20)};
            Label lib = new Label(){Text="LIBRARY", ForeColor=Color.FromArgb(126,215,167), Font=new Font("Segoe UI",12,FontStyle.Bold), Dock=DockStyle.Top, Height=30};
            list.Dock=DockStyle.Fill; list.BackColor=Color.FromArgb(20,28,34); list.ForeColor=Color.White; list.Font=new Font("Segoe UI",12); list.BorderStyle=BorderStyle.None;
            left.Controls.Add(list); left.Controls.Add(lib);
            Panel right = new Panel(){Dock=DockStyle.Fill, Padding=new Padding(24)};
            Label mode = new Label(){Text="GoOS Game Mode", Font=new Font("Segoe UI",28,FontStyle.Bold), ForeColor=Color.White, Dock=DockStyle.Top, Height=60};
            Label hint = new Label(){Text="Portable gaming console. No bootable USB. Plug in = Open. Plug out = Close.", ForeColor=Color.FromArgb(154,168,179), Dock=DockStyle.Top, Height=40, Font=new Font("Segoe UI",11)};
            FlowLayoutPanel btns = new FlowLayoutPanel(){Dock=DockStyle.Top, Height=220, FlowDirection=FlowDirection.TopDown, WrapContents=false};
            Button play = Mk("PLAY"); Button add = Mk("Add Game"); Button remove = Mk("Remove"); Button tracker = Mk("Tracker / Map");
            Button exit = Mk("Exit to Desktop");
            play.Click+=(s,e)=>Launch(); add.Click+=(s,e)=>Add(); remove.Click+=(s,e)=>Remove(); tracker.Click+=(s,e)=>OpenTracker(); exit.Click+=(s,e)=>Close();
            btns.Controls.AddRange(new Control[]{play,add,remove,tracker,exit});
            status.Dock=DockStyle.Bottom; Height=30; status.ForeColor=Color.FromArgb(126,215,167); status.Text="Ready";
            right.Controls.Add(status); right.Controls.Add(btns); right.Controls.Add(hint); right.Controls.Add(mode);
            Controls.Add(right); Controls.Add(left); Controls.Add(top);
            LoadLib(); RefreshList();
            this.KeyDown += (s,e)=>{ if(e.KeyCode==Keys.Escape) Close(); };
        }
        Button Mk(string t){ var b=new Button(){Text=t, Width=320, Height=48, Margin=new Padding(0,0,0,10), FlatStyle=FlatStyle.Flat, BackColor=Color.FromArgb(26,37,45), ForeColor=Color.White, Font=new Font("Segoe UI",12,FontStyle.Bold), TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(12,0,0,0)}; b.FlatAppearance.BorderColor=Color.FromArgb(42,58,69); return b; }
        void LoadLib(){ try{ if(File.Exists(LibFile)){ var arr=J.Deserialize<List<Dictionary<string,object>>>(File.ReadAllText(LibFile)); games.Clear(); foreach(var d in arr){ games.Add(new Game{ name=d.ContainsKey("name")&&d["name"]!=null?d["name"].ToString():"Game", path=d.ContainsKey("path")&&d["path"]!=null?d["path"].ToString():""}); } } } catch{} }
        void SaveLib(){ var arr=new List<Dictionary<string,string>>(); foreach(var g in games) arr.Add(new Dictionary<string,string>{{"name",g.name},{"path",g.path}}); File.WriteAllText(LibFile,J.Serialize(arr)); }
        void RefreshList(){ list.Items.Clear(); foreach(var g in games) list.Items.Add(g.name); }
        void Add(){ var o=new OpenFileDialog{Filter="Games/Apps|*.exe;*.lnk;*.bat;*.url|All files|*.*"}; if(o.ShowDialog()!=DialogResult.OK) return; games.Add(new Game{name=Path.GetFileNameWithoutExtension(o.FileName), path=o.FileName}); SaveLib(); RefreshList(); status.Text="Added"; }
        void Remove(){ if(list.SelectedIndex<0) return; games.RemoveAt(list.SelectedIndex); SaveLib(); RefreshList(); }
        void Launch(){ if(list.SelectedIndex<0){ MessageBox.Show("Select a game."); return; } var g=games[list.SelectedIndex]; try{ Process.Start(new ProcessStartInfo(g.path){UseShellExecute=true}); status.Text="Launched "+g.name; } catch(Exception ex){ MessageBox.Show(ex.Message); } }
        void OpenTracker(){ try{ var p=Path.Combine(Root,"tracker","tracker.html"); if(File.Exists(p)) Process.Start(new ProcessStartInfo(p){UseShellExecute=true}); else MessageBox.Show("Tracker not found on USB."); } catch{} }
    }
}