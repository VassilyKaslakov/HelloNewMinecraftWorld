using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Hnmw.Core;
using Microsoft.Win32;

namespace Hnmw.Views;

public partial class SettingsView : UserControl
{
    private readonly MainWindow _owner;
    private readonly DispatcherTimer _autoSave;
    private bool _loading;
    private bool _updateBusy;

    public SettingsView(MainWindow owner)
    {
        // XAML 初始化时 Slider 会因 Minimum->Value 强制赋值触发 ValueChanged，
        // 那时 _autoSave 还没建，必须先挡住自动保存
        _loading = true;
        InitializeComponent();
        _owner = owner;

        // 文本框改动后停手 600ms 再落盘，避免每敲一个字就写一次 config.json
        _autoSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _autoSave.Tick += (_, _) => { _autoSave.Stop(); ApplyAndSave(); };
        _loading = false;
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
        ChkAutoUpdate.IsChecked = st.Config.AutoCheckUpdate;
        TxtUpdateVersion.Text = "当前版本 v" + UpdateService.CurrentVersion.ToString(3) +
                                (UpdateService.CanSelfUpdate ? "" : "（调试运行，不支持自更新）");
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
        QueueAutoSave();
    }

    // ---------- 自动保存（没有保存按钮，任何改动都落盘） ----------

    private void Field_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        QueueAutoSave();
    }

    private void Source_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        SaveNow();
    }

    private void Check_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SaveNow();
    }

    /// <summary>文本框/滑杆：停手 600ms 再存，避免敲一个字写一次。</summary>
    private void QueueAutoSave()
    {
        if (_loading || _autoSave == null) return;
        _autoSave.Stop();
        _autoSave.Start();
    }

    private void SaveNow()
    {
        _autoSave.Stop();
        ApplyAndSave();
    }

    private void ApplyAndSave()
    {
        if (_loading) return;
        var st = AppState.Current;

        string newGameDir = TxtGameDir.Text.Trim();
        if (newGameDir.Length == 0) newGameDir = st.Config.GameDir; // 删空时先保留旧值，等用户重新填
        bool gameDirChanged = !string.Equals(newGameDir, st.Config.GameDir, StringComparison.OrdinalIgnoreCase);

        st.Config.GameDir = newGameDir;
        st.Config.JavaPath = TxtJava.Text.Trim();
        st.Config.MemoryMb = (int)SldMem.Value;
        st.Config.DownloadSource = (CmbSource.SelectedItem as ComboBoxItem)?.Tag as string ?? "bmclapi";
        st.Config.ExtraJvmArgs = TxtJvmArgs.Text.Trim();
        st.Config.HideOnLaunch = ChkHide.IsChecked == true;
        st.Config.CloseOnGameExit = ChkClose.IsChecked == true;
        st.Config.AutoCheckUpdate = ChkAutoUpdate.IsChecked == true;
        st.Config.Save();

        if (gameDirChanged) st.Reload(); // 只有游戏目录变了才重扫版本，避免拖慢保存
        _owner.RefreshFooter();
        TxtInfo.Text = $"已自动保存 · {st.Versions.Count} 个版本 · {st.Javas.Count} 个 Java · 配置目录 " + ConfigDir;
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

    // ---------- 自更新 ----------

    private static string VerText => UpdateService.CurrentVersion.ToString(3);

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_updateBusy) return;
        if (!UpdateService.CanSelfUpdate)
        {
            TxtUpdate.Text = "当前是调试/非发布版进程，无法替换自身。请用发布版 exe，或到 Release 页手动下载。";
            return;
        }

        _updateBusy = true;
        BtnCheckUpdate.IsEnabled = false;
        try
        {
            TxtUpdate.Text = "正在检查更新…";
            var rel = await UpdateService.CheckAsync(CancellationToken.None);
            if (rel == null)
            {
                TxtUpdate.Text = "已是最新版本（v" + VerText + "）";
                return;
            }

            string notes = (rel.Notes ?? "").Trim();
            if (notes.Length > 300) notes = notes.Substring(0, 300) + "…";
            var answer = MessageBox.Show(_owner,
                "发现新版本 " + rel.Tag + "（当前 v" + VerText + "）。" +
                (notes.Length > 0 ? "\n\n" + notes : "") +
                "\n\n是否下载并更新？更新会自动替换当前 exe 并重启。",
                "启动器更新", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (answer != MessageBoxResult.Yes)
            {
                TxtUpdate.Text = "发现新版本 " + rel.Tag + "（已跳过）";
                return;
            }

            await DownloadAndApplyAsync(rel);
        }
        catch (Exception ex)
        {
            TxtUpdate.Text = "检查更新失败：" + ex.Message;
        }
        finally
        {
            _updateBusy = false;
            BtnCheckUpdate.IsEnabled = true;
        }
    }

    /// <summary>启动时自动检查发现新版本后由 MainWindow 调用（确认框已在前面弹过）。</summary>
    public void BeginUpdate(UpdateService.ReleaseInfo rel)
    {
        if (_updateBusy) return;
        _ = DownloadAndApplyAsync(rel);
    }

    private async Task DownloadAndApplyAsync(UpdateService.ReleaseInfo rel)
    {
        _updateBusy = true;
        BtnCheckUpdate.IsEnabled = false;
        PrgUpdate.Visibility = Visibility.Visible;
        PrgUpdate.Value = 0;
        PrgUpdate.IsIndeterminate = false;

        var progress = new Progress<UpdateService.UpdateProgress>(p =>
        {
            const double mb = 1048576.0;
            if (p.Percent < 0)
            {
                PrgUpdate.IsIndeterminate = true;
                TxtUpdate.Text = "正在下载… " + (p.Received / mb).ToString("0.0") + " MB";
            }
            else
            {
                PrgUpdate.IsIndeterminate = false;
                PrgUpdate.Value = p.Percent;
                TxtUpdate.Text = "正在下载 " + p.Percent.ToString("0.0") + "%（" +
                                 (p.Received / mb).ToString("0.0") + " / " +
                                 (p.Total / mb).ToString("0.0") + " MB）";
            }
        });

        try
        {
            string file = await UpdateService.DownloadAsync(rel, progress, CancellationToken.None);
            TxtUpdate.Text = "下载完成，正在替换并重启…";
            UpdateService.ApplyAndRestart(file);
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            TxtUpdate.Text = "更新失败：" + ex.Message + "（可到 Release 页手动下载）";
            PrgUpdate.Visibility = Visibility.Collapsed;
            _updateBusy = false;
            BtnCheckUpdate.IsEnabled = true;
        }
    }
}
