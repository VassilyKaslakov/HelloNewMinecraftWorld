using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public sealed class ImportResult
{
    public string Layout { get; set; } = "";
    public int Files { get; set; }
    public List<string> Versions { get; } = new();
    public List<string> Notes { get; } = new();
    public string Summary => $"布局 {Layout}：写入 {Files} 个文件，识别到 {Versions.Count} 个版本";
}

/// <summary>整合包 zip 导入：兼容三种常见布局。</summary>
public static class ModpackImporter
{
    public static Task<ImportResult> ImportAsync(string zipPath, string gameDir, IProgress<string> log, CancellationToken ct)
        => Task.Run(() => Import(zipPath, gameDir, log, ct), ct);

    public static ImportResult Import(string zipPath, string gameDir, IProgress<string> log, CancellationToken ct)
    {
        if (!File.Exists(zipPath)) throw new FileNotFoundException("找不到整合包", zipPath);
        Directory.CreateDirectory(gameDir);
        var result = new ImportResult();

        using var zip = ZipFile.OpenRead(zipPath);
        var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
        string root = DetectPrefix(entries.Select(e => e.FullName));
        result.Layout = root switch
        {
            "versions" => "PCL/HMCL 导出（含 versions/）",
            "minecraft" => "CurseForge（minecraft/）",
            "mods" => "纯 mods 包",
            _ => "根目录直接释放"
        };
        log?.Report("识别布局：" + result.Layout);

        int done = 0;
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            string rel = entry.FullName.Replace('\\', '/');
            if (!string.IsNullOrEmpty(root) && root != "versions" && rel.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                rel = rel.Substring(root.Length + 1);
            else if (root == "mods")
                rel = "mods/" + Path.GetFileName(rel);

            if (rel.EndsWith("/")) continue;
            if (rel.Contains("..")) continue; // 防目录穿越

            string target = Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
            done++;
            if (done % 200 == 0) log?.Report($"已写入 {done} 个文件…");
        }
        result.Files = done;

        // 识别版本目录
        string vdir = Path.Combine(gameDir, "versions");
        if (Directory.Exists(vdir))
            foreach (var d in Directory.GetDirectories(vdir))
            {
                string id = Path.GetFileName(d);
                if (File.Exists(Path.Combine(d, id + ".json"))) result.Versions.Add(id);
            }

        // CurseForge manifest 提示
        string manifest = Path.Combine(gameDir, "manifest.json");
        if (File.Exists(manifest))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("minecraft", out var mc) && mc.TryGetProperty("version", out var v))
                    result.Notes.Add("这是 CurseForge 整合包，目标 MC 版本 " + v.GetString() + "；manifest 里的远程 mod 需要联网下载（当前未实现）");
            }
            catch { }
        }

        log?.Report(result.Summary);
        foreach (var n in result.Notes) log?.Report("提示：" + n);
        return result;
    }

    /// <summary>找出压缩包里的公共顶层目录（versions / minecraft / mods 优先）。</summary>
    private static string DetectPrefix(IEnumerable<string> names)
    {
        var list = names.Select(n => n.Replace('\\', '/')).Where(n => n.Contains("/")).ToList();
        if (list.Count == 0) return "";
        foreach (var candidate in new[] { "versions", "minecraft", "mods" })
        {
            if (list.Any(n => n.StartsWith(candidate + "/", StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
        var tops = list.Select(n => n.Substring(0, n.IndexOf('/'))).Distinct().ToList();
        return tops.Count == 1 ? tops[0] : "";
    }
}
