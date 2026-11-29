using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Hnmw.Core;
using Microsoft.Win32;

namespace Hnmw.Views;

public partial class SkinView : UserControl
{
    private readonly MainWindow _owner;
    private string _pendingSkin;
    private string _pendingCape;

    public SkinView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Reload();
    }

    private string PlayerName
    {
        get
        {
            string n = TxtPlayer.Text.Trim();
            return string.IsNullOrEmpty(n) ? "Steve" : n;
        }
    }

    public void Reload()
    {
        var cfg = AppState.Current.Config;
        TxtPlayer.Text = cfg.PlayerName;
        _pendingSkin = null;
        _pendingCape = null;
        LoadExisting();
        UpdateStatus();
    }

    private void LoadExisting()
    {
        var cfg = AppState.Current.Config;
        string skin = SkinService.SkinPath(cfg.GameDir, PlayerName);
        string cape = SkinService.CapePath(cfg.GameDir, PlayerName);
        ShowImage(ImgSkin, TxtSkinEmpty, File.Exists(skin) ? skin : null);
        ShowImage(ImgCape, TxtCapeEmpty, File.Exists(cape) ? cape : null);
    }

    private static void ShowImage(Image img, TextBlock empty, string path)
    {
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                img.Source = bmp;
                empty.Visibility = Visibility.Collapsed;
                return;
            }
            catch { }
        }
        img.Source = null;
        empty.Visibility = Visibility.Visible;
    }

    private void UpdateStatus()
    {
        var cfg = AppState.Current.Config;
        bool csl = SkinService.HasCustomSkinLoader(cfg.GameDir);
        string state = csl
            ? "已检测到 CustomSkinLoader，本地皮肤可直接在游戏里生效。"
            : "没检测到 CustomSkinLoader —— 需要把它装进 mods 目录，本地皮肤才会显示（Forge/Fabric 版本各一个）。";
        string current =
            $"皮肤：{(SkinService.HasSkin(cfg.GameDir, PlayerName) ? "已有" : "无")}   " +
            $"披风：{(SkinService.HasCape(cfg.GameDir, PlayerName) ? "已有" : "无")}";
        TxtStatus.Text = current + Environment.NewLine + state + Environment.NewLine +
                         "目录：" + SkinService.Root(cfg.GameDir);
    }

    private void Player_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var cfg = AppState.Current.Config;
        cfg.PlayerName = PlayerName;
        cfg.Save();
        UpdateStatus();
    }

    private void PickSkin_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择皮肤 PNG", Filter = "皮肤|*.png" };
        if (dlg.ShowDialog() != true) return;
        var size = TryImageSize(dlg.FileName, out string err);
        if (size == null)
        {
            MessageBox.Show("读不出图片：" + err, "皮肤");
            return;
        }
        if (!(size.Value.w == 64 && (size.Value.h == 64 || size.Value.h == 32)))
        {
            MessageBox.Show($"皮肤尺寸应为 64×64 或 64×32，当前 {size.Value.w}×{size.Value.h}（1.8 之后是 64×64）。", "皮肤");
            return;
        }
        _pendingSkin = dlg.FileName;
        ShowImage(ImgSkin, TxtSkinEmpty, dlg.FileName);
        TxtSkinInfo.Text = $"{Path.GetFileName(dlg.FileName)}  {size.Value.w}×{size.Value.h}";
    }

    private void ApplySkin_Click(object sender, RoutedEventArgs e)
    {
        var cfg = AppState.Current.Config;
        try
        {
            string src = _pendingSkin ?? SkinService.SkinPath(cfg.GameDir, PlayerName);
            if (!File.Exists(src)) { MessageBox.Show("先选择一张皮肤 PNG。", "皮肤"); return; }
            string target = SkinService.InstallSkin(cfg.GameDir, PlayerName, src);
            _pendingSkin = null;
            LoadExisting();
            UpdateStatus();
            TxtSkinInfo.Text = "已写入：" + target;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "应用皮肤失败"); }
    }

    private void ClearSkin_Click(object sender, RoutedEventArgs e)
    {
        SkinService.RemoveSkin(AppState.Current.Config.GameDir, PlayerName);
        _pendingSkin = null;
        ShowImage(ImgSkin, TxtSkinEmpty, null);
        TxtSkinInfo.Text = "已清除本地皮肤";
        UpdateStatus();
    }

    private void PickCape_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择披风 PNG", Filter = "披风|*.png" };
        if (dlg.ShowDialog() != true) return;
        var size = TryImageSize(dlg.FileName, out string err);
        if (size == null) { MessageBox.Show("读不出图片：" + err, "披风"); return; }
        _pendingCape = dlg.FileName;
        ShowImage(ImgCape, TxtCapeEmpty, dlg.FileName);
        TxtCapeInfo.Text = $"{Path.GetFileName(dlg.FileName)}  {size.Value.w}×{size.Value.h}";
    }

    private void ApplyCape_Click(object sender, RoutedEventArgs e)
    {
        var cfg = AppState.Current.Config;
        try
        {
            string src = _pendingCape ?? SkinService.CapePath(cfg.GameDir, PlayerName);
            if (!File.Exists(src)) { MessageBox.Show("先选择一张披风 PNG。", "披风"); return; }
            string target = SkinService.InstallCape(cfg.GameDir, PlayerName, src);
            _pendingCape = null;
            LoadExisting();
            UpdateStatus();
            TxtCapeInfo.Text = "已写入：" + target;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "应用披风失败"); }
    }

    private void ClearCape_Click(object sender, RoutedEventArgs e)
    {
        SkinService.RemoveCape(AppState.Current.Config.GameDir, PlayerName);
        _pendingCape = null;
        ShowImage(ImgCape, TxtCapeEmpty, null);
        TxtCapeInfo.Text = "已清除本地披风";
        UpdateStatus();
    }

    private static (int w, int h)? TryImageSize(string path, out string error)
    {
        error = "";
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            return (bmp.PixelWidth, bmp.PixelHeight);
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }
}
