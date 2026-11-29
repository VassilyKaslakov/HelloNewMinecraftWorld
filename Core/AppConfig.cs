using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Hnmw.Core;

public sealed class AppConfig
{
    public string GameDir { get; set; } = DefaultGameDir();
    public string JavaPath { get; set; } = "";
    public string PlayerName { get; set; } = "Steve";
    public int MemoryMb { get; set; } = 4096;
    public string DownloadSource { get; set; } = "bmclapi";
    public string LastVersion { get; set; } = "";

    // 个性化 / 皮肤
    public string AccentHex { get; set; } = "#FF34E0A1";
    public string Accent2Hex { get; set; } = "#FF3FA9FF";
    public string PanelHex { get; set; } = "#FF121A20";
    public string CardHex { get; set; } = "#FF17222A";
    public string BgHex { get; set; } = "#FF0B1013";
    public string LineHex { get; set; } = "#FF22303A";
    public string TextHex { get; set; } = "#FFE6F1F4";
    public string SubHex { get; set; } = "#FF8FA3AD";
    public string InputHex { get; set; } = "#FF0E161B";
    public string HoverHex { get; set; } = "#FF17222A";
    public string LogTextHex { get; set; } = "#FFA9BEC7";
    public string ThemeMode { get; set; } = "dark";
    public double CornerRadius { get; set; } = 16;
    public bool BackgroundBlur { get; set; } = true;
    public string BackgroundImage { get; set; } = "";
    public int BackgroundOpacity { get; set; } = 45;
    public string LauncherName { get; set; } = "Hello New Minecraft World";

    // 其他设置
    public string ExtraJvmArgs { get; set; } = "";
    public bool UseDefaultJvmArgs { get; set; } = true;
    public string CustomJvmArgs { get; set; } = "";
    public string ExtraGameArgs { get; set; } = "";
    public bool HideOnLaunch { get; set; }
    public bool CloseOnGameExit { get; set; }

    // 更新
    public bool AutoCheckUpdate { get; set; } = true;

    // 正版登录
    public string MsClientId { get; set; } = "";
    public string MsRefreshToken { get; set; } = "";
    public string MsName { get; set; } = "";
    public string MsUuid { get; set; } = "";
    public string MsAccessToken { get; set; } = "";
    public string MsTokenExpires { get; set; } = "";

    // 联机
    public List<ServerEntry> Servers { get; set; } = new();

    private static string ConfigFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "HelloNewMinecraftWorld", "config.json");

    /// <summary>便携布局：游戏目录默认在 exe 同级的 .minecraft（PCL 那种单 exe 用法）。</summary>
    private static bool CanWriteDir(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, ".hnmw-write-test");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    public static string DefaultGameDir()
    {
        string baseDir = AppContext.BaseDirectory;
        string portable = Path.Combine(baseDir, ".minecraft");
        if (Directory.Exists(portable)) return portable;
        if (CanWriteDir(baseDir)) return portable;

        // 装在 Program Files 之类不可写的位置时，落到文档目录
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "HelloNewMinecraftWorld", ".minecraft");
    }

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigFile))
            {
                var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigFile));
                if (c != null)
                {
                    if (string.IsNullOrWhiteSpace(c.GameDir)) c.GameDir = DefaultGameDir();
                    return c;
                }
            }
        }
        catch { }
        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
            File.WriteAllText(ConfigFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
