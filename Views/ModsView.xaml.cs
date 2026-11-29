using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class ModsView : UserControl
{
    private readonly MainWindow _owner;

    public ModsView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Reload();
    }

    public void Reload()
    {
        var st = AppState.Current;
        var cfg = st.Config;
        string gameDir = st.EffectiveGameDirOfCurrent();   // 版本隔离时指向 versions\<id>\
        string dir = ModScanner.ModsDir(gameDir);
        var mods = ModScanner.Scan(gameDir);
        LstMods.ItemsSource = mods;
        TxtDir.Text = dir;
        TxtSummary.Text = $"{mods.Count(m => m.Enabled)} 个启用 / {mods.Count(m => !m.Enabled)} 个禁用";
        TxtInfo.Text = Directory.Exists(dir) ? "" : "当前游戏目录下没有 mods 文件夹";
        _owner.Status("模组：" + TxtSummary.Text);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "选择整合包 zip", Filter = "整合包|*.zip" };
        if (dlg.ShowDialog() != true) return;
        string gameDir = AppState.Current.Config.GameDir;
        TxtInfo.Text = "正在导入 " + Path.GetFileName(dlg.FileName) + " …";
        try
        {
            var progress = new Progress<string>(s => TxtInfo.Text = s);
            var result = await ModpackImporter.ImportAsync(dlg.FileName, gameDir, progress, System.Threading.CancellationToken.None);
            AppState.Current.Reload();
            Reload();
            _owner.RefreshFooter();
            TxtInfo.Text = result.Summary;
            if (result.Notes.Count > 0)
                MessageBox.Show(string.Join(Environment.NewLine, result.Notes), "整合包导入");
        }
        catch (Exception ex)
        {
            TxtInfo.Text = "导入失败：" + ex.Message;
            MessageBox.Show(ex.Message, "导入失败");
        }
    }

    private void OpenDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = ModScanner.ModsDir(AppState.Current.Config.GameDir);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ModEntry mod) return;
        try
        {
            ModScanner.Toggle(mod);
            Reload();
            TxtInfo.Text = $"{mod.FileName} → {(mod.Enabled ? "已启用" : "已禁用")}";
        }
        catch (Exception ex)
        {
            MessageBox.Show("切换失败：" + ex.Message, "Hello New Minecraft World");
        }
    }
}
