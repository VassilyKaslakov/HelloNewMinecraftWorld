using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Hnmw.Core;

public sealed class EasyTierSession
{
    public Process Process { get; set; }
    public string Room { get; set; } = "";
    public string VirtualIp { get; set; } = "";
    public bool Running => Process != null && !Process.HasExited;
}

/// <summary>EasyTier 组网：不开公网服务器也能和朋友联机（和 PCL 联机同一套底层）。</summary>
public static class EasyTierService
{
    public static string BaseDir
    {
        get
        {
            try { return EasyTierBundle.Ensure(); }
            catch { return Path.Combine(AppContext.BaseDirectory, "Assets", "easytier"); }
        }
    }
    public static string CorePath => Path.Combine(BaseDir, "easytier-core.exe");
    public static string CliPath => Path.Combine(BaseDir, "easytier-cli.exe");
    public static bool Available => File.Exists(CorePath) || EasyTierBundle.Ready;

    private static readonly Regex IpRegex = new(@"\b(10\.\d{1,3}\.\d{1,3}\.\d{1,3}|172\.(1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3})\b");

    public static EasyTierSession Start(string room, string password, Action<string> log)
    {
        if (!Available) throw new FileNotFoundException("找不到 easytier-core.exe", CorePath);

        var psi = new ProcessStartInfo(CorePath)
        {
            WorkingDirectory = BaseDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("--network-name");
        psi.ArgumentList.Add("hnmw-" + room);
        psi.ArgumentList.Add("--network-secret");
        psi.ArgumentList.Add(password);
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add("tcp://public.easytier.cn:11010");

        var session = new EasyTierSession { Room = room };
        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        void Push(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            log?.Invoke(line);
            var m = IpRegex.Match(line);
            if (m.Success && string.IsNullOrEmpty(session.VirtualIp)) session.VirtualIp = m.Value;
        }
        proc.OutputDataReceived += (_, e) => Push(e.Data);
        proc.ErrorDataReceived += (_, e) => Push(e.Data);
        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        session.Process = proc;
        return session;
    }

    public static EasyTierSession AttachExisting(Process proc, string room) => new() { Process = proc, Room = room };

    public static void Stop(EasyTierSession session)
    {
        try
        {
            if (session?.Process != null && !session.Process.HasExited)
                session.Process.Kill(true);
        }
        catch { }
    }

    /// <summary>用 cli 读当前节点的虚拟 IP（拿不到就返回空）。</summary>
    public static string QueryVirtualIp(int timeoutMs = 4000)
    {
        if (!File.Exists(CliPath)) return "";
        try
        {
            var psi = new ProcessStartInfo(CliPath, "-o json node")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = BaseDir
            };
            using var p = Process.Start(psi);
            string text = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(timeoutMs);
            var m = IpRegex.Match(text);
            return m.Success ? m.Value : "";
        }
        catch { return ""; }
    }
}
