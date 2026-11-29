using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

/// <summary>
/// 自更新：查 GitHub Release → 下载单 exe → 校验 → 改名替换自身 → 重启。
/// 版本号规则：小更新 +0.0.1，大更新 +0.1.0，与 csproj 的 Version 保持一致。
/// </summary>
public static class UpdateService
{
    public const string AssetName = "HelloNewMinecraftWorld.exe";
    public const string LatestPage = "https://github.com/VassilyKaslakov/HelloNewMinecraftWorld/releases/latest";
    private const string LatestApi = "https://api.github.com/repos/VassilyKaslakov/HelloNewMinecraftWorld/releases/latest";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("HNMW-Updater/1.0");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    public sealed class ReleaseInfo
    {
        public string Tag { get; set; }
        public Version Version { get; set; }
        public string DownloadUrl { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
        public string Notes { get; set; }
    }

    public sealed class UpdateProgress
    {
        public long Received { get; set; }
        public long Total { get; set; }   // 0 = 未知
        public double Percent => Total > 0 ? Received * 100.0 / Total : -1;
    }

    /// <summary>单文件发布时就是 exe 自己；dotnet run 调试时是 dotnet.exe。</summary>
    public static string SelfPath
    {
        get
        {
            string p = Environment.ProcessPath;
            if (string.IsNullOrEmpty(p)) p = Path.Combine(AppContext.BaseDirectory, AssetName);
            return p;
        }
    }

    /// <summary>只有以发布版 exe 运行时才允许替换自身，调试宿主（dotnet.exe）不行。</summary>
    public static bool CanSelfUpdate =>
        string.Equals(Path.GetFileName(SelfPath), AssetName, StringComparison.OrdinalIgnoreCase);

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return Normalize(v);
        }
    }

    /// <summary>把 "v0.9.2" / "0.9.2-beta" 解析成可比较的版本号。</summary>
    public static Version ParseTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
        int dash = s.IndexOf('-');
        if (dash > 0) s = s.Substring(0, dash);
        if (!Version.TryParse(s, out var v)) return null;
        return Normalize(v);
    }

    /// <summary>补齐成 4 段，避免 0.9.1 和 0.9.1.0 被 System.Version 判成不相等。</summary>
    private static Version Normalize(Version v) =>
        new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    /// <summary>有新版本时返回 ReleaseInfo；已是最新返回 null。</summary>
    public static async Task<ReleaseInfo> CheckAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));

        string json = await Http.GetStringAsync(LatestApi, cts.Token);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
        var remote = ParseTag(tag);
        if (remote == null) throw new InvalidOperationException("无法解析远端版本号：" + tag);
        if (remote <= CurrentVersion) return null;

        JsonElement? asset = null;
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (var a in assets.EnumerateArray())
            {
                if (!a.TryGetProperty("name", out var n)) continue;
                if (string.Equals(n.GetString(), AssetName, StringComparison.OrdinalIgnoreCase))
                {
                    asset = a;
                    break;
                }
            }
        }
        if (asset == null) throw new InvalidOperationException("Release " + tag + " 里没有 " + AssetName);

        var info = new ReleaseInfo
        {
            Tag = tag,
            Version = remote,
            DownloadUrl = asset.Value.GetProperty("browser_download_url").GetString(),
            Size = asset.Value.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0,
            Notes = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "") : ""
        };
        if (asset.Value.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
        {
            string digest = dg.GetString();
            if (!string.IsNullOrEmpty(digest) && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                info.Sha256 = digest.Substring(7).Trim();
        }
        return info;
    }

    /// <summary>下载到 %LOCALAPPDATA%\HelloNewMinecraftWorld\update，返回新的 exe 路径。</summary>
    public static async Task<string> DownloadAsync(
        ReleaseInfo rel, IProgress<UpdateProgress> progress, CancellationToken ct)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HelloNewMinecraftWorld", "update");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir))
            try { File.Delete(old); } catch { }

        string dest = Path.Combine(dir, AssetName);
        using (var resp = await Http.GetAsync(rel.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? rel.Size;
            using var src = await resp.Content.ReadAsStreamAsync(ct);
            using var dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
            var buf = new byte[1 << 16];
            long got = 0;
            int n;
            while ((n = await src.ReadAsync(buf, 0, buf.Length, ct)) > 0)
            {
                await dst.WriteAsync(buf, 0, n, ct);
                got += n;
                progress?.Report(new UpdateProgress { Received = got, Total = total });
            }
        }

        if (!string.IsNullOrEmpty(rel.Sha256))
        {
            string actual = Sha256File(dest);
            if (!string.Equals(actual, rel.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(dest); } catch { }
                throw new InvalidOperationException("下载校验失败（sha256 不一致）");
            }
        }
        return dest;
    }

    public static string Sha256File(string path)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    /// <summary>
    /// 用下载好的 exe 替换当前进程并重启。
    /// Windows 不允许覆盖正在运行的 exe，但允许重命名，所以先把自己挪成 .old。
    /// 返回后调用方需要关闭当前应用。
    /// </summary>
    public static void ApplyAndRestart(string newExe)
    {
        if (!CanSelfUpdate)
            throw new InvalidOperationException(
                "自更新只在发布版 " + AssetName + " 中可用（当前进程：" + Path.GetFileName(SelfPath) + "）。");

        string self = SelfPath;
        string backup = self + ".old";
        try { if (File.Exists(backup)) File.Delete(backup); } catch { }

        File.Move(self, backup);
        try
        {
            File.Move(newExe, self);
        }
        catch
        {
            try { File.Move(backup, self); } catch { }
            throw;
        }

        Process.Start(new ProcessStartInfo(self)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(self) ?? AppContext.BaseDirectory,
            Arguments = "--updated"
        });
    }

    /// <summary>启动时清理上次更新留下的 .old 和更新残包；文件仍被占用时静默失败。</summary>
    public static void Cleanup()
    {
        try
        {
            string old = SelfPath + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch { }

        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HelloNewMinecraftWorld", "update");
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir))
                try { File.Delete(f); } catch { }
        }
        catch { }
    }
}
