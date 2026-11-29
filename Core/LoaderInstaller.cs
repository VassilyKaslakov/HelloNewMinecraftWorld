using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Hnmw.Core;

public enum LoaderKind { Forge, Fabric, NeoForge }

public sealed class InstallerRunResult
{
    public bool Ok { get; set; }
    public int ExitCode { get; set; }
    public List<string> Tail { get; } = new();
    public string Message { get; set; } = "";
}

/// <summary>加载器安装：下载官方安装器 jar，再用 Java 执行（与 PCL 的做法一致）。</summary>
public static class LoaderInstaller
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HelloNewMinecraftWorld", "cache");

    // ---------- 地址解析 ----------
    public static string ForgeInstallerUrl(string mcVersion, string forgeVersion) =>
        $"https://maven.minecraftforge.net/net/minecraftforge/forge/{mcVersion}-{forgeVersion}/forge-{mcVersion}-{forgeVersion}-installer.jar";

    public static string NeoForgeInstallerUrl(string neoVersion) =>
        $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{neoVersion}/neoforge-{neoVersion}-installer.jar";

    public static string FabricInstallerUrl(string installerVersion) =>
        $"https://maven.fabricmc.net/net/fabricmc/fabric-installer/{installerVersion}/fabric-installer-{installerVersion}.jar";

    /// <summary>Forge 官方推荐的加载器版本（promotions_slim.json）。</summary>
    public static async Task<string> RecommendedForgeAsync(string mcVersion, CancellationToken ct)
    {
        string url = "https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json";
        string text = await Http.GetStringAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("promos", out var promos))
        {
            foreach (var key in new[] { mcVersion + "-recommended", mcVersion + "-latest" })
                if (promos.TryGetProperty(key, out var v)) return v.GetString();
        }
        return null;
    }

    /// <summary>Fabric 最新 loader 版本 + 安装器版本。</summary>
    public static async Task<(string loader, string installer)> LatestFabricAsync(string mcVersion, CancellationToken ct)
    {
        string loaderText = await Http.GetStringAsync($"https://meta.fabricmc.net/v2/versions/loader/{mcVersion}", ct).ConfigureAwait(false);
        string installerText = await Http.GetStringAsync("https://meta.fabricmc.net/v2/versions/installer", ct).ConfigureAwait(false);
        string loader = null, installer = null;
        using (var d1 = JsonDocument.Parse(loaderText))
            if (d1.RootElement.GetArrayLength() > 0)
                loader = d1.RootElement[0].GetProperty("loader").GetProperty("version").GetString();
        using (var d2 = JsonDocument.Parse(installerText))
            if (d2.RootElement.GetArrayLength() > 0)
                installer = d2.RootElement[0].GetProperty("version").GetString();
        return (loader, installer);
    }

    // ---------- 下载 ----------
    public static async Task<string> DownloadInstallerAsync(string url, string fileName, IProgress<string> log, CancellationToken ct)
    {
        Directory.CreateDirectory(CacheDir);
        string path = Path.Combine(CacheDir, fileName);
        if (File.Exists(path) && new FileInfo(path).Length > 1024)
        {
            log?.Report("复用已下载的安装器：" + fileName);
            return path;
        }
        log?.Report("下载安装器：" + url);
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
        log?.Report($"下载完成：{new FileInfo(path).Length / 1024 / 1024} MB");
        return path;
    }

    // ---------- 执行 ----------
    public static async Task<InstallerRunResult> RunAsync(
        JavaInfo java, string jarPath, IEnumerable<string> args, string workingDir,
        IProgress<string> log, CancellationToken ct, int timeoutMinutes = 10)
    {
        var result = new InstallerRunResult();
        var psi = new ProcessStartInfo(java.Path)
        {
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("-jar");
        psi.ArgumentList.Add(jarPath);
        foreach (var a in args) psi.ArgumentList.Add(a);

        var proc = new Process { StartInfo = psi };
        var gate = new object();
        void Push(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            lock (gate)
            {
                result.Tail.Add(line);
                if (result.Tail.Count > 200) result.Tail.RemoveAt(0);
            }
            log?.Report(line);
        }
        proc.OutputDataReceived += (_, e) => Push(e.Data);
        proc.ErrorDataReceived += (_, e) => Push(e.Data);

        log?.Report($"执行：{java.Path} -jar {Path.GetFileName(jarPath)} {string.Join(' ', args)}");
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(timeoutMinutes));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await proc.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
            result.Ok = false;
            result.Message = timeout.IsCancellationRequested ? "安装器超时" : "安装已取消";
            return result;
        }

        result.ExitCode = proc.ExitCode;
        result.Ok = proc.ExitCode == 0;
        result.Message = result.Ok ? "安装器执行成功" : $"安装器退出码 {proc.ExitCode}";
        return result;
    }

    // ---------- 组合流程 ----------
    public static async Task<InstallerRunResult> InstallForgeAsync(
        string gameDir, string mcVersion, string forgeVersion, JavaInfo java,
        IProgress<string> log, CancellationToken ct)
    {
        string url = ForgeInstallerUrl(mcVersion, forgeVersion);
        string jar = await DownloadInstallerAsync(url, $"forge-{mcVersion}-{forgeVersion}-installer.jar", log, ct).ConfigureAwait(false);
        return await RunAsync(java, jar, new[] { "--installClient", gameDir }, gameDir, log, ct).ConfigureAwait(false);
    }

    public static async Task<InstallerRunResult> InstallFabricAsync(
        string gameDir, string mcVersion, string loaderVersion, JavaInfo java,
        IProgress<string> log, CancellationToken ct)
    {
        string installerVer = (await LatestFabricAsync(mcVersion, ct).ConfigureAwait(false)).installer;
        if (string.IsNullOrEmpty(installerVer)) throw new InvalidOperationException("拿不到 Fabric 安装器版本");
        string jar = await DownloadInstallerAsync(FabricInstallerUrl(installerVer), $"fabric-installer-{installerVer}.jar", log, ct).ConfigureAwait(false);
        return await RunAsync(java, jar,
            new[] { "client", "-dir", gameDir, "-mcversion", mcVersion, "-loader", loaderVersion, "-noprofile" },
            gameDir, log, ct).ConfigureAwait(false);
    }

    public static async Task<InstallerRunResult> InstallNeoForgeAsync(
        string gameDir, string neoVersion, JavaInfo java,
        IProgress<string> log, CancellationToken ct)
    {
        string jar = await DownloadInstallerAsync(NeoForgeInstallerUrl(neoVersion), $"neoforge-{neoVersion}-installer.jar", log, ct).ConfigureAwait(false);
        return await RunAsync(java, jar, new[] { "--installClient", gameDir }, gameDir, log, ct).ConfigureAwait(false);
    }
}
