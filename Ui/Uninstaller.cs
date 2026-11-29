using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Hnmw.Ui;

/// <summary>卸载：删注册表项、快捷方式，然后等进程退出后删自己。</summary>
public static class Uninstaller
{
    public const string AppName = "Hello New Minecraft World";
    public const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HelloNewMinecraftWorld";

    public static void Run()
    {
        var answer = MessageBox.Show(
            "确定要卸载 Hello New Minecraft World 吗？\n\n" +
            "将删除：程序文件、开始菜单与桌面快捷方式、控制面板里的卸载项。\n" +
            "保留：%APPDATA%\\HelloNewMinecraftWorld 里的配置与日志。",
            "卸载 " + AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        if (!IsElevated())
        {
            if (RelaunchElevated("--uninstall")) return;
            MessageBox.Show("卸载需要管理员权限，当前无法提权。", "卸载失败");
            return;
        }

        try
        {
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKeyPath, false);
        }
        catch (Exception ex)
        {
            MessageBox.Show("删除注册表项失败：" + ex.Message, "卸载");
        }

        DeleteShortcuts();

        string dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        MessageBox.Show("卸载完成，程序目录会在窗口关闭后删除。", "卸载 " + AppName);

        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{dir}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch { }
    }

    private static void DeleteShortcuts()
    {
        var paths = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
        };
        foreach (var p in paths)
        {
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
    }

    public static bool IsElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static bool RelaunchElevated(string args)
    {
        try
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            Process.Start(new ProcessStartInfo(exe, args) { Verb = "runas", UseShellExecute = true });
            Application.Current?.Shutdown();
            return true;
        }
        catch { return false; }
    }
}
