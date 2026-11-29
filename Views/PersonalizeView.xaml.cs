using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Hnmw.Core;
using Hnmw.Ui;

namespace Hnmw.Views;

public partial class PersonalizeView : UserControl
{
    private readonly MainWindow _owner;
    private bool _loading;

    public PersonalizeView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Reload();
    }

    public void Reload()
    {
        _loading = true;
        var c = AppState.Current.Config;
        TxtAccent.Text = c.AccentHex;
        TxtAccent2.Text = c.Accent2Hex;
        TxtBg.Text = c.BackgroundImage;
        TxtName.Text = c.LauncherName;
        SldBg.Value = Math.Clamp(c.BackgroundOpacity, 0, 100);
        RunBgOpacity.Text = (int)SldBg.Value + "%";
        SldRadius.Value = Math.Clamp(c.CornerRadius, 0, 32);
        RunRadius.Text = (int)SldRadius.Value + " px";
        ChkBlur.IsChecked = c.BackgroundBlur;
        _loading = false;
    }

    private void Dark_Click(object sender, RoutedEventArgs e) => ApplyThemePalette("dark");
    private void Light_Click(object sender, RoutedEventArgs e) => ApplyThemePalette("light");

    private void ApplyThemePalette(string mode)
    {
        var c = AppState.Current.Config;
        c.ThemeMode = mode;
        if (mode == "light")
        {
            c.BgHex = "#FFF3F6F8";
            c.PanelHex = "#FFE7EEF3";
            c.CardHex = "#FFFFFFFF";
            c.LineHex = "#FFD4DFE6";
            c.TextHex = "#FF16232B";
            c.SubHex = "#FF5B7280";
            c.InputHex = "#FFF8FBFC";
            c.HoverHex = "#FFE3EBF1";
            c.LogTextHex = "#FF243440";
        }
        else
        {
            c.BgHex = "#FF0B1013";
            c.PanelHex = "#FF121A20";
            c.CardHex = "#FF17222A";
            c.LineHex = "#FF22303A";
            c.TextHex = "#FFE6F1F4";
            c.SubHex = "#FF8FA3AD";
            c.InputHex = "#FF0E161B";
            c.HoverHex = "#FF17222A";
            c.LogTextHex = "#FFA9BEC7";
        }
        c.Save();
        ThemeRuntime.Apply(c);
        _owner.ApplyThemeAndBackground();
        Reload();
        TxtInfo.Text = mode == "light" ? "已切换浅色主题" : "已切换深色主题";
    }

    private void Radius_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RunRadius == null) return;
        RunRadius.Text = (int)SldRadius.Value + " px";
        if (_loading) return;
        var c = AppState.Current.Config;
        c.CornerRadius = SldRadius.Value;
        c.Save();
        _owner.ApplyThemeAndBackground();
    }

    private void Blur_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var c = AppState.Current.Config;
        c.BackgroundBlur = ChkBlur.IsChecked == true;
        c.Save();
        _owner.ApplyThemeAndBackground();
    }

    private void Skin_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string spec) return;
        var parts = spec.Split('|');
        if (parts.Length < 3) return;
        var c = AppState.Current.Config;
        c.AccentHex = parts[0];
        c.Accent2Hex = parts[1];
        ApplyThemePalette(parts[2] == "light" ? "light" : "dark");
        Reload();
        TxtInfo.Text = "已切换皮肤：" + ((Button)sender).Content;
    }

    private void ApplyColor_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.AccentHex = Normalize(TxtAccent.Text, c.AccentHex);
        c.Accent2Hex = Normalize(TxtAccent2.Text, c.Accent2Hex);
        c.Save();
        ThemeRuntime.Apply(c);
        _owner.ApplyThemeAndBackground();
        Reload();
        TxtInfo.Text = "主题色已应用（保存后下次启动仍生效）";
    }

    private static string Normalize(string input, string fallback)
    {
        try
        {
            var color = ThemeRuntime.Parse(input, ThemeRuntime.Parse(fallback, System.Windows.Media.Colors.MediumSeaGreen));
            return ThemeRuntime.ToHex(color);
        }
        catch { return fallback; }
    }

    private void BrowseBg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择背景图", Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
        if (dlg.ShowDialog() != true) return;
        TxtBg.Text = dlg.FileName;
        ApplyBackgroundLive();
    }

    private void ClearBg_Click(object sender, RoutedEventArgs e)
    {
        TxtBg.Text = "";
        ApplyBackgroundLive();
    }

    private void BgOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RunBgOpacity == null) return;
        RunBgOpacity.Text = (int)SldBg.Value + "%";
        if (_loading) return;
        ApplyBackgroundLive();
    }

    private void ApplyBackgroundLive()
    {
        var c = AppState.Current.Config;
        c.BackgroundImage = TxtBg.Text.Trim();
        c.BackgroundOpacity = (int)SldBg.Value;
        c.Save();
        _owner.ApplyThemeAndBackground();
        TxtInfo.Text = string.IsNullOrEmpty(c.BackgroundImage) ? "背景图已清除" : "背景图已应用";
    }

    private void ApplyName_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtName.Text.Trim();
        if (name.Length == 0) name = "Hello New Minecraft World";
        var c = AppState.Current.Config;
        c.LauncherName = name;
        c.Save();
        _owner.Title = name;
        _owner.RefreshBrand(name);
        TxtInfo.Text = "标题已改为：" + name;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.AccentHex = Normalize(TxtAccent.Text, c.AccentHex);
        c.Accent2Hex = Normalize(TxtAccent2.Text, c.Accent2Hex);
        c.BackgroundImage = TxtBg.Text.Trim();
        c.BackgroundOpacity = (int)SldBg.Value;
        c.LauncherName = string.IsNullOrWhiteSpace(TxtName.Text) ? "Hello New Minecraft World" : TxtName.Text.Trim();
        c.Save();
        ThemeRuntime.Apply(c);
        _owner.ApplyThemeAndBackground();
        _owner.Title = c.LauncherName;
        _owner.RefreshBrand(c.LauncherName);
        Reload();
        TxtInfo.Text = "已保存并应用";
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.AccentHex = "#FF34E0A1";
        c.Accent2Hex = "#FF3FA9FF";
        c.PanelHex = "#FF121A20";
        c.CardHex = "#FF17222A";
        c.BgHex = "#FF0B1013";
        c.LineHex = "#FF22303A";
        c.TextHex = "#FFE6F1F4";
        c.SubHex = "#FF8FA3AD";
        c.InputHex = "#FF0E161B";
        c.CornerRadius = 16;
        c.BackgroundBlur = true;
        c.BackgroundImage = "";
        c.BackgroundOpacity = 45;
        c.LauncherName = "Hello New Minecraft World";
        c.Save();
        ThemeRuntime.Apply(c);
        _owner.ApplyThemeAndBackground();
        _owner.Title = c.LauncherName;
        _owner.RefreshBrand(c.LauncherName);
        Reload();
        TxtInfo.Text = "已恢复默认外观";
    }
}
