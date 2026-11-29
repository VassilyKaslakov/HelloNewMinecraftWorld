using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Hnmw.Core;
using Hnmw.Ui;
using Hnmw.Views;

namespace Hnmw;

public partial class MainWindow : Window
{
    private HomeView _home;
    private DownloadView _download;
    private ModsView _mods;
    private CommunityView _community;
    private MultiplayerView _multiplayer;
    private LoaderView _loader;
    private AuthView _auth;
    private SkinView _skin;
    private PersonalizeView _personalize;
    private SettingsView _settings;
    private AboutView _about;
    private AdvancedView _advanced;

    private Rect _restoreRect;
    private bool _maxed;

    public MainWindow()
    {
        InitializeComponent();
        var st = AppState.Current;

        ThemeRuntime.Apply(st.Config);
        ApplyThemeAndBackground();
        Title = st.Config.LauncherName;
        TxtBrand.Text = st.Config.LauncherName;

        ShowHome();
        Loaded += MainWindow_Loaded;
    }

    /// <summary>启动时静默检查更新；有新版且用户同意后到设置页下载替换。</summary>
    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        if (!AppState.Current.Config.AutoCheckUpdate || !UpdateService.CanSelfUpdate) return;
        try
        {
            var rel = await UpdateService.CheckAsync(CancellationToken.None);
            if (rel == null) return;
            var answer = MessageBox.Show(this,
                "发现新版本 " + rel.Tag + "（当前 v" + UpdateService.CurrentVersion.ToString(3) + "）。\n\n" +
                "是否现在更新？更新会下载新的 exe、自动替换并重启启动器。",
                "启动器更新", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (answer != MessageBoxResult.Yes) return;
            NavSettings.IsChecked = true;
            _settings?.BeginUpdate(rel);
        }
        catch
        {
            // 网络不可用等情况静默跳过，不打扰启动
        }
    }

    public void Status(string text) { }

    public void RefreshFooter() { }

    public void ApplyThemeAndBackground()
    {
        var c = AppState.Current.Config;
        ThemeRuntime.Apply(c);
        ThemeRuntime.ApplyBackground(BgLayer, BgImage, c);

        double radius = Math.Clamp(c.CornerRadius, 0, 32);
        Shell.CornerRadius = new CornerRadius(radius);
        BgLayer.CornerRadius = new CornerRadius(radius);
        BgLayer.Effect = c.BackgroundBlur
            ? new System.Windows.Media.Effects.BlurEffect { Radius = 16 }
            : null;
    }

    public void RefreshBrand(string name)
    {
        TxtBrand.Text = name;
        Title = name;
    }

    // ---------- 窗口控制 ----------
    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2) { ToggleMaximize(); return; }
        if (IsInteractive(e.OriginalSource as DependencyObject)) return;
        if (_maxed) ToggleMaximize();
        try { DragMove(); } catch { /* 拖动被中断时忽略 */ }
    }

    /// <summary>点在按钮/输入框上时不要触发窗口拖动。</summary>
    private static bool IsInteractive(DependencyObject d)
    {
        int guard = 0;
        while (d != null && guard++ < 40)
        {
            if (d is ButtonBase || d is TextBoxBase || d is Thumb) return true;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    private void ToggleMaximize()
    {
        var wa = SystemParameters.WorkArea;
        double radius = Math.Clamp(AppState.Current.Config.CornerRadius, 0, 32);

        if (!_maxed)
        {
            _restoreRect = new Rect(Left, Top, Width, Height);
            _maxed = true;

            // 铺满工作区（不盖任务栏），圆角归零，隐藏缩放手柄
            Left = wa.Left;
            Top = wa.Top;
            Width = wa.Width;
            Height = wa.Height;
            Shell.CornerRadius = new CornerRadius(0);
            BgLayer.CornerRadius = new CornerRadius(0);
            Shell.BorderThickness = new Thickness(0);
            ResizeGrip.Visibility = Visibility.Collapsed;
            if (IcoMax != null) IcoMax.Data = Geometry.Parse("M2.5,0.5 H10 V8 H2.5 Z M0.5,2.5 H8 V10");
            if (BtnMax != null) BtnMax.ToolTip = "还原";
        }
        else
        {
            _maxed = false;
            Left = _restoreRect.Left;
            Top = _restoreRect.Top;
            Width = Math.Max(MinWidth, _restoreRect.Width);
            Height = Math.Max(MinHeight, _restoreRect.Height);
            Shell.CornerRadius = new CornerRadius(radius);
            BgLayer.CornerRadius = new CornerRadius(radius);
            Shell.BorderThickness = new Thickness(1);
            ResizeGrip.Visibility = Visibility.Visible;
            if (IcoMax != null) IcoMax.Data = Geometry.Parse("M0.5,0.5 H9.5 V9.5 H0.5 Z");
            if (BtnMax != null) BtnMax.ToolTip = "最大化";
        }
    }

    private void BtnMax_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ToggleMaximize();
    }

    private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void ResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        Width = Math.Max(MinWidth, Width + e.HorizontalChange);
        Height = Math.Max(MinHeight, Height + e.VerticalChange);
    }

    // ---------- 导航 ----------
    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender == NavHome) ShowHome();
        else if (sender == NavDownload) ShowDownload();
        else if (sender == NavMods) ShowMods();
        else if (sender == NavCommunity) ShowCommunity();
        else if (sender == NavMultiplayer) ShowMultiplayer();
        else if (sender == NavLoader) ShowLoader();
        else if (sender == NavAuth) ShowAuth();
        else if (sender == NavSkin) ShowSkin();
        else if (sender == NavPersonalize) ShowPersonalize();
        else if (sender == NavSettings) ShowSettings();
        else if (sender == NavAdvanced) ShowAdvanced();
        else if (sender == NavAbout) ShowAbout();
    }

    private void ShowHome()
    {
        _home ??= new HomeView(this);
        Body.Content = _home;
        _home.RefreshAll();
    }

    private void ShowDownload()
    {
        _download ??= new DownloadView(this);
        Body.Content = _download;
        _ = _download.LoadAsync();
    }

    private void ShowMods()
    {
        _mods ??= new ModsView(this);
        Body.Content = _mods;
        _mods.Reload();
    }

    private void ShowLoader()
    {
        _loader ??= new LoaderView(this);
        Body.Content = _loader;
    }

    private void ShowCommunity()
    {
        _community ??= new CommunityView(this);
        Body.Content = _community;
        _community.Reload();
    }

    private void ShowMultiplayer()
    {
        _multiplayer ??= new MultiplayerView(this);
        Body.Content = _multiplayer;
        _multiplayer.Reload();
    }

    private void ShowAuth()
    {
        _auth ??= new AuthView(this);
        Body.Content = _auth;
        _auth.Reload();
    }

    private void ShowPersonalize()
    {
        _personalize ??= new PersonalizeView(this);
        Body.Content = _personalize;
        _personalize.Reload();
    }

    private void ShowSkin()
    {
        _skin ??= new SkinView(this);
        Body.Content = _skin;
        _skin.Reload();
    }

    private void ShowAdvanced()
    {
        _advanced ??= new AdvancedView(this);
        Body.Content = _advanced;
        _advanced.Reload();
    }

    private void ShowAbout()
    {
        _about ??= new AboutView(this);
        Body.Content = _about;
        _about.Reload();
    }

    private void ShowSettings()
    {
        _settings ??= new SettingsView(this);
        Body.Content = _settings;
        _settings.ReloadFromState();
    }
}

