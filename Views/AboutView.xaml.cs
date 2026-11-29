using System;
using System.IO;
using System.Reflection;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class AboutView : UserControl
{
    public AboutView(MainWindow owner)
    {
        InitializeComponent();
        Reload();
    }

    public void Reload()
    {
        string version = "0.9.3", build = "261129";
        try
        {
            var attr = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                Assembly.GetExecutingAssembly(), typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            string info = attr?.InformationalVersion ?? "";
            int lp = info.IndexOf('('), rp = info.IndexOf(')');
            if (lp >= 0 && rp > lp) build = info.Substring(lp + 1, rp - lp - 1).Trim();
            string head = lp > 0 ? info.Substring(0, lp).Trim() : info.Trim();
            if (head.Length > 0) version = head;
        }
        catch { }
        TxtName.Text = AppState.Current.Config.LauncherName;
        TxtVersion.Text = "版本 v" + version + "（内部版本 " + build + "）" +
                          "   ·   .NET 9 / WPF   ·   单文件发布";
        TxtAuthor.Text = "作者：VassilyKaslakov";

        string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HelloNewMinecraftWorld");
        TxtPaths.Text =
            "配置：" + Path.Combine(appData, "config.json") + Environment.NewLine +
            "日志：" + Path.Combine(appData, "logs") + Environment.NewLine +
            "游戏目录：" + AppState.Current.Config.GameDir;
    }
}
