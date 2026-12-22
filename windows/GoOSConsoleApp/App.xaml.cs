using System;
using System.IO;
using System.Windows;
namespace GoOSConsoleApp;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var args = e.Args ?? Array.Empty<string>();
        var idx = Array.IndexOf(args, "--build-iso");
        if (idx >= 0 && idx + 1 < args.Length)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                var outPath = Path.GetFullPath(args[idx + 1]);
                var exeDir = AppDomain.CurrentDomain.BaseDirectory;
                var ws = idx + 2 < args.Length ? Path.GetFullPath(args[idx + 2]) : Directory.GetCurrentDirectory();
                IsoBuilder.Build(outPath, exeDir, ws, "GOOS_2_6_6");
                Console.WriteLine("ISO_BUILT " + outPath + " " + new FileInfo(outPath).Length);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "goos-iso-error.txt"), ex.ToString()); } catch { }
                Console.Error.WriteLine("ISO_FAILED " + ex.Message);
                Shutdown(1);
            }
            return;
        }
        base.OnStartup(e);
        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
