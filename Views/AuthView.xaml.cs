using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class AuthView : UserControl
{
    private readonly MainWindow _owner;
    private CancellationTokenSource _cts;

    public AuthView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    public void Reload()
    {
        var c = AppState.Current.Config;
        TxtClientId.Text = c.MsClientId ?? "";
        if (!string.IsNullOrEmpty(c.MsName))
        {
            TxtState.Text = $"已登录：{c.MsName}（{c.MsUuid}）";
            BtnLogout.Visibility = Visibility.Visible;
        }
        else
        {
            TxtState.Text = "未登录";
            BtnLogout.Visibility = Visibility.Collapsed;
        }
    }

    private void AppendLog(string line) => TxtLog.Text = line;

    private void SaveClientId_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.MsClientId = TxtClientId.Text.Trim();
        c.Save();
        TxtInfo.Text = string.IsNullOrEmpty(c.MsClientId) ? "Client ID 已清空" : "Client ID 已保存";
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        if (_cts != null) return;
        var cfg = AppState.Current.Config;
        string clientId = TxtClientId.Text.Trim();
        if (string.IsNullOrEmpty(clientId))
        {
            MessageBox.Show("先填 Azure 应用 Client ID。", "正版登录");
            return;
        }
        cfg.MsClientId = clientId;
        cfg.Save();

        _cts = new CancellationTokenSource();
        BtnLogin.IsEnabled = false;
        BtnLogin.Content = "等待登录…";
        PanCode.Visibility = Visibility.Visible;
        try
        {
            AppendLog("请求设备码…");
            var dc = await MicrosoftAuth.RequestDeviceCodeAsync(clientId, _cts.Token);
            TxtCode.Text = dc.UserCode;
            TxtUrl.Text = dc.VerificationUri;
            AppendLog("请到浏览器完成登录，我在后台轮询…");
            var log = new Progress<string>(AppendLog);

            string refresh = await MicrosoftAuth.PollRefreshTokenAsync(clientId, dc, log, _cts.Token);
            cfg.MsRefreshToken = refresh;
            cfg.Save();
            AppendLog("微软登录成功，继续 Minecraft 认证…");

            string msToken = await MicrosoftAuth.RefreshMicrosoftTokenAsync(clientId, refresh, _cts.Token);
            var profile = await MicrosoftAuth.AuthenticateMinecraftAsync(msToken, log, _cts.Token);

            cfg.MsName = profile.Name;
            cfg.MsUuid = profile.Uuid;
            cfg.MsAccessToken = profile.AccessToken;
            cfg.MsTokenExpires = profile.ExpiresAt.ToString("o");
            cfg.Save();

            TxtState.Text = $"已登录：{profile.Name}（{profile.Uuid}）";
            BtnLogout.Visibility = Visibility.Visible;
            PanCode.Visibility = Visibility.Collapsed;
            AppendLog($"登录完成：{profile.Name}");
            _owner.RefreshFooter();
            _owner.Status("正版登录成功：" + profile.Name);
        }
        catch (OperationCanceledException) { AppendLog("已取消"); }
        catch (Exception ex)
        {
            AppendLog("失败：" + ex.Message);
            MessageBox.Show(ex.Message, "正版登录失败");
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            BtnLogin.IsEnabled = true;
            BtnLogin.Content = "开始登录";
        }
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.MsName = ""; c.MsUuid = ""; c.MsAccessToken = ""; c.MsRefreshToken = ""; c.MsTokenExpires = "";
        c.Save();
        Reload();
        _owner.Status("已退出正版账号");
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(TxtCode.Text); AppendLog("代码已复制"); } catch { }
    }

    private void CopyUrl_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(TxtUrl.Text); AppendLog("网址已复制"); } catch { }
    }
}
