using System;
using System.IO;

namespace Hnmw.Core;

/// <summary>
/// 版本隔离判定：PCL 的整合包会把 mods/config/saves 放在 versions/&lt;id&gt;/ 里，
/// 启动时必须把这些目录当成 gameDir，否则 Forge 会去根 .minecraft\mods 找（空的）。
/// </summary>
public static class GameDirResolver
{
    private static readonly string[] Markers =
    {
        "mods", "config", "saves", "resourcepacks", "options.txt", "shaderpacks", "kubejs", "defaultconfigs"
    };

    public static string Resolve(string baseGameDir, VersionEntry version)
    {
        if (version == null || string.IsNullOrEmpty(version.Dir)) return baseGameDir;
        try
        {
            int hits = 0;
            foreach (var m in Markers)
            {
                string p = Path.Combine(version.Dir, m);
                if (Directory.Exists(p) || File.Exists(p)) hits++;
            }
            // 至少两个隔离特征才算隔离版本，避免误判普通版本目录
            return hits >= 2 ? version.Dir : baseGameDir;
        }
        catch
        {
            return baseGameDir;
        }
    }

    /// <summary>该版本实际会加载的 mods 目录。</summary>
    public static string ModsDir(string baseGameDir, VersionEntry version)
        => Path.Combine(Resolve(baseGameDir, version), "mods");
}
