using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace Hnmw.Setup;

public partial class MainWindow : Window
{
    private const string AppName = "Hello New Minecraft World";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HelloNewMinecraftWorld";
    private const string PayloadName = "Hnmw.Setup.payload.zip";

    public MainWindow()
    {
        InitializeComponent();
        TxtDir.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HelloNewMinecraftWorld");

        string exePath = Environment.ProcessPath ?? "";
        DateTime buildTime = DateTime.Now;
        try { if (File.Exists(exePath)) buildTime = File.GetLastWriteTime(exePath); } catch { }
        string verText = "0.9.1", buildText = "261101";
        try
        {
            var attr = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                System.Reflection.Assembly.GetExecutingAssembly(), typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            string info = attr?.InformationalVersion ?? "";
            int lp = info.IndexOf('('), rp = info.IndexOf(')');
            if (lp >= 0 && rp > lp) buildText = info.Substring(lp + 1, rp - lp - 1).Trim();
            string head = lp > 0 ? info.Substring(0, lp).Trim() : info.Trim();
            if (head.Length > 0) verText = head;
        }
        catch { }
        TxtVersion.Text = "安装程序  v" + verText + "（内部 " + buildText + "）" +
                          "  ·  构建 " + buildTime.ToString("yyyy-MM-dd HH:mm");
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择安装目录" };
        if (dlg.ShowDialog() == true) TxtDir.Text = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        string dir = TxtDir.Text.Trim();
        if (string.IsNullOrWhiteSpace(dir))
        {
            MessageBox.Show("请选择安装目录。", AppName);
            return;
        }

        BtnInstall.IsEnabled = false;
        BtnCancel.IsEnabled = false;
        Prg.Value = 0;

        var progress = new Progress<(int percent, string text)>(p =>
        {
            Prg.Value = p.percent;
            TxtStatus.Text = p.text;
        });

        try
        {
            await Task.Run(() => RunOnSta(() => Install(dir, progress)));

            if (ChkLaunch.IsChecked == true)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(dir, "HelloNewMinecraftWorld.exe"))
                    { UseShellExecute = true, WorkingDirectory = dir });
                }
                catch { }
            }

            MessageBox.Show("安装完成！\n\n可以在「设置 → 应用」里卸载。", AppName);
            Close();
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "安装失败：" + ex.Message;
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hnmw-setup-crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
            MessageBox.Show("安装失败：" + Environment.NewLine + Environment.NewLine +
                            ex.GetType().Name + ": " + ex.Message + Environment.NewLine + Environment.NewLine +
                            "日志：" + System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hnmw-setup-crash.log"),
                            AppName);
            BtnInstall.IsEnabled = true;
            BtnCancel.IsEnabled = true;
        }
    }

    /// <summary>WScript.Shell 是 STA COM 组件，必须在新开的 STA 线程里调用。</summary>
    /// <summary>无界面自测安装：验证解包 / 快捷方式 / 注册表容错。</summary>
    public static int SelfInstall(string dir)
    {
        try
        {
            var w = new MainWindow();
            var progress = new Progress<(int, string)>(p =>
                Console.WriteLine("  " + p.Item1 + "%  " + p.Item2));
            w.Install(dir, progress);
            Console.WriteLine("SELFINSTALL OK -> " + dir);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("SELFINSTALL FAILED: " + ex);
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "hnmw-setup-crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine);
            }
            catch { }
            return 1;
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception error = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException(error.Message, error);
    }

    private void Install(string dir, IProgress<(int, string)> progress)
    {
        progress.Report((2, "创建目录…"));
        Directory.CreateDirectory(dir);

        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(PayloadName)
                           ?? throw new InvalidOperationException("安装包内缺少 payload.zip");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        int total = zip.Entries.Count(e => !string.IsNullOrEmpty(e.Name));
        int done = 0;
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string target = Path.Combine(dir, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
            done++;
            if (done % 2 == 0 || done == total)
                progress.Report((5 + done * 85 / Math.Max(1, total), $"释放文件 {done}/{total}"));
        }

        string exePath = Path.Combine(dir, "HelloNewMinecraftWorld.exe");
        if (!File.Exists(exePath)) throw new FileNotFoundException("释放后找不到主程序", exePath);

        progress.Report((92, "创建快捷方式…"));
        if (ChkDesktop.IsChecked == true)
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"), exePath, dir);
        if (ChkStartMenu.IsChecked == true)
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk"), exePath, dir);

        progress.Report((96, "写入注册表（控制面板卸载项）…"));
        try { WriteUninstallRegistry(dir, exePath); }
        catch (Exception ex)
        {
            progress.Report((98, "注册表写入失败（不影响程序使用）：" + ex.Message));
        }
        progress.Report((100, "安装完成"));
    }

    /// <summary>用独立的 PowerShell 进程建快捷方式：彻底避开进程内 COM 的 STA/线程问题。</summary>
    private static void CreateShortcut(string lnkPath, string targetExe, string workingDir)
    {
        try
        {
            string q(string v) => v.Replace("'", "''");
            string script =
                "$s = (New-Object -ComObject WScript.Shell).CreateShortcut('" + q(lnkPath) + "');" +
                "$s.TargetPath = '" + q(targetExe) + "';" +
                "$s.WorkingDirectory = '" + q(workingDir) + "';" +
                "$s.IconLocation = '" + q(targetExe) + ",0';" +
                "$s.Description = '" + q(AppName) + "';" +
                "$s.Save()";

            string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc != null && !proc.WaitForExit(20000))
            {
                try { proc.Kill(); } catch { }
            }
        }
        catch
        {
            // 快捷方式失败不影响安装主体
        }
    }

    private static void WriteUninstallRegistry(string dir, string exePath)
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", "0.9.1");
        key.SetValue("BuildNumber", "261101");
        key.SetValue("Publisher", "VassilyKaslakov");
        key.SetValue("InstallLocation", dir);
        key.SetValue("DisplayIcon", exePath + ",0");
        key.SetValue("UninstallString", "\"" + exePath + "\" --uninstall");
        key.SetValue("QuietUninstallString", "\"" + exePath + "\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        try
        {
            long size = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
        }
        catch { }
    }
}



