using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace Hnmw.Core;

/// <summary>EasyTier 组件内嵌在 exe 里（Resources/easytier.zip），首次使用时释放到用户目录，保证「单 exe」可分发。</summary>
public static class EasyTierBundle
{
    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HelloNewMinecraftWorld", "runtime", "easytier");

    public static string CorePath => Path.Combine(Dir, "easytier-core.exe");
    public static bool Ready => File.Exists(CorePath);

    public static string Ensure()
    {
        if (Ready) return Dir;

        var asm = Assembly.GetExecutingAssembly();
        string[] candidates =
        {
            "Hnmw.Resources.easytier.zip",
            "Hnmw.easytier.zip",
            asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("easytier.zip", StringComparison.OrdinalIgnoreCase))
        };

        Stream stream = null;
        foreach (var name in candidates)
        {
            if (string.IsNullOrEmpty(name)) continue;
            stream = asm.GetManifestResourceStream(name);
            if (stream != null) break;
        }
        if (stream == null) throw new FileNotFoundException("exe 内没有 easytier.zip 资源");

        Directory.CreateDirectory(Dir);
        using (stream)
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                string rel = entry.FullName;
                if (rel.StartsWith("easytier/", StringComparison.OrdinalIgnoreCase))
                    rel = rel.Substring("easytier/".Length);
                string target = Path.Combine(Dir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
            }
        }
        return Dir;
    }
}
