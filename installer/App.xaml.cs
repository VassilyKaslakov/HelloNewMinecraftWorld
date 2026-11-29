using System;
using System.IO;
using System.Windows;

namespace Hnmw.Setup;

public partial class App : Application
{
    private static readonly string StartLog = Path.Combine(Path.GetTempPath(), "hnmw-setup-start.log");

    private static void Trace(string s)
    {
        try { File.AppendAllText(StartLog, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + Environment.NewLine); } catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) => Trace("DISPATCHER EXCEPTION " + args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Trace("DOMAIN EXCEPTION " + args.ExceptionObject);
        Trace("start args=" + string.Join(" ", e.Args));

        // 无界面安装自测： --test-install <目录>
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--test-install", StringComparison.OrdinalIgnoreCase))
        {
            string dir = e.Args.Length > 1 ? e.Args[1] : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hnmw-selfinstall");
            int code = Hnmw.Setup.MainWindow.SelfInstall(dir);
            Shutdown(code);
            return;
        }

        // 自检：只构造窗口验证 XAML 能否加载，不显示界面
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var w = new MainWindow();
                Trace("selftest OK");
                Console.WriteLine("SELFTEST OK");
                w.Close();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Trace("selftest FAILED " + ex);
                try { Console.WriteLine("SELFTEST FAILED: " + ex.Message); } catch { }
                Shutdown(1);
            }
            return;
        }

        base.OnStartup(e);
    }
}
