using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class DownloadView : UserControl
{
    private readonly MainWindow _owner;
    private List<RemoteVersion> _all = new();
    private List<RemoteVersion> _view = new();
    private bool _loading;

    public DownloadView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        TxtSearch.Text = "";
        AddHint();
    }

    private void AddHint()
    {
        TxtSearch.Text = "搜索版本号，例如 1.21.1";
        TxtSearch.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6B, 0x7C, 0x86));
    }

    private string Source =>
        (CmbSource.SelectedItem as ComboBoxItem)?.Tag as string == "official" ? "official" : "bmclapi";

    public async System.Threading.Tasks.Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        BtnRefresh.IsEnabled = false;
        TxtStatus.Text = "正在从 " + (Source == "official" ? "官方源" : "BMCLAPI 镜像") + " 读取版本清单…";
        try
        {
            _all = await DownloadService.GetVersionsAsync(Source);
            ApplyFilter();
            TxtStatus.Text = $"已获取 {_all.Count} 个版本（{Mirrors.ManifestUrl(Source)}）";
            _owner.Status("下载清单已更新");
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "读取失败：" + ex.Message;
            _owner.Status("下载清单读取失败");
        }
        finally
        {
            _loading = false;
            BtnRefresh.IsEnabled = true;
        }
    }

    private string SelectedType =>
        (CmbType?.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";

    private static readonly System.Collections.Generic.HashSet<string> FoolsIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "2.0", "15w14a", "1.RV-Pre1", "3D Shareware v1.34", "20w14infinite",
        "22w13oneblockatatime", "23w13a_or_b", "24w14potato", "25w14craftmine"
    };

    private static bool IsAprilFools(RemoteVersion v)
    {
        if (FoolsIds.Contains(v.Id)) return true;
        // 兜底：快照且发布时间在 4 月 1 日前后
        if (!string.IsNullOrEmpty(v.ReleaseTime) && v.ReleaseTime.Length >= 10)
        {
            string date = v.ReleaseTime.Substring(0, 10);
            if (date.EndsWith("-04-01") || date.EndsWith("-04-02")) return true;
        }
        return false;
    }

    private void ApplyFilter()
    {
        string q = TxtSearch.Text.Trim();
        if (q.StartsWith("搜索")) q = "";
        string type = SelectedType;

        IEnumerable<RemoteVersion> query = _all;
        if (q.Length > 0)
            query = query.Where(v => v.Id.Contains(q, StringComparison.OrdinalIgnoreCase));

        switch (type)
        {
            case "release":
                query = query.Where(v => v.Type == "release");
                break;
            case "snapshot":
                query = query.Where(v => v.Type == "snapshot" && !IsAprilFools(v));
                break;
            case "fools":
                query = query.Where(IsAprilFools);
                break;
            case "old":
                query = query.Where(v => v.Type == "old_alpha" || v.Type == "old_beta");
                break;
        }

        // 默认（以及任何筛选下）都按发布时间降序
        _view = query.OrderByDescending(v => v.ReleaseTime).ToList();

        LstVersions.ItemsSource = null;
        LstVersions.ItemsSource = _view;
        TxtCount.Text = _view.Count + " / " + _all.Count + " 条";
    }

    private void Type_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplyFilter();
    }

    private async void Source_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        AppState.Current.Config.DownloadSource = Source;
        AppState.Current.Save();
        await LoadAsync();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadAsync();

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (TxtSearch.Text.StartsWith("搜索"))
        {
            TxtSearch.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE6, 0xF1, 0xF4));
            if (TxtSearch.Text.Length <= 3) return;
        }
        ApplyFilter();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (LstVersions.SelectedItem is RemoteVersion v)
            TxtStatus.Text = v.Id + "   ·   " + v.Url;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (LstVersions.SelectedItem is not RemoteVersion v)
        {
            MessageBox.Show("先在列表里选一个版本。", "Hello New Minecraft World");
            return;
        }
        try
        {
            Clipboard.SetText(v.Url);
            TxtStatus.Text = "已复制：" + v.Url;
        }
        catch (Exception ex) { TxtStatus.Text = "复制失败：" + ex.Message; }
    }

    private System.Threading.CancellationTokenSource _cts;

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_cts != null) return;
        if (LstVersions.SelectedItem is not RemoteVersion v)
        {
            MessageBox.Show("先在列表里选一个版本。", "Hello New Minecraft World");
            return;
        }

        var cfg = AppState.Current.Config;
        _cts = new System.Threading.CancellationTokenSource();
        BtnInstall.IsEnabled = false;
        BtnCancel.Visibility = Visibility.Visible;
        PrgInstall.Visibility = Visibility.Visible;
        PrgInstall.Value = 0;
        TxtStatus.Text = $"开始安装 {v.Id}（{Source}）…";

        var progress = new Progress<InstallProgress>(p =>
        {
            PrgInstall.Value = p.Percent;
            TxtStatus.Text = p.Total > 0
                ? $"{p.Stage}  {p.Done}/{p.Total}  ({p.Percent:0}%)  {p.Message}"
                : $"{p.Stage}  {p.Message}";
        });

        try
        {
            var result = await InstallService.InstallVanillaAsync(cfg.GameDir, v.Id, Source, progress, _cts.Token);
            TxtStatus.Text = result.Summary;
            _owner.Status("安装完成：" + v.Id);
            AppState.Current.Reload();
            _owner.RefreshFooter();
            if (result.Errors.Count > 0)
                MessageBox.Show(string.Join(Environment.NewLine, result.Errors.Take(8)), "安装完成，但有失败项");
        }
        catch (OperationCanceledException)
        {
            TxtStatus.Text = "安装已取消";
            _owner.Status("安装已取消");
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "安装失败：" + ex.Message;
            _owner.Status("安装失败");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            BtnInstall.IsEnabled = true;
            BtnCancel.Visibility = Visibility.Collapsed;
            PrgInstall.Visibility = Visibility.Collapsed;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        TxtStatus.Text = "正在取消…";
    }
}
