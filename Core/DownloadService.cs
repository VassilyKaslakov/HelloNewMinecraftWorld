using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public sealed class RemoteVersion
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Url { get; set; } = "";
    public string ReleaseTime { get; set; } = "";
    public string TypeText => Type == "release" ? "正式版" : Type == "snapshot" ? "快照" : Type;
}

/// <summary>沿用 PCL 使用的公开下载源（BMCLAPI / 官方），只做地址收敛，不改协议。</summary>
public static class Mirrors
{
    public const string BmclapiRoot = "https://bmclapi2.bangbang93.com";
    public const string OfficialRoot = "https://piston-meta.mojang.com";

    public static string ManifestUrl(string source) =>
        source == "official"
            ? OfficialRoot + "/mc/game/version_manifest_v2.json"
            : BmclapiRoot + "/mc/game/version_manifest_v2.json";

    public static string LibraryBase(string source) =>
        source == "official"
            ? "https://libraries.minecraft.net/"
            : BmclapiRoot + "/libraries/";

    public static string AssetBase(string source) =>
        source == "official"
            ? "https://resources.download.minecraft.net/"
            : BmclapiRoot + "/assets/";

    public static string VersionJsonBase(string source) => LibraryBase(source).Replace("/libraries/", "/version/");

    /// <summary>把官方地址改写到镜像前缀；official 源原样返回。</summary>
    public static string RewriteUrl(string url, string source)
    {
        if (string.IsNullOrEmpty(url) || source == "official") return url;
        return url
            .Replace("https://piston-meta.mojang.com", BmclapiRoot, StringComparison.OrdinalIgnoreCase)
            .Replace("https://launchermeta.mojang.com", BmclapiRoot, StringComparison.OrdinalIgnoreCase)
            .Replace("https://launcher.mojang.com", BmclapiRoot, StringComparison.OrdinalIgnoreCase)
            .Replace("https://libraries.minecraft.net", BmclapiRoot + "/libraries", StringComparison.OrdinalIgnoreCase)
            .Replace("https://resources.download.minecraft.net", BmclapiRoot + "/assets", StringComparison.OrdinalIgnoreCase);
    }

    public static string AssetUrl(string source, string hash) =>
        source == "official"
            ? "https://resources.download.minecraft.net/" + hash.Substring(0, 2) + "/" + hash
            : BmclapiRoot + "/assets/" + hash.Substring(0, 2) + "/" + hash;
}

public static class DownloadService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task<List<RemoteVersion>> GetVersionsAsync(string source, CancellationToken ct = default)
    {
        string url = Mirrors.ManifestUrl(source);
        using var resp = await Http.GetAsync(url, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        var list = new List<RemoteVersion>();
        if (doc.RootElement.TryGetProperty("versions", out var versions))
        {
            foreach (var v in versions.EnumerateArray())
            {
                list.Add(new RemoteVersion
                {
                    Id = v.GetProperty("id").GetString() ?? "",
                    Type = v.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "",
                    Url = v.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "",
                    ReleaseTime = v.TryGetProperty("releaseTime", out var r) ? (r.GetString() ?? "").Replace('T', ' ').Split('.')[0] : ""
                });
            }
        }
        return list;
    }
}
