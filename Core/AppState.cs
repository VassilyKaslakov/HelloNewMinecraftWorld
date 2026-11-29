using System.Collections.Generic;
using System.Linq;

namespace Hnmw.Core;

/// <summary>全局状态：配置、版本列表、Java 列表。</summary>
public sealed class AppState
{
    public static AppState Current { get; } = new();

    public AppConfig Config { get; private set; } = AppConfig.Load();
    public List<VersionEntry> Versions { get; private set; } = new();
    public List<JavaInfo> Javas { get; private set; } = new();
    public LaunchService Launcher { get; private set; }

    private AppState()
    {
        Launcher = new LaunchService(Config);
        Reload();
    }

    public void Reload()
    {
        Versions = VersionScanner.Scan(Config.GameDir);
        Javas = JavaFinder.FindAll();
        if (!string.IsNullOrEmpty(Config.LastVersion) && Versions.All(v => v.Id != Config.LastVersion))
            Config.LastVersion = "";
        if (string.IsNullOrEmpty(Config.LastVersion) && Versions.Count > 0)
            Config.LastVersion = Versions[0].Id;
        if (string.IsNullOrEmpty(Config.JavaPath) && Javas.Count > 0)
            Config.JavaPath = Javas[0].Path;
    }

    public JavaInfo PreferredJava
    {
        get
        {
            if (!string.IsNullOrEmpty(Config.JavaPath))
            {
                var hit = Javas.FirstOrDefault(j => j.Path == Config.JavaPath);
                if (hit != null) return hit;
                return new JavaInfo { Path = Config.JavaPath, Major = 0, Raw = "手动指定" };
            }
            return Javas.FirstOrDefault();
        }
    }

    /// <summary>当前所选版本实际生效的游戏目录（考虑版本隔离）。</summary>
    public string EffectiveGameDirOfCurrent()
    {
        var v = Versions.FirstOrDefault(x => x.Id == Config.LastVersion) ?? Versions.FirstOrDefault();
        return GameDirResolver.Resolve(Config.GameDir, v);
    }

    public void Save()
    {
        Config.Save();
    }
}

