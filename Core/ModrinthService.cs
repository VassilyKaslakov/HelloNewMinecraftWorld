using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public sealed class ModHit
{
    public string ProjectId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "";
    public long Downloads { get; set; }
    public string IconUrl { get; set; } = "";
    public string Meta => $"{Author}  ·  {Downloads:N0} 次下载";
}

public sealed class ModFile
{
    public string Url { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Sha1 { get; set; } = "";
    public string VersionName { get; set; } = "";
}

/// <summary>Modrinth 社区模组：搜索 + 取适配文件 + 下载到 mods。</summary>
public static class ModrinthService
{
    private const string Api = "https://api.modrinth.com/v2";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("HelloNewMinecraftWorld/0.3 (launcher; local)");
        return c;
    }

    public static async Task<List<ModHit>> SearchAsync(string query, string mcVersion, string loader,
        string category, string sortIndex, int limit, CancellationToken ct)
    {
        var facets = new List<string> { "[\"project_type:mod\"]" };
        if (!string.IsNullOrWhiteSpace(mcVersion) && mcVersion != "all") facets.Add($"[\"versions:{mcVersion}\"]");
        if (!string.IsNullOrWhiteSpace(loader) && loader != "vanilla") facets.Add($"[\"categories:{loader}\"]");
        if (!string.IsNullOrWhiteSpace(category) && category != "all") facets.Add($"[\"categories:{category}\"]");

        string index = string.IsNullOrWhiteSpace(sortIndex) ? "newest" : sortIndex;
        string url = $"{Api}/search?query={Uri.EscapeDataString(query ?? "")}&limit={limit}&index={index}" +
                     $"&facets={Uri.EscapeDataString("[" + string.Join(",", facets) + "]")}";

        string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        var list = new List<ModHit>();
        foreach (var h in doc.RootElement.GetProperty("hits").EnumerateArray())
        {
            list.Add(new ModHit
            {
                ProjectId = h.GetProperty("project_id").GetString(),
                Slug = h.TryGetProperty("slug", out var s) ? s.GetString() : "",
                Title = h.GetProperty("title").GetString(),
                Description = h.TryGetProperty("description", out var d) ? d.GetString() : "",
                Author = h.TryGetProperty("author", out var a) ? a.GetString() : "",
                Downloads = h.TryGetProperty("downloads", out var dl) ? dl.GetInt64() : 0,
                IconUrl = h.TryGetProperty("icon_url", out var ic) ? ic.GetString() ?? "" : ""
            });
        }
        return list;
    }

    public static async Task<ModFile> GetPrimaryFileAsync(string projectId, string mcVersion, string loader, CancellationToken ct)
    {
        string url = $"{Api}/project/{projectId}/version";
        if (!string.IsNullOrWhiteSpace(mcVersion) || !string.IsNullOrWhiteSpace(loader))
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(mcVersion)) parts.Add("game_versions=" + Uri.EscapeDataString($"[\"{mcVersion}\"]"));
            if (!string.IsNullOrWhiteSpace(loader) && loader != "vanilla") parts.Add("loaders=" + Uri.EscapeDataString($"[\"{loader}\"]"));
            url += "?" + string.Join("&", parts);
        }

        string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return null;

        var v = doc.RootElement[0];
        JsonElement file = default;
        bool found = false;
        foreach (var f in v.GetProperty("files").EnumerateArray())
        {
            if (f.TryGetProperty("primary", out var p) && p.GetBoolean()) { file = f; found = true; break; }
        }
        if (!found) file = v.GetProperty("files")[0];

        return new ModFile
        {
            Url = file.GetProperty("url").GetString(),
            FileName = file.GetProperty("filename").GetString(),
            Sha1 = file.TryGetProperty("hashes", out var h) && h.TryGetProperty("sha1", out var s1) ? s1.GetString() : "",
            VersionName = v.TryGetProperty("version_number", out var vn) ? vn.GetString() : ""
        };
    }

    public static async Task<string> DownloadToModsAsync(ModFile file, string gameDir, IProgress<string> log, CancellationToken ct)
    {
        string mods = Path.Combine(gameDir, "mods");
        Directory.CreateDirectory(mods);
        string target = Path.Combine(mods, file.FileName);
        log?.Report("下载 " + file.FileName);
        using var resp = await Http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
        log?.Report($"已保存：{target}（{new FileInfo(target).Length / 1024} KB）");
        return target;
    }
}
