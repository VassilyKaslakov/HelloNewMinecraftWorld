using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class MultiplayerView : UserControl
{
    private readonly MainWindow _owner;
    private EasyTierSession _session;
    private readonly DispatcherTimer _ipTimer;

    public MultiplayerView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _ipTimer.Tick += (_, __) => RefreshIp();
        Reload();
    }

    public void Reload()
    {
        var cfg = AppState.Current.Config;
        cfg.Servers ??= new System.Collections.Generic.List<ServerEntry>();
        LstServers.ItemsSource = null;
        LstServers.ItemsSource = cfg.Servers;
        TxtStatus.Text = cfg.Servers.Count == 0 ? "还没有服务器" : $"共 {cfg.Servers.Count} 个服务器";
        if (!EasyTierService.Available)
            TxtIp.Text = "组网不可用：缺少 Assets\\easytier\\easytier-core.exe";
    }

    // ---------- EasyTier ----------
    private void StartNet_Click(object sender, RoutedEventArgs e)
    {
        if (_session != null && _session.Running) { TxtStatus.Text = "组网已在运行"; return; }
        string room = TxtRoom.Text.Trim();
        string pass = TxtPass.Text.Trim();
        if (room.Length == 0 || pass.Length == 0) { MessageBox.Show("房间名和密码都要填。", "组网"); return; }

        TxtNetLog.Clear();
        try
        {
            _session = EasyTierService.Start(room, pass, line =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    TxtNetLog.AppendText(line + Environment.NewLine);
                    TxtNetLog.ScrollToEnd();
                }));
            });
            BtnNet.IsEnabled = false;
            BtnStopNet.IsEnabled = true;
            TxtIp.Text = "虚拟 IP：正在获取…（首次组网需要管理员权限创建虚拟网卡）";
            _ipTimer.Start();
            TxtStatus.Text = "组网已启动，房间 hnmw-" + room;
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "组网启动失败：" + ex.Message;
            MessageBox.Show(ex.Message, "组网失败");
        }
    }

    private void StopNet_Click(object sender, RoutedEventArgs e)
    {
        _ipTimer.Stop();
        EasyTierService.Stop(_session);
        _session = null;
        BtnNet.IsEnabled = true;
        BtnStopNet.IsEnabled = false;
        TxtIp.Text = "虚拟 IP：未组网";
        TxtStatus.Text = "组网已停止";
    }

    private void RefreshIp()
    {
        if (_session == null) return;
        string ip = EasyTierService.QueryVirtualIp();
        if (string.IsNullOrEmpty(ip)) ip = _session.VirtualIp;
        if (!string.IsNullOrEmpty(ip))
        {
            TxtIp.Text = $"虚拟 IP：{ip}    ← 让队友在游戏里用这个地址加入";
            TxtStatus.Text = "组网就绪：" + ip;
            _ipTimer.Stop();
        }
        if (_session.Process != null && _session.Process.HasExited)
        {
            _ipTimer.Stop();
            BtnNet.IsEnabled = true;
            BtnStopNet.IsEnabled = false;
            TxtStatus.Text = "组网进程已退出（可能是权限不足或网络问题，看上面的日志）";
        }
    }

    // ---------- 服务器 ----------
    private void Add_Click(object sender, RoutedEventArgs e)
    {
        string addr = TxtAddress.Text.Trim();
        if (addr.Length == 0) { TxtStatus.Text = "地址不能为空"; return; }
        if (!addr.Contains(':')) addr += ":25565";
        string name = string.IsNullOrWhiteSpace(TxtName.Text) ? addr : TxtName.Text.Trim();
        var cfg = AppState.Current.Config;
        cfg.Servers.AddOrUpdate(name, addr);
        cfg.Save();
        Reload();
        TxtStatus.Text = "已添加：" + addr;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ServerEntry entry) return;
        var cfg = AppState.Current.Config;
        cfg.Servers.Remove(entry);
        cfg.Save();
        Reload();
        TxtStatus.Text = "已删除：" + entry.Address;
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ServerEntry entry) return;
        var st = AppState.Current;
        var version = st.Versions.FirstOrDefault(v => v.Id == st.Config.LastVersion) ?? st.Versions.FirstOrDefault();
        var java = st.PreferredJava;
        if (version == null) { MessageBox.Show("没有可用版本，先去下载页装一个。", "联机"); return; }
        if (java == null) { MessageBox.Show("没有可用 Java，先去设置页指定。", "联机"); return; }

        try
        {
            var proc = st.Launcher.Start(version, java, entry.Address);
            TxtStatus.Text = $"已启动 {version.Id}，直连 {entry.Address}（PID {proc.Id}）";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "启动失败：" + ex.Message;
            MessageBox.Show(ex.Message, "联机启动失败");
        }
    }
}
