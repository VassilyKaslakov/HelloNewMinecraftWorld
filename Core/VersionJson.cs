using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hnmw.Core;

/// <summary>处理 inheritsFrom：把父版本 json 与子版本合并（库、参数、assets、主类等）。</summary>
public static class VersionJson
{
    public static JsonObject LoadMerged(string gameDir, string versionId, string jsonPath, out List<string> warnings)
    {
        warnings = new List<string>();
        var child = JsonNode.Parse(File.ReadAllText(jsonPath))!.AsObject();
        return Merge(child, gameDir, warnings, 0);
    }

    private static JsonObject Merge(JsonObject child, string gameDir, List<string> warnings, int depth)
    {
        if (depth > 8)
        {
            warnings.Add("inheritsFrom 层数过深，已停止合并");
            return child;
        }
        string parentId = null;
        if (child["inheritsFrom"] is JsonValue pv)
        {
            try { parentId = pv.GetValue<string>(); } catch { parentId = null; }
        }
        if (string.IsNullOrEmpty(parentId)) return child;

        string parentJson = Path.Combine(gameDir, "versions", parentId, parentId + ".json");
        if (!File.Exists(parentJson))
        {
            warnings.Add($"父版本 {parentId} 的 json 不存在：{parentJson}");
            return child;
        }

        var parent = Merge(JsonNode.Parse(File.ReadAllText(parentJson))!.AsObject(), gameDir, warnings, depth + 1);
        var merged = (JsonObject)parent.DeepClone();

        foreach (var kv in child.ToList())
        {
            switch (kv.Key)
            {
                case "libraries":
                {
                    var combined = new JsonArray();
                    if (merged["libraries"] is JsonArray pl)
                        foreach (var x in pl.ToList()) combined.Add(x?.DeepClone());
                    if (kv.Value is JsonArray cl)
                        foreach (var x in cl.ToList()) combined.Add(x?.DeepClone());
                    merged["libraries"] = combined;
                    break;
                }
                case "arguments":
                {
                    var margs = merged["arguments"] as JsonObject ?? new JsonObject();
                    if (kv.Value is JsonObject cargs)
                    {
                        foreach (var ak in cargs.ToList())
                        {
                            if (ak.Key is "game" or "jvm")
                            {
                                var combined = new JsonArray();
                                if (margs[ak.Key] is JsonArray pa)
                                    foreach (var x in pa.ToList()) combined.Add(x?.DeepClone());
                                if (ak.Value is JsonArray ca)
                                    foreach (var x in ca.ToList()) combined.Add(x?.DeepClone());
                                margs[ak.Key] = combined;
                            }
                            else margs[ak.Key] = ak.Value?.DeepClone();
                        }
                    }
                    merged["arguments"] = margs;
                    break;
                }
                case "inheritsFrom":
                    break;
                default:
                    merged[kv.Key] = kv.Value?.DeepClone();
                    break;
            }
        }
        return merged;
    }

    /// <summary>客户端 jar 可能来自本版本目录，也可能来自被继承的原版版本目录。</summary>
    public static string ResolveClientJar(string gameDir, string versionId, string jsonPath, JsonObject merged)
    {
        var names = new List<string>();
        if (merged?["jar"] is JsonValue jv)
        {
            try { names.Add(jv.GetValue<string>()); } catch { }
        }
        names.Add(versionId);

        // 沿继承链补上父版本 id
        try
        {
            var cur = jsonPath;
            for (int i = 0; i < 8; i++)
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(cur));
                if (!doc.RootElement.TryGetProperty("inheritsFrom", out var p)) break;
                string pid = p.GetString();
                if (string.IsNullOrEmpty(pid)) break;
                names.Add(pid);
                cur = Path.Combine(gameDir, "versions", pid, pid + ".json");
                if (!File.Exists(cur)) break;
            }
        }
        catch { }

        foreach (var n in names.Distinct())
        {
            string p = Path.Combine(gameDir, "versions", n, n + ".jar");
            if (File.Exists(p)) return p;
        }
        return Path.Combine(Path.GetDirectoryName(jsonPath) ?? gameDir, versionId + ".jar");
    }
}
