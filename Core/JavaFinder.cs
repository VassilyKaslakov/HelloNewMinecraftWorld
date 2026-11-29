using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Hnmw.Core;

public sealed class JavaInfo
{
    public string Path { get; init; } = "";
    public int Major { get; init; }
    public string Raw { get; init; } = "";
    public string Display => $"Java {Major}   {Path}";
    public string Short => $"Java {Major}";
}

public static class JavaFinder
{
    public static List<JavaInfo> FindAll()
    {
        var roots = new List<string>();
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        roots.AddRange(new[]
        {
            System.IO.Path.Combine(pf, "Java"),
            System.IO.Path.Combine(pf, "Eclipse Adoptium"),
            System.IO.Path.Combine(pf, "Microsoft"),
            System.IO.Path.Combine(pf, "Zulu"),
            System.IO.Path.Combine(pf, "BellSoft"),
            System.IO.Path.Combine(la, "Programs", "Eclipse Adoptium"),
            System.IO.Path.Combine(roaming, ".minecraft", "runtime"),
            System.IO.Path.Combine(docs, "PCL 正式版 2.13.0.1", ".minecraft", "runtime"),
            System.IO.Path.Combine(docs, "PCL 正式版 2.10.8", ".minecraft", "runtime"),
        });

        var found = new List<JavaInfo>();
        foreach (var root in roots.Distinct())
        {
            if (!Directory.Exists(root)) continue;
            List<string> exes;
            try { exes = Directory.GetFiles(root, "java.exe", SearchOption.AllDirectories).Take(60).ToList(); }
            catch { continue; }
            foreach (var exe in exes)
            {
                var info = Probe(exe);
                if (info != null && found.All(f => !string.Equals(f.Path, info.Path, StringComparison.OrdinalIgnoreCase)))
                    found.Add(info);
            }
        }
        return found.OrderByDescending(j => j.Major).ToList();
    }

    private static JavaInfo Probe(string javaExe)
    {
        try
        {
            var psi = new ProcessStartInfo(javaExe, "-version")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return null;
            string text = p.StandardError.ReadToEnd() + p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            var m = Regex.Match(text, "version \"(\\d+)(?:\\.(\\d+))?");
            if (!m.Success) return null;
            int major = int.Parse(m.Groups[1].Value);
            if (major == 1 && m.Groups[2].Success) major = int.Parse(m.Groups[2].Value);

            // 启动用 javaw，避免弹出控制台
            string javaw = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(javaExe)!, "javaw.exe");
            return new JavaInfo { Path = File.Exists(javaw) ? javaw : javaExe, Major = major, Raw = m.Value };
        }
        catch { return null; }
    }
}
