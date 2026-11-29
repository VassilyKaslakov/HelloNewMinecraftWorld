using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Hnmw.Core;

public sealed class VersionEntry
{
    public string Id { get; set; } = "";
    public string Dir { get; set; } = "";
    public string JsonPath { get; set; } = "";
    public string Type { get; set; } = "release";
    public string MainClass { get; set; } = "";
    public string ReleaseTime { get; set; } = "";
    public int LibraryCount { get; set; }

    public string Loader
    {
        get
        {
            string t = (Id + " " + MainClass).ToLowerInvariant();
            if (t.Contains("fabric")) return "Fabric";
            if (t.Contains("quilt")) return "Quilt";
            if (t.Contains("neoforge")) return "NeoForge";
            if (t.Contains("forge")) return "Forge";
            if (t.Contains("optifine")) return "OptiFine";
            return "Vanilla";
        }
    }

    public string SubTitle
    {
        get
        {
            var parts = new List<string> { Loader };
            if (LibraryCount > 0) parts.Add($"{LibraryCount} 个库");
            if (!string.IsNullOrEmpty(ReleaseTime)) parts.Add(ReleaseTime);
            return string.Join("  ·  ", parts);
        }
    }
}

public static class VersionScanner
{
    public static List<VersionEntry> Scan(string gameDir)
    {
        var list = new List<VersionEntry>();
        string vdir = Path.Combine(gameDir, "versions");
        if (!Directory.Exists(vdir)) return list;

        foreach (var dir in Directory.GetDirectories(vdir))
        {
            string id = Path.GetFileName(dir);
            string json = Path.Combine(dir, id + ".json");
            if (!File.Exists(json))
            {
                var any = Directory.GetFiles(dir, "*.json").FirstOrDefault();
                if (any == null) continue;
                json = any;
            }
            var entry = new VersionEntry { Id = id, Dir = dir, JsonPath = json };
            try
            {
                var merged = VersionJson.LoadMerged(gameDir, id, json, out _);
                using var doc = JsonDocument.Parse(merged.ToJsonString());
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var i) && i.GetString() is string sid && !string.IsNullOrEmpty(sid))
                    entry.Id = sid;
                if (root.TryGetProperty("type", out var t)) entry.Type = t.GetString() ?? "release";
                if (root.TryGetProperty("mainClass", out var mc)) entry.MainClass = mc.GetString() ?? "";
                if (root.TryGetProperty("releaseTime", out var rt))
                {
                    var raw = (rt.GetString() ?? "").Replace('T', ' ').Split('+')[0].Split('.')[0];
                    entry.ReleaseTime = raw;
                }
                if (root.TryGetProperty("libraries", out var libs) && libs.ValueKind == JsonValueKind.Array)
                    entry.LibraryCount = libs.GetArrayLength();
            }
            catch (Exception ex)
            {
                entry.MainClass = "解析失败: " + ex.Message;
            }
            list.Add(entry);
        }
        return list.OrderByDescending(v => v.ReleaseTime).ThenBy(v => v.Id).ToList();
    }
}
