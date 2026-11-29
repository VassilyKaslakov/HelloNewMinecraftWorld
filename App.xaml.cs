using System;
using System.Linq;
using System.Windows;
using Hnmw.Core;
using Hnmw.Ui;

namespace Hnmw;

public partial class App : Application
{
    private static void CrashLog(object ex)
    {
        try
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "HelloNewMinecraftWorld");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "crash.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) => { CrashLog(args.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => { CrashLog(args.ExceptionObject); };
        // 上次自更新留下的 .old / 残包，此刻旧进程已退出，可以清掉
        Hnmw.Core.UpdateService.Cleanup();
        // 自检：EasyTier 内嵌包能否释放 + 便携目录是否可用（不显示界面）
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                string dir = Hnmw.Core.EasyTierBundle.Ensure();
                Console.WriteLine("SELFTEST OK  bundle=" + dir);
                foreach (var f in System.IO.Directory.GetFiles(dir))
                    Console.WriteLine("  " + System.IO.Path.GetFileName(f));
                Console.WriteLine("exe dir = " + AppContext.BaseDirectory);
                Console.WriteLine("default game dir = " + AppConfig.DefaultGameDir());

                var st = Hnmw.Core.AppState.Current;
                string eff = st.EffectiveGameDirOfCurrent();
                Console.WriteLine("configured game dir = " + st.Config.GameDir);
                Console.WriteLine("effective game dir  = " + eff);
                string modsDir = System.IO.Path.Combine(eff, "mods");
                int jars = System.IO.Directory.Exists(modsDir)
                    ? System.IO.Directory.GetFiles(modsDir, "*.jar").Length : 0;
                Console.WriteLine("mods jars = " + jars + "   (" + modsDir + ")");
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hnmw-selftest-result.txt"),
                        "bundle=" + dir + Environment.NewLine +
                        "exe=" + AppContext.BaseDirectory + Environment.NewLine +
                        "configured=" + st.Config.GameDir + Environment.NewLine +
                        "effective=" + eff + Environment.NewLine +
                        "mods=" + jars + Environment.NewLine +
                        "last=" + st.Config.LastVersion + Environment.NewLine);
                }
                catch { }
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine("SELFTEST FAILED: " + ex);
                Shutdown(1);
            }
            return;
        }

        // 卸载：HNMW.exe --uninstall
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            Uninstaller.Run();
            Shutdown(0);
            return;
        }

        // 命令行自检模式：HNMW.exe --launch [版本 id]
        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--launch", StringComparison.OrdinalIgnoreCase))
        {
            var st = AppState.Current;
            string want = e.Args.Length > 1 ? e.Args[1] : st.Config.LastVersion;
            var version = st.Versions.FirstOrDefault(v => v.Id == want) ?? st.Versions.FirstOrDefault();
            var java = st.PreferredJava;
            if (version == null || java == null) { Shutdown(2); return; }
            try
            {
                new LaunchService(st.Config).Start(version, java);
                Shutdown(0);
            }
            catch
            {
                Shutdown(3);
            }
            return;
        }
        base.OnStartup(e);
    }
}

