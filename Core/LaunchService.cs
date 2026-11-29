using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Hnmw.Core;

/// <summary>启动计划：只做参数构建，不启动进程，便于自检。</summary>
public sealed class LaunchPlan
{
    public string JavaPath { get; set; } = "";
    public string WorkingDir { get; set; } = "";
    public string MainClass { get; set; } = "";
    public List<string> Args { get; set; } = new();
    public int ClasspathCount { get; set; }
    public int NativeJars { get; set; }
    public int MissingLibs { get; set; }
    public string NativesDir { get; set; } = "";
    public string ClientJar { get; set; } = "";
    public List<string> Warnings { get; } = new();
    public bool HasClientJar => File.Exists(ClientJar);

    public string Summary =>
        $"Java: {JavaPath}{Environment.NewLine}" +
        $"主类: {MainClass}{Environment.NewLine}" +
        $"类路径: {ClasspathCount} 项   natives: {NativeJars}  缺失库: {MissingLibs}{Environment.NewLine}" +
        $"客户端 jar: {ClientJar} ({(HasClientJar ? "存在" : "缺失")}){Environment.NewLine}" +
        $"参数总数: {Args.Count}   空参数: {Args.Count(a => a.Length == 0)}";
}

public sealed class LaunchService
{
    private readonly AppConfig _cfg;
    public event Action<string> Output;
    public string LastLogFile { get; private set; } = "";

    public LaunchService(AppConfig cfg) { _cfg = cfg; }

    private void Log(string line)
    {
        Output?.Invoke(line);
        try
        {
            if (!string.IsNullOrEmpty(LastLogFile))
                File.AppendAllText(LastLogFile, line + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }

    // ---------------- 参数构建（无副作用，除了解压 natives） ----------------
    public LaunchPlan Plan(VersionEntry version, JavaInfo java, string quickPlayServer = null)
    {
        // 版本隔离：像 香草纪元 这类整合包，mods/config/saves 都在 versions/<id>/ 里，
        // 必须把 --gameDir 指到版本目录，否则 Forge 会去根 .minecraft\mods 找（空的）→ 没有模组
        string gameDir = GameDirResolver.Resolve(_cfg.GameDir, version);
        var plan = new LaunchPlan { JavaPath = java?.Path ?? "", WorkingDir = gameDir };

        // 合并 inheritsFrom（Forge/Fabric 装出来的版本只有增量 json）
        var merged = VersionJson.LoadMerged(_cfg.GameDir, version.Id, version.JsonPath, out var mergeWarnings);
        plan.Warnings.AddRange(mergeWarnings);
        using var doc = JsonDocument.Parse(merged.ToJsonString());
        var json = doc.RootElement;

        plan.MainClass = json.TryGetProperty("mainClass", out var mcEl) ? mcEl.GetString() ?? "" : "";
        string assetsIndex = json.TryGetProperty("assets", out var aiEl) ? aiEl.GetString() ?? "legacy" : "legacy";

        string nativesDir = Path.Combine(version.Dir, "natives-hnmw");
        Directory.CreateDirectory(nativesDir);
        plan.NativesDir = nativesDir;
        string libDir = Path.Combine(_cfg.GameDir, "libraries");
        string assetsRoot = Path.Combine(_cfg.GameDir, "assets");

        var classpath = new List<string>();

        if (json.TryGetProperty("libraries", out var libs) && libs.ValueKind == JsonValueKind.Array)
        {
            foreach (var lib in libs.EnumerateArray())
            {
                if (!RulesAllow(lib)) continue;
                string rel = ArtifactPath(lib);
                if (string.IsNullOrEmpty(rel)) continue;
                string full = Path.Combine(libDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full)) { plan.MissingLibs++; continue; }

                if (IsNative(lib))
                {
                    try { ZipFile.ExtractToDirectory(full, nativesDir, true); plan.NativeJars++; }
                    catch (Exception ex) { plan.Warnings.Add($"解压 natives 失败 {Path.GetFileName(full)}: {ex.Message}"); }
                }
                else classpath.Add(full);
            }
        }

        string clientJar = VersionJson.ResolveClientJar(_cfg.GameDir, version.Id, version.JsonPath, merged);
        plan.ClientJar = clientJar;
        if (File.Exists(clientJar)) classpath.Add(clientJar);
        else plan.Warnings.Add($"找不到客户端 jar：{clientJar}");

        plan.ClasspathCount = classpath.Count;

        bool msa = !string.IsNullOrEmpty(_cfg.MsName) && !string.IsNullOrEmpty(_cfg.MsUuid)
                   && !string.IsNullOrEmpty(_cfg.MsAccessToken);
        var repl = new Dictionary<string, string>
        {
            ["natives_directory"] = nativesDir,
            ["launcher_name"] = "HelloNewMinecraftWorld",
            ["launcher_version"] = "0.2.0",
            ["classpath"] = string.Join(Path.PathSeparator, classpath),
            ["classpath_separator"] = Path.PathSeparator.ToString(),
            ["library_directory"] = libDir,
            ["version_name"] = version.Id,
            ["game_directory"] = gameDir,
            ["assets_root"] = assetsRoot,
            ["assets_index_name"] = assetsIndex,
            ["auth_player_name"] = msa ? _cfg.MsName : _cfg.PlayerName,
            ["auth_uuid"] = msa ? _cfg.MsUuid : OfflineUuid(_cfg.PlayerName),
            ["auth_access_token"] = msa ? _cfg.MsAccessToken : "0",
            ["clientid"] = "0",
            ["auth_xuid"] = "0",
            ["user_type"] = msa ? "msa" : "legacy",
            ["version_type"] = "release",
        };

        if (_cfg.UseDefaultJvmArgs)
        {
            plan.Args.Add($"-Xmx{Math.Max(512, _cfg.MemoryMb)}M");
            plan.Args.Add($"-Xms{Math.Min(Math.Max(512, _cfg.MemoryMb), 1024)}M");
            plan.Args.Add("-Dfile.encoding=UTF-8");
            plan.Args.Add("-Dstdout.encoding=UTF-8");
            plan.Args.Add("-Dstderr.encoding=UTF-8");
            plan.Args.Add("-Dminecraft.launcher.brand=HelloNewMinecraftWorld");
            plan.Args.Add("-Dminecraft.launcher.version=0.2.0");
        }
        else
        {
            // 自定义模式：用户完全接管 JVM 参数（-Xmx 等也要自己写）
            foreach (var custom in SplitArgs(_cfg.CustomJvmArgs))
                plan.Args.Add(custom);
        }

        if (!string.IsNullOrWhiteSpace(_cfg.ExtraJvmArgs))
        {
            foreach (var extra in _cfg.ExtraJvmArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                plan.Args.Add(extra);
        }

        if (json.TryGetProperty("arguments", out var args) && args.TryGetProperty("jvm", out var jvm))
            plan.Args.AddRange(Expand(jvm, repl));

        if (!string.IsNullOrEmpty(plan.MainClass)) plan.Args.Add(plan.MainClass);

        var gameArgs = Expand(json.TryGetProperty("arguments", out var a2) && a2.TryGetProperty("game", out var g) ? g : default, repl);
        if (gameArgs.Count == 0 && json.TryGetProperty("minecraftArguments", out var legacyArgs))
            gameArgs.AddRange((legacyArgs.GetString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => Substitute(x, repl)));

        // 兜底：清掉空参数，避免 Java 端解析崩溃（如 --width ""）
        plan.Args.AddRange(gameArgs.Where(x => x.Length > 0));

        // 高级设置：额外游戏参数（追加到游戏参数末尾，用户自己负责合法性）
        foreach (var extra in SplitArgs(_cfg.ExtraGameArgs))
            plan.Args.Add(extra);

        var unresolved = plan.Args.Where(a => a.Contains("${")).ToList();
        foreach (var u in unresolved) plan.Warnings.Add("未解析的占位符: " + u);

        // 联机：1.20+ 支持启动即直连服务器
        if (!string.IsNullOrWhiteSpace(quickPlayServer))
        {
            plan.Args.Add("--quickPlayMultiplayer");
            plan.Args.Add(quickPlayServer.Trim());
        }
        return plan;
    }

    public Process Start(VersionEntry version, JavaInfo java, string quickPlayServer = null)
    {
        string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HelloNewMinecraftWorld", "logs");
        Directory.CreateDirectory(logDir);
        LastLogFile = Path.Combine(logDir, $"launch-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        File.WriteAllText(LastLogFile, $"Hello New Minecraft World  ·  启动 {version.Id}{Environment.NewLine}", Encoding.UTF8);

        var plan = Plan(version, java, quickPlayServer);
        Log($"[信息] 版本 {version.Id}  主类 {plan.MainClass}");
        Log($"[信息] Java {java.Major}  {java.Path}");
        Log($"[信息] 内存 {_cfg.MemoryMb} MB   类路径 {plan.ClasspathCount} 项   natives {plan.NativeJars} 个");
        foreach (var w in plan.Warnings) Log("[警告] " + w);
        if (plan.MissingLibs > 0) Log($"[警告] 有 {plan.MissingLibs} 个库文件缺失，游戏可能无法启动");
        if (!plan.HasClientJar) Log("[警告] 客户端 jar 缺失，启动大概率失败");

        var psi = new ProcessStartInfo(plan.JavaPath)
        {
            WorkingDirectory = plan.WorkingDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in plan.Args) psi.ArgumentList.Add(a);

        Log("[信息] 正在启动游戏进程…");
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) Log(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) Log(e.Data); };
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        return proc;
    }

    /// <summary>按空白切参数，支持用双引号包住含空格的值。</summary>
    private static IEnumerable<string> SplitArgs(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) yield break;
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (char c in raw)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (!quoted && char.IsWhiteSpace(c))
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    // ---------------- 规则 ----------------
    private static readonly Dictionary<string, bool> Features = new()
    {
        ["is_demo_user"] = false,
        ["has_custom_resolution"] = false,
        ["has_quick_plays_support"] = false,
        ["is_quick_play_singleplayer"] = false,
        ["is_quick_play_multiplayer"] = false,
        ["is_quick_play_realms"] = false,
    };

    private static bool RulesAllow(JsonElement lib)
    {
        if (!lib.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array)
            return true;
        bool allow = false;
        foreach (var rule in rules.EnumerateArray())
        {
            string action = rule.TryGetProperty("action", out var ac) ? ac.GetString() ?? "" : "";
            if (RuleMatches(rule)) allow = action == "allow";
        }
        return allow;
    }

    private static bool RuleMatches(JsonElement rule)
    {
        if (rule.TryGetProperty("features", out var feats) && feats.ValueKind == JsonValueKind.Object)
        {
            foreach (var f in feats.EnumerateObject())
            {
                bool want = f.Value.ValueKind == JsonValueKind.True;
                bool have = Features.TryGetValue(f.Name, out var v) && v;
                if (want != have) return false;
            }
        }
        if (!rule.TryGetProperty("os", out var os)) return true;
        if (os.TryGetProperty("name", out var n))
        {
            string name = n.GetString() ?? "";
            if (name != "windows" && (name == "osx" || name == "linux")) return false;
        }
        if (os.TryGetProperty("arch", out var arch))
        {
            string a = (arch.GetString() ?? "").ToLowerInvariant();
            if (a == "x86" && Environment.Is64BitProcess) return false;
            if (a == "x86_64" && !Environment.Is64BitProcess) return false;
        }
        return true;
    }

    private static bool IsNative(JsonElement lib)
    {
        string name = lib.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        if (name.Contains(":natives-", StringComparison.OrdinalIgnoreCase))
            return name.Contains("natives-windows", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static string ArtifactPath(JsonElement lib)
    {
        if (lib.TryGetProperty("downloads", out var d) && d.TryGetProperty("artifact", out var art)
            && art.TryGetProperty("path", out var p))
            return p.GetString();
        string name = lib.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var parts = name.Split(':');
        if (parts.Length < 3) return null;
        string group = parts[0].Replace('.', '/');
        string artifact = parts[1], ver = parts[2];
        string classifier = parts.Length > 3 ? "-" + parts[3] : "";
        return $"{group}/{artifact}/{ver}/{artifact}-{ver}{classifier}.jar";
    }

    // ---------------- 参数占位符 ----------------
    private static List<string> Expand(JsonElement arr, Dictionary<string, string> repl)
    {
        var list = new List<string>();
        if (arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                list.Add(Substitute(item.GetString() ?? "", repl));
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                if (item.TryGetProperty("rules", out _) && !RulesAllow(item)) continue;
                if (!item.TryGetProperty("value", out var v)) continue;
                if (v.ValueKind == JsonValueKind.String) list.Add(Substitute(v.GetString() ?? "", repl));
                else if (v.ValueKind == JsonValueKind.Array)
                    foreach (var s in v.EnumerateArray())
                        if (s.ValueKind == JsonValueKind.String) list.Add(Substitute(s.GetString() ?? "", repl));
            }
        }
        return list;
    }

    private static readonly System.Text.RegularExpressions.Regex PlaceholderRx =
        new(@"\$\{([^}]+)\}", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string Substitute(string input, Dictionary<string, string> repl) =>
        PlaceholderRx.Replace(input, m => repl.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    public static string OfflineUuid(string name)
    {
        using var md5 = MD5.Create();
        var hash = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        var sb = new StringBuilder();
        for (int i = 0; i < hash.Length; i++)
        {
            if (i == 4 || i == 6 || i == 8 || i == 10) sb.Append('-');
            sb.Append(hash[i].ToString("x2"));
        }
        return sb.ToString();
    }
}

