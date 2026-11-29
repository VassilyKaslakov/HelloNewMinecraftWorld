using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class CommunityView : UserControl
{
    private readonly MainWindow _owner;
    private List<ModHit> _hits = new();
    private bool _busy;

    public CommunityView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Loaded += (_, __) =>
        {
            if (_initialized) return;
            _initialized = true;
            Search_Click(this, new RoutedEventArgs());   // 默认：最新发布，列出全部
        };
    }

    private bool _initialized;

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || !_initialized) return;
        Search_Click(sender, new RoutedEventArgs());
    }

    public void Reload()
    {
        var st = AppState.Current;
        var v = st.Versions.FirstOrDefault(x => x.Id == st.Config.LastVersion);
        if (v != null)
        {
            TxtMc.Text = GuessMcVersion(v.Id);
            CmbLoader.SelectedIndex = 0;
        }
    }

    private static string GuessMcVersion(string id)
    {
        var m = System.Text.RegularExpressions.Regex.Match(id, @"\d+\.\d+(\.\d+)?");
        return m.Success ? m.Value : "1.21.1";
    }

    private string Loader
    {
        get
        {
            string tag = (CmbLoader.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
            if (tag != "auto") return tag;
            var st = AppState.Current;
            var v = st.Versions.FirstOrDefault(x => x.Id == st.Config.LastVersion);
            return v?.Loader.ToLowerInvariant() switch
            {
                "forge" => "forge",
                "fabric" => "fabric",
                "neoforge" => "neoforge",
                "quilt" => "quilt",
                _ => ""
            };
        }
    }

    private void Query_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Search_Click(sender, e);
    }

    private string Category =>
        (CmbCategory?.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";

    private string SortIndex =>
        (CmbSort?.SelectedItem as ComboBoxItem)?.Tag as string ?? "newest";

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string q = TxtQuery.Text.Trim();

        _busy = true;
        BtnSearch.IsEnabled = false;
        TxtStatus.Text = $"正在检索（MC {TxtMc.Text.Trim()} / {Loader} / {Category}）…";
        try
        {
            _hits = await ModrinthService.SearchAsync(q, TxtMc.Text.Trim(), Loader, Category, SortIndex, 40, CancellationToken.None);
            LstMods.ItemsSource = null;
            LstMods.ItemsSource = _hits;
            TxtStatus.Text = q.Length == 0
                ? $"共 {_hits.Count} 个结果（默认最新发布）"
                : $"「{q}」找到 {_hits.Count} 个结果";
            _owner.Status("社区模组：" + _hits.Count + " 条");
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "搜索失败：" + ex.Message;
        }
        finally
        {
            _busy = false;
            BtnSearch.IsEnabled = true;
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ModHit hit) return;
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        var cfg = AppState.Current.Config;
        try
        {
            TxtStatus.Text = $"正在查找 {hit.Title} 适配 {TxtMc.Text.Trim()} 的文件…";
            var file = await ModrinthService.GetPrimaryFileAsync(hit.ProjectId, TxtMc.Text.Trim(), Loader, CancellationToken.None);
            if (file == null)
            {
                TxtStatus.Text = $"{hit.Title} 没有适配 MC {TxtMc.Text.Trim()} / {Loader} 的版本";
                return;
            }
            var log = new Progress<string>(s => TxtStatus.Text = s);
            string path = await ModrinthService.DownloadToModsAsync(file, cfg.GameDir, log, CancellationToken.None);
            TxtStatus.Text = $"已安装 {hit.Title} {file.VersionName} → {path}";
            _owner.Status("已安装模组：" + hit.Title);
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "安装失败：" + ex.Message;
        }
        finally
        {
            if (btn != null) btn.IsEnabled = true;
        }
    }
}
