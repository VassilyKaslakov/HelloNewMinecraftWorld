using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class HomeView : UserControl
{
    private readonly MainWindow _owner;
    private bool _loading;
    private Process _proc;

    public HomeView(MainWindow owner)
    {
        _loading = true;
        InitializeComponent();
        _owner = owner;
        AppState.Current.Launcher.Output += line =>
        {
            Dispatcher.BeginInvoke(new Action(() => AppendLog(line)));
        };
        _loading = false;
    }

    public void RefreshAll()
    {
        _loading = true;
        var st = AppState.Current;

        CmbVersion.ItemsSource = null;
        CmbVersion.ItemsSource = st.Versions;
        var pick = st.Versions.FirstOrDefault(v => v.Id == st.Config.LastVersion) ?? st.Versions.FirstOrDefault();
        CmbVersion.SelectedItem = pick;

        CmbJava.ItemsSource = null;
        CmbJava.ItemsSource = st.Javas;
        CmbJava.SelectedItem = st.Javas.FirstOrDefault(j => j.Path == st.Config.JavaPath) ?? st.Javas.FirstOrDefault();
        if (CmbJava.SelectedItem == null && !string.IsNullOrEmpty(st.Config.JavaPath))
            CmbJava.ItemsSource = new[] { st.PreferredJava };

        TxtPlayer.Text = st.Config.PlayerName;
        SldMem.Value = Math.Clamp(st.Config.MemoryMb, 1024, 16384);
        RunMem.Text = ((int)SldMem.Value) + " MB";

        UpdateVersionCard();
        _loading = false;
        _owner.Status(st.Versions.Count == 0
            ? "没有扫描到版本，去「启动器设置」里检查游戏目录"
            : "就绪 · " + st.Versions.Count + " 个版本");
    }

    private void UpdateVersionCard()
    {
        if (CmbVersion.SelectedItem is VersionEntry v)
        {
            TxtVersion.Text = v.Id;
            TxtVersionSub.Text = $"{v.Loader}  ·  {v.LibraryCount} 个库  ·  {v.ReleaseTime}";
        }
        else
        {
            TxtVersion.Text = "未找到版本";
            TxtVersionSub.Text = "游戏目录里没有可用的 versions/*";
        }
    }

    private void Version_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbVersion.SelectedItem is VersionEntry v)
        {
            AppState.Current.Config.LastVersion = v.Id;
            AppState.Current.Save();
            UpdateVersionCard();
        }
    }

    private void Player_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        AppState.Current.Config.PlayerName = string.IsNullOrWhiteSpace(TxtPlayer.Text) ? "Steve" : TxtPlayer.Text.Trim();
        AppState.Current.Save();
    }

    private void Mem_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RunMem == null) return;
        RunMem.Text = ((int)SldMem.Value) + " MB";
        if (_loading) return;
        AppState.Current.Config.MemoryMb = (int)SldMem.Value;
        AppState.Current.Save();
    }

    private void Java_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbJava.SelectedItem is JavaInfo j)
        {
            AppState.Current.Config.JavaPath = j.Path;
            AppState.Current.Save();
            _owner.RefreshFooter();
        }
    }

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (CmbVersion.SelectedItem is not VersionEntry v)
        {
            MessageBox.Show("没有选择版本。", "Hello New Minecraft World");
            return;
        }
        var java = CmbJava.SelectedItem as JavaInfo ?? AppState.Current.PreferredJava;
        if (java == null || string.IsNullOrEmpty(java.Path))
        {
            MessageBox.Show("没有找到 Java，请到设置里指定 javaw.exe。", "Hello New Minecraft World");
            return;
        }

        BtnLaunch.IsEnabled = false;
        BtnLaunch.Content = "启动中…";
        AppendLog("──────── 新的启动 ────────");
        try
        {
            _proc = await System.Threading.Tasks.Task.Run(() => AppState.Current.Launcher.Start(v, java));
            _proc.EnableRaisingEvents = true;
            _proc.Exited += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                AppendLog($"[信息] 游戏进程已退出，代码 {_proc.ExitCode}");
                _owner.Status("游戏已退出");
                BtnLaunch.IsEnabled = true;
                BtnLaunch.Content = "启动游戏";
                if (AppState.Current.Config.CloseOnGameExit)
                    Application.Current.Shutdown();
            }));
            _owner.Status("游戏运行中 · " + v.Id);
            AppendLog("[信息] 已拉起游戏进程，PID " + _proc.Id);
            if (AppState.Current.Config.HideOnLaunch)
                _owner.WindowState = WindowState.Minimized;
        }
        catch (Exception ex)
        {
            AppendLog("[错误] " + ex.Message);
            MessageBox.Show(ex.Message, "启动失败");
            BtnLaunch.IsEnabled = true;
            BtnLaunch.Content = "启动游戏";
        }
    }

    private void Kill_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_proc != null && !_proc.HasExited)
            {
                _proc.Kill(true);
                AppendLog("[信息] 已结束游戏进程");
            }
        }
        catch (Exception ex) { AppendLog("[错误] " + ex.Message); }
    }

    private void ForceKill_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(_owner,
            "强制结束所有正在运行的 Minecraft 进程？\n未保存的游戏进度会丢失。",
            "强制关闭游戏", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        int killed = 0;
        try
        {
            if (_proc != null && !_proc.HasExited)
            {
                _proc.Kill(true);
                killed++;
            }
        }
        catch { }

        // 启动器重启后 _proc 就丢了，所以再按窗口标题兜底扫一遍 java 进程
        foreach (var name in new[] { "javaw", "java" })
        {
            Process[] list;
            try { list = Process.GetProcessesByName(name); }
            catch { continue; }
            foreach (var p in list)
            {
                try
                {
                    if (p.HasExited) continue;
                    string title = p.MainWindowTitle ?? "";
                    if (title.IndexOf("Minecraft", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    p.Kill(true);
                    killed++;
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        if (killed > 0)
        {
            AppendLog("[信息] 强制结束了 " + killed + " 个 Minecraft 进程");
            _owner.Status("已强制关闭游戏");
        }
        else
        {
            AppendLog("[信息] 没有找到正在运行的 Minecraft 进程");
            _owner.Status("没有运行中的游戏进程");
        }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => TxtLog.Clear();

    private void AppendLog(string line)
    {
        TxtLog.AppendText(line + Environment.NewLine);
        TxtLog.ScrollToEnd();
        if (TxtLog.LineCount > 4000)
        {
            var keep = TxtLog.Text.Substring(Math.Max(0, TxtLog.Text.Length - 200000));
            TxtLog.Text = keep;
            TxtLog.ScrollToEnd();
        }
    }
}
