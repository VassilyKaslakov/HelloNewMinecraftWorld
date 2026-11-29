using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public sealed class InstallProgress
{
    public string Stage { get; set; } = "";
    public int Done { get; set; }
    public int Total { get; set; }
    public string Message { get; set; } = "";
    public double Percent => Total <= 0 ? 0 : Math.Min(100, Done * 100.0 / Total);
    public override string ToString() => $"{Stage} {Done}/{Total} {Message}".Trim();
}

public sealed class InstallResult
{
    public string VersionId { get; set; } = "";
    public int LibrariesInstalled { get; set; }
    public int LibrariesSkipped { get; set; }
    public int AssetsInstalled { get; set; }
    public int AssetsSkipped { get; set; }
    public bool JsonInstalled { get; set; }
    public bool ClientInstalled { get; set; }
    public List<string> Errors { get; } = new();
    public string Summary =>
        $"版本 {VersionId}：库 {LibrariesInstalled} 新装 / {LibrariesSkipped} 已存在，" +
        $"资源 {AssetsInstalled} 新装 / {AssetsSkipped} 已存在，失败 {Errors.Count} 项";
}

/// <summary>版本安装：只做官方清单能覆盖的原版安装（Forge/Fabric 安装器另做）。</summary>
public static class InstallService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    public static async Task<InstallResult> InstallVanillaAsync(
        string gameDir, string versionId, string source,
        IProgress<InstallProgress> progress, CancellationToken ct)
    {
        var result = new InstallResult { VersionId = versionId };
        var report = new Action<string, int, int, string>((stage, done, total, msg) =>
            progress?.Report(new InstallProgress { Stage = stage, Done = done, Total = total, Message = msg }));

        // 1) 清单里找到版本 JSON 地址（镜像失败自动回退官方源）
        report("清单", 0, 1, "读取版本清单");
        bool usedFallback = false;
        string manifestText;
        try
        {
            manifestText = await GetWithRetryAsync(Mirrors.ManifestUrl(source), ct).ConfigureAwait(false);
        }
        catch (Exception) when (source != "official")
        {
            usedFallback = true;
            source = "official";
            manifestText = await GetWithRetryAsync(Mirrors.ManifestUrl(source), ct).ConfigureAwait(false);
        }
        if (usedFallback) result.Errors.Clear();
        using var manifest = JsonDocument.Parse(manifestText);
        string versionJsonUrl = null;
        var manifestVersions = new List<(string id, string url)>();
        foreach (var v in manifest.RootElement.GetProperty("versions").EnumerateArray())
        {
            string id = v.GetProperty("id").GetString();
            string url = v.GetProperty("url").GetString();
            manifestVersions.Add((id, url));
            if (id == versionId) versionJsonUrl = url;
        }
        if (versionJsonUrl == null)
            throw new InvalidOperationException($"清单中找不到版本 {versionId}");

        // 2) 下载版本 JSON
        string vdir = Path.Combine(gameDir, "versions", versionId);
        Directory.CreateDirectory(vdir);
        string jsonPath = Path.Combine(vdir, versionId + ".json");
        if (!File.Exists(jsonPath))
        {
            string jsonText = await GetWithRetryAsync(Mirrors.RewriteUrl(versionJsonUrl, source), ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(jsonPath, jsonText, ct).ConfigureAwait(false);
        }
        result.JsonInstalled = true;
        report("清单", 1, 1, "版本 JSON 就绪");

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath, ct).ConfigureAwait(false));
        var root = doc.RootElement;
        string libDir = Path.Combine(gameDir, "libraries");

        // 3) 客户端 jar
        if (root.TryGetProperty("downloads", out var downloads) && downloads.TryGetProperty("client", out var client))
        {
            string url = Mirrors.RewriteUrl(client.GetProperty("url").GetString(), source);
            string sha1 = client.TryGetProperty("sha1", out var s) ? s.GetString() : null;
            string jarPath = Path.Combine(vdir, versionId + ".jar");
            report("客户端", 0, 1, "下载客户端 jar");
            result.ClientInstalled = await EnsureFileAsync(url, jarPath, sha1, ct).ConfigureAwait(false) || File.Exists(jarPath);
            report("客户端", 1, 1, "客户端 jar 就绪");
        }
        else
        {
            result.Errors.Add("版本 JSON 没有 downloads.client，可能不是原版清单");
        }

        // 4) 库文件
        var libTasks = new List<(string url, string path, string sha1)>();
        if (root.TryGetProperty("libraries", out var libs))
        {
            foreach (var lib in libs.EnumerateArray())
            {
                if (!lib.TryGetProperty("downloads", out var dl)) continue;
                if (dl.TryGetProperty("artifact", out var art))
                {
                    string path = art.TryGetProperty("path", out var p) ? p.GetString() : null;
                    string url = art.TryGetProperty("url", out var u) ? u.GetString() : null;
                    if (path == null || url == null) continue;
                    libTasks.Add((Mirrors.RewriteUrl(url, source), Path.Combine(libDir, path.Replace('/', Path.DirectorySeparatorChar)),
                        art.TryGetProperty("sha1", out var sh) ? sh.GetString() : null));
                }
                foreach (var classifierName in new[] { "classifiers" })
                {
                    if (!dl.TryGetProperty(classifierName, out var cls)) continue;
                    foreach (var c in cls.EnumerateObject())
                    {
                        string path = c.Value.TryGetProperty("path", out var cp) ? cp.GetString() : null;
                        string url = c.Value.TryGetProperty("url", out var cu) ? cu.GetString() : null;
                        if (path == null || url == null) continue;
                        libTasks.Add((Mirrors.RewriteUrl(url, source), Path.Combine(libDir, path.Replace('/', Path.DirectorySeparatorChar)),
                            c.Value.TryGetProperty("sha1", out var csh) ? csh.GetString() : null));
                    }
                }
            }
        }

        report("库文件", 0, libTasks.Count, "下载依赖库");
        int libDone = 0;
        await RunLimitedAsync(libTasks, 8, async item =>
        {
            bool existed = File.Exists(item.path);
            bool ok = await EnsureFileAsync(item.url, item.path, item.sha1, ct).ConfigureAwait(false);
            if (!ok) lock (result.Errors) result.Errors.Add("库下载失败: " + Path.GetFileName(item.path));
            else lock (result) { if (existed) result.LibrariesSkipped++; else result.LibrariesInstalled++; }
            int d = Interlocked.Increment(ref libDone);
            report("库文件", d, libTasks.Count, "");
        }, ct).ConfigureAwait(false);

        // 5) 资源（objects 按 sha1 落盘）
        int assetTotal = 0, assetDone = 0, assetNew = 0, assetOld = 0;
        try
        {
            string assetIndexName = root.TryGetProperty("assets", out var ai) ? ai.GetString() : "legacy";
            if (root.TryGetProperty("assetIndex", out var assetIndexEl) && assetIndexEl.TryGetProperty("url", out var aiu))
            {
                string indexUrl = Mirrors.RewriteUrl(aiu.GetString(), source);
                string indexPath = Path.Combine(gameDir, "assets", "indexes", assetIndexName + ".json");
                Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
                string indexText;
                if (!File.Exists(indexPath))
                {
                    indexText = await Http.GetStringAsync(indexUrl, ct).ConfigureAwait(false);
                    await File.WriteAllTextAsync(indexPath, indexText, ct).ConfigureAwait(false);
                }
                else indexText = await File.ReadAllTextAsync(indexPath, ct).ConfigureAwait(false);

                using var indexDoc = JsonDocument.Parse(indexText);
                var objects = new List<(string hash, string path)>();
                foreach (var obj in indexDoc.RootElement.GetProperty("objects").EnumerateObject())
                {
                    string hash = obj.Value.GetProperty("hash").GetString();
                    objects.Add((hash, Path.Combine(gameDir, "assets", "objects", hash.Substring(0, 2), hash)));
                }
                assetTotal = objects.Count;
                report("资源", 0, assetTotal, "下载资源对象");
                await RunLimitedAsync(objects, 8, async obj =>
                {
                    bool existed = File.Exists(obj.path);
                    if (!existed)
                    {
                        string url = Mirrors.AssetUrl(source, obj.hash);
                        if (await EnsureFileAsync(url, obj.path, obj.hash, ct).ConfigureAwait(false)) Interlocked.Increment(ref assetNew);
                        else lock (result.Errors) result.Errors.Add("资源下载失败: " + obj.hash);
                    }
                    else Interlocked.Increment(ref assetOld);
                    int d = Interlocked.Increment(ref assetDone);
                    report("资源", d, assetTotal, "");
                }, ct).ConfigureAwait(false);
                result.AssetsInstalled = assetNew;
                result.AssetsSkipped = assetOld;
            }
            else
            {
                report("资源", 0, 0, "该版本没有 assetIndex，跳过资源下载");
            }
        }
        catch (Exception ex)
        {
            result.Errors.Add("资源阶段失败: " + ex.Message);
        }

        report("完成", 1, 1, result.Summary);
        return result;
    }

    private static async Task<string> GetWithRetryAsync(string url, CancellationToken ct, int attempts = 3)
    {
        Exception last = null;
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                return await Http.GetStringAsync(url, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                last = ex;
                if (i < attempts - 1) await Task.Delay(400 * (i + 1), ct).ConfigureAwait(false);
            }
        }
        throw last!;
    }

    private static async Task RunLimitedAsync<T>(IReadOnlyList<T> items, int concurrency, Func<T, Task> work, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(concurrency);
        var tasks = items.Select(async item =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try { await work(item).ConfigureAwait(false); }
            finally { gate.Release(); }
        });
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    /// <summary>存在且 sha1 匹配就跳过；否则下载（先写 .part 再落盘）。</summary>
    private static async Task<bool> EnsureFileAsync(string url, string path, string expectedSha1, CancellationToken ct)
    {
        try
        {
            if (File.Exists(path) && (string.IsNullOrEmpty(expectedSha1) || await Sha1Async(path, ct).ConfigureAwait(false) == expectedSha1.ToLowerInvariant()))
                return true;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".part";
            bool downloaded = false;
            for (int attempt = 0; attempt < 3 && !downloaded; attempt++)
            {
                try
                {
                    using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        if (attempt == 2) return false;
                        await Task.Delay(400 * (attempt + 1), ct).ConfigureAwait(false);
                        continue;
                    }
                    await using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
                    await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
                    downloaded = true;
                }
                catch (OperationCanceledException) { throw; }
                catch
                {
                    if (attempt == 2) return false;
                    await Task.Delay(500 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
            if (!downloaded) return false;

            if (!string.IsNullOrEmpty(expectedSha1))
            {
                string actual = await Sha1Async(tmp, ct).ConfigureAwait(false);
                if (actual != expectedSha1.ToLowerInvariant())
                {
                    File.Delete(tmp);
                    return false;
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch { return false; }
    }

    public static async Task<string> Sha1Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var sha1 = SHA1.Create();
        var hash = await sha1.ComputeHashAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
