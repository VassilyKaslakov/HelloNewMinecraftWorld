using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class LoaderView : UserControl
{
    private readonly MainWindow _owner;
    private CancellationTokenSource _cts;

    public LoaderView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private string Kind => (CmbKind.SelectedItem as ComboBoxItem)?.Tag as string ?? "forge";

    private void Append(string line)
    {
        TxtLog.AppendText(line + Environment.NewLine);
        TxtLog.ScrollToEnd();
    }

    private async void Auto_Click(object sender, RoutedEventArgs e)
    {
        string mc = TxtMc.Text.Trim();
        var java = AppState.Current.PreferredJava;
        if (string.IsNullOrEmpty(mc)) { MessageBox.Show("先填 Minecraft 版本。"); return; }
        if (java == null) { MessageBox.Show("没有可用的 Java，先去设置页指定。"); return; }

        BtnAuto.IsEnabled = false;
        TxtStatus.Text = "正在查询推荐版本…";
        try
        {
            if (Kind == "fabric")
            {
                var (loader, installer) = await LoaderInstaller.LatestFabricAsync(mc, CancellationToken.None);
                TxtLoader.Text = loader ?? "";
                Append($"[信息] Fabric loader {loader}（安装器 {installer}）");
            }
            else if (Kind == "forge")
            {
                string rec = await LoaderInstaller.RecommendedForgeAsync(mc, CancellationToken.None);
                TxtLoader.Text = rec ?? "";
                Append($"[信息] Forge 推荐版本 {(rec ?? "未找到")}（{mc}）");
            }
            else
            {
                TxtLoader.Text = "";
                Append("[信息] NeoForge 请手填版本号，如 21.1.80");
                TxtStatus.Text = "NeoForge 需手填版本";
                return;
            }
            TxtStatus.Text = "已填入：" + TxtLoader.Text;
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "查询失败：" + ex.Message;
            Append("[错误] " + ex.Message);
        }
        finally { BtnAuto.IsEnabled = true; }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_cts != null) return;
        string mc = TxtMc.Text.Trim();
        string loader = TxtLoader.Text.Trim();
        var cfg = AppState.Current.Config;
        var java = AppState.Current.PreferredJava;

        if (string.IsNullOrEmpty(mc)) { MessageBox.Show("先填 Minecraft 版本。"); return; }
        if (java == null) { MessageBox.Show("没有可用的 Java，先去设置页指定。"); return; }
        if (Kind != "fabric" && string.IsNullOrEmpty(loader)) { MessageBox.Show("先填加载器版本，或点「自动填版本」。"); return; }

        _cts = new CancellationTokenSource();
        BtnInstall.IsEnabled = false;
        BtnCancel.Visibility = Visibility.Visible;
        TxtLog.Clear();
        TxtStatus.Text = "安装中…";
        var progress = new Progress<string>(Append);

        try
        {
            InstallerRunResult result = Kind switch
            {
                "fabric" => await LoaderInstaller.InstallFabricAsync(cfg.GameDir, mc, loader, java, progress, _cts.Token),
                "neoforge" => await LoaderInstaller.InstallNeoForgeAsync(cfg.GameDir, loader, java, progress, _cts.Token),
                _ => await LoaderInstaller.InstallForgeAsync(cfg.GameDir, mc, loader, java, progress, _cts.Token)
            };

            TxtStatus.Text = result.Message;
            _owner.Status("加载器安装：" + result.Message);
            if (result.Ok)
            {
                AppState.Current.Reload();
                _owner.RefreshFooter();
                MessageBox.Show("安装器执行成功，回启动页刷新即可看到新版本。", "Hello New Minecraft World");
            }
            else
            {
                MessageBox.Show(string.Join(Environment.NewLine, result.Tail.GetRange(
                    Math.Max(0, result.Tail.Count - 8), Math.Min(8, result.Tail.Count))), "安装器输出");
            }
        }
        catch (OperationCanceledException)
        {
            TxtStatus.Text = "已取消";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "安装失败：" + ex.Message;
            Append("[错误] " + ex.Message);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            BtnInstall.IsEnabled = true;
            BtnCancel.Visibility = Visibility.Collapsed;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        TxtStatus.Text = "正在取消…";
    }
}
