using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;
using Microsoft.Win32;

namespace Hnmw.Views;

public partial class SettingsView : UserControl
{
    private readonly MainWindow _owner;
    private bool _loading;

    public SettingsView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    public void ReloadFromState()
    {
        _loading = true;
        var st = AppState.Current;
        TxtGameDir.Text = st.Config.GameDir;
        TxtJava.Text = st.Config.JavaPath;
        SldMem.Value = Math.Clamp(st.Config.MemoryMb, 1024, 16384);
        RunMem.Text = ((int)SldMem.Value) + " MB";

        CmbDetected.ItemsSource = null;
        CmbDetected.ItemsSource = st.Javas;
        CmbDetected.SelectedItem = st.Javas.FirstOrDefault(j => j.Path == st.Config.JavaPath);

        CmbSource.SelectedIndex = st.Config.DownloadSource == "official" ? 1 : 0;
        TxtJvmArgs.Text = st.Config.ExtraJvmArgs ?? "";
        ChkHide.IsChecked = st.Config.HideOnLaunch;
        ChkClose.IsChecked = st.Config.CloseOnGameExit;
        TxtInfo.Text = $"已扫描：{st.Versions.Count} 个版本 · {st.Javas.Count} 个 Java · 配置目录 " + ConfigDir;
        _loading = false;
    }

    private static string ConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HelloNewMinecraftWorld");

    private void BrowseGameDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择 .minecraft 目录", InitialDirectory = TxtGameDir.Text };
        if (dlg.ShowDialog() == true) TxtGameDir.Text = dlg.FolderName;
    }

    private void OpenGameDir_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", TxtGameDir.Text) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void BrowseJava_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择 javaw.exe", Filter = "Java|javaw.exe;java.exe" };
        if (dlg.ShowDialog() == true) TxtJava.Text = dlg.FileName;
    }

    private void RescanJava_Click(object sender, RoutedEventArgs e)
    {
        var javas = JavaFinder.FindAll();
        CmbDetected.ItemsSource = null;
        CmbDetected.ItemsSource = javas;
        TxtInfo.Text = "重新检测到 " + javas.Count + " 个 Java";
    }

    private void Detected_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbDetected.SelectedItem is JavaInfo j) TxtJava.Text = j.Path;
    }

    private void Mem_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RunMem == null) return;
        RunMem.Text = ((int)SldMem.Value) + " MB";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var st = AppState.Current;
        st.Config.GameDir = TxtGameDir.Text.Trim();
        st.Config.JavaPath = TxtJava.Text.Trim();
        st.Config.MemoryMb = (int)SldMem.Value;
        st.Config.DownloadSource = (CmbSource.SelectedItem as ComboBoxItem)?.Tag as string ?? "bmclapi";
        st.Config.ExtraJvmArgs = TxtJvmArgs.Text.Trim();
        st.Config.HideOnLaunch = ChkHide.IsChecked == true;
        st.Config.CloseOnGameExit = ChkClose.IsChecked == true;
        st.Config.Save();

        st.Reload();
        st.Save();
        _owner.RefreshFooter();
        ReloadFromState();
        TxtInfo.Text = "已保存 · " + st.Versions.Count + " 个版本 · " + st.Javas.Count + " 个 Java";
        _owner.Status("设置已保存");
    }

    private void OpenConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            Process.Start(new ProcessStartInfo("explorer.exe", ConfigDir) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }

    private void Rescan_Click(object sender, RoutedEventArgs e)
    {
        AppState.Current.Reload();
        ReloadFromState();
        _owner.Status("已重新扫描：" + AppState.Current.Versions.Count + " 个版本");
    }
}
