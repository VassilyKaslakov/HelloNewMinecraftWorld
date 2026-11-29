using System;
using System.IO;

namespace Hnmw.Core;

/// <summary>角色皮肤 / 披风：离线模式走 CustomSkinLoader 的本地皮肤目录。</summary>
public static class SkinService
{
    public static string Root(string gameDir) => Path.Combine(gameDir, "CustomSkinLoader", "LocalSkin");

    public static string SkinDir(string gameDir) => Path.Combine(Root(gameDir), "skins");

    public static string CapeDir(string gameDir) => Path.Combine(Root(gameDir), "capes");

    public static string SkinPath(string gameDir, string playerName)
        => Path.Combine(SkinDir(gameDir), SafeName(playerName) + ".png");

    public static string CapePath(string gameDir, string playerName)
        => Path.Combine(CapeDir(gameDir), SafeName(playerName) + ".png");

    public static string InstallSkin(string gameDir, string playerName, string sourcePng)
    {
        Directory.CreateDirectory(SkinDir(gameDir));
        string target = SkinPath(gameDir, playerName);
        File.Copy(sourcePng, target, true);
        return target;
    }

    public static string InstallCape(string gameDir, string playerName, string sourcePng)
    {
        Directory.CreateDirectory(CapeDir(gameDir));
        string target = CapePath(gameDir, playerName);
        File.Copy(sourcePng, target, true);
        return target;
    }

    public static bool HasSkin(string gameDir, string playerName) => File.Exists(SkinPath(gameDir, playerName));
    public static bool HasCape(string gameDir, string playerName) => File.Exists(CapePath(gameDir, playerName));

    public static void RemoveSkin(string gameDir, string playerName)
    {
        string p = SkinPath(gameDir, playerName);
        if (File.Exists(p)) File.Delete(p);
    }

    public static void RemoveCape(string gameDir, string playerName)
    {
        string p = CapePath(gameDir, playerName);
        if (File.Exists(p)) File.Delete(p);
    }

    /// <summary>CustomSkinLoader 是否已安装（mods 目录里找 jar）。</summary>
    public static bool HasCustomSkinLoader(string gameDir)
    {
        string mods = Path.Combine(gameDir, "mods");
        if (!Directory.Exists(mods)) return false;
        foreach (var f in Directory.GetFiles(mods, "*.jar"))
            if (Path.GetFileName(f).Contains("CustomSkinLoader", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string SafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Steve";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim();
    }
}
