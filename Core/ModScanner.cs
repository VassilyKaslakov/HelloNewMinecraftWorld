using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hnmw.Core;

public sealed class ModEntry
{
    public string FileName { get; set; } = "";
    public string Path { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool Enabled { get; set; }

    public string SizeText => SizeBytes >= 1024 * 1024
        ? (SizeBytes / 1024.0 / 1024.0).ToString("0.0") + " MB"
        : Math.Max(1, SizeBytes / 1024) + " KB";

    public string StateText => Enabled ? "已启用" : "已禁用";
}

public static class ModScanner
{
    public static string ModsDir(string gameDir) => System.IO.Path.Combine(gameDir, "mods");

    public static List<ModEntry> Scan(string gameDir)
    {
        var list = new List<ModEntry>();
        string dir = ModsDir(gameDir);
        if (!Directory.Exists(dir)) return list;

        foreach (var f in Directory.GetFiles(dir))
        {
            string name = System.IO.Path.GetFileName(f);
            bool enabled;
            if (name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) enabled = true;
            else if (name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)) enabled = false;
            else continue;

            list.Add(new ModEntry
            {
                FileName = name,
                Path = f,
                Enabled = enabled,
                SizeBytes = new FileInfo(f).Length
            });
        }
        return list.OrderByDescending(m => m.Enabled).ThenBy(m => m.FileName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>启用/禁用：只改扩展名，不动文件内容。</summary>
    public static ModEntry Toggle(ModEntry mod)
    {
        string newPath;
        if (mod.Enabled)
        {
            newPath = mod.Path.Substring(0, mod.Path.Length - ".jar".Length) + ".jar.disabled";
        }
        else
        {
            if (!mod.Path.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)) return mod;
            newPath = mod.Path.Substring(0, mod.Path.Length - ".jar.disabled".Length) + ".jar";
        }
        File.Move(mod.Path, newPath);
        mod.Path = newPath;
        mod.FileName = System.IO.Path.GetFileName(newPath);
        mod.Enabled = !mod.Enabled;
        return mod;
    }
}
