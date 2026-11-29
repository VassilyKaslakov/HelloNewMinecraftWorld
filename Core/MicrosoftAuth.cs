using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public sealed class DeviceCodeInfo
{
    public string DeviceCode { get; set; } = "";
    public string UserCode { get; set; } = "";
    public string VerificationUri { get; set; } = "";
    public int Interval { get; set; } = 5;
    public DateTime ExpiresAt { get; set; }
}

public sealed class MsProfile
{
    public string Name { get; set; } = "";
    public string Uuid { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}

/// <summary>微软正版登录：设备码 OAuth → Xbox Live → XSTS → Minecraft 服务。</summary>
public static class MicrosoftAuth
{
    private const string DeviceCodeUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
    private const string TokenUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private const string Scope = "XboxLive.signin offline_access";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static async Task<DeviceCodeInfo> RequestDeviceCodeAsync(string clientId, CancellationToken ct)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["scope"] = Scope
        });
        using var resp = await Http.PostAsync(DeviceCodeUrl, form, ct).ConfigureAwait(false);
        string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException("设备码请求失败：" + text);
        using var doc = JsonDocument.Parse(text);
        var r = doc.RootElement;
        return new DeviceCodeInfo
        {
            DeviceCode = r.GetProperty("device_code").GetString(),
            UserCode = r.GetProperty("user_code").GetString(),
            VerificationUri = r.GetProperty("verification_uri").GetString(),
            Interval = r.TryGetProperty("interval", out var i) ? i.GetInt32() : 5,
            ExpiresAt = DateTime.UtcNow.AddSeconds(r.GetProperty("expires_in").GetInt32())
        };
    }

    public static async Task<string> PollRefreshTokenAsync(string clientId, DeviceCodeInfo dc, IProgress<string> log, CancellationToken ct)
    {
        while (DateTime.UtcNow < dc.ExpiresAt)
        {
            await Task.Delay(TimeSpan.FromSeconds(dc.Interval), ct).ConfigureAwait(false);
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["device_code"] = dc.DeviceCode
            });
            using var resp = await Http.PostAsync(TokenUrl, form, ct).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.GetProperty("refresh_token").GetString();
            }
            string code = "unknown";
            try
            {
                using var err = JsonDocument.Parse(text);
                if (err.RootElement.TryGetProperty("error", out var e)) code = e.GetString();
            }
            catch { }
            if (code == "authorization_pending") { log?.Report("等待浏览器里完成登录…"); continue; }
            if (code == "slow_down") { dc.Interval += 5; continue; }
            throw new InvalidOperationException("登录失败：" + code);
        }
        throw new TimeoutException("设备码已过期，请重试");
    }

    public static async Task<string> RefreshMicrosoftTokenAsync(string clientId, string refreshToken, CancellationToken ct)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["scope"] = Scope
        });
        using var resp = await Http.PostAsync(TokenUrl, form, ct).ConfigureAwait(false);
        string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException("刷新微软令牌失败：" + text);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("access_token").GetString();
    }

    public static async Task<MsProfile> AuthenticateMinecraftAsync(string msAccessToken, IProgress<string> log, CancellationToken ct)
    {
        log?.Report("Xbox Live 认证…");
        using var xblDoc = await PostJsonAsync("https://user.auth.xboxlive.com/user/authenticate", new
        {
            Properties = new { AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com", RpsTicket = "d=" + msAccessToken },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        }, ct).ConfigureAwait(false);
        string xbl = xblDoc.RootElement.GetProperty("Token").GetString();
        string uhs = xblDoc.RootElement.GetProperty("DisplayClaims").GetProperty("xui")[0].GetProperty("uhs").GetString();

        log?.Report("XSTS 授权…");
        using var xstsDoc = await PostJsonAsync("https://xsts.auth.xboxlive.com/xsts/authorize", new
        {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { xbl } },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        }, ct).ConfigureAwait(false);
        string xsts = xstsDoc.RootElement.GetProperty("Token").GetString();
        if (xstsDoc.RootElement.TryGetProperty("DisplayClaims", out var dc))
        {
            var uhs2 = dc.GetProperty("xui")[0].GetProperty("uhs").GetString();
            if (!string.IsNullOrEmpty(uhs2)) uhs = uhs2;
        }

        log?.Report("Minecraft 服务认证…");
        using var mcDoc = await PostJsonAsync("https://api.minecraftservices.com/authentication/login_with_xbox", new
        {
            identityToken = $"XBL3.0 x={uhs};{xsts}"
        }, ct).ConfigureAwait(false);
        string mcToken = mcDoc.RootElement.GetProperty("access_token").GetString();
        int expiresIn = mcDoc.RootElement.TryGetProperty("expires_in", out var ei) ? ei.GetInt32() : 86400;

        log?.Report("读取玩家档案…");
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.minecraftservices.com/minecraft/profile");
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", mcToken);
        using var profResp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        string profText = await profResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!profResp.IsSuccessStatusCode)
        {
            if (profText.Contains("NOT_FOUND", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("这个微软账号还没有购买 Minecraft（找不到档案）");
            throw new InvalidOperationException("读取档案失败：" + profText);
        }
        using var prof = JsonDocument.Parse(profText);
        return new MsProfile
        {
            Name = prof.RootElement.GetProperty("name").GetString(),
            Uuid = prof.RootElement.GetProperty("id").GetString(),
            AccessToken = mcToken,
            ExpiresAt = DateTime.UtcNow.AddSeconds(expiresIn)
        };
    }

    private static async Task<JsonDocument> PostJsonAsync(string url, object body, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await Http.PostAsync(url, content, ct).ConfigureAwait(false);
        string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"请求 {url} 失败：{text}");
        return JsonDocument.Parse(text);
    }
}
