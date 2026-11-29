using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Hnmw.Core;

namespace Hnmw.Views;

public partial class AdvancedView : UserControl
{
    private readonly MainWindow _owner;
    private bool _loading;

    public AdvancedView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Reload();
    }

    private static string DefaultPresetText(int memoryMb) =>
        $"-Xmx{Math.Max(512, memoryMb)}M   -Xms{Math.Min(Math.Max(512, memoryMb), 1024)}M\n" +
        "-Dfile.encoding=UTF-8   -Dstdout.encoding=UTF-8   -Dstderr.encoding=UTF-8\n" +
        "-Dminecraft.launcher.brand=HelloNewMinecraftWorld   -Dminecraft.launcher.version=0.2.0\n" +
        "+ 版本 json 自带的 jvm 参数（natives 路径、-cp 等由启动器自动填）";

    public void Reload()
    {
        _loading = true;
        var c = AppState.Current.Config;
        RdoDefault.IsChecked = c.UseDefaultJvmArgs;
        RdoCustom.IsChecked = !c.UseDefaultJvmArgs;
        TxtCustomJvm.Text = string.IsNullOrWhiteSpace(c.CustomJvmArgs) ? "" : c.CustomJvmArgs;
        TxtCustomJvm.IsEnabled = !c.UseDefaultJvmArgs;
        TxtPreset.Text = DefaultPresetText(c.MemoryMb);
        TxtExtraJvm.Text = c.ExtraJvmArgs ?? "";
        TxtExtraGame.Text = c.ExtraGameArgs ?? "";
        TxtInfo.Text = "参数会原样传给 Java，写错会导致启动失败；不确定就点「恢复默认参数」。";
        _loading = false;
        UpdatePreviewSafe();
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (TxtCustomJvm == null) return;
        TxtCustomJvm.IsEnabled = RdoCustom.IsChecked == true;
        if (_loading) return;
        Preview_Click(sender, e);
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ApplyToConfig(save: false);
            string text = BuildPreview();
            TxtPreview.Text = text;
        }
        catch (Exception ex)
        {
            TxtPreview.Text = "预览失败：" + ex.Message;
        }
    }

    private void UpdatePreviewSafe()
    {
        try { TxtPreview.Text = BuildPreview(); }
        catch (Exception ex) { TxtPreview.Text = "预览失败：" + ex.Message; }
    }

    private string BuildPreview()
    {
        var st = AppState.Current;
        var version = st.Versions.FirstOrDefault(v => v.Id == st.Config.LastVersion) ?? st.Versions.FirstOrDefault();
        var java = st.PreferredJava;
        if (version == null) return "还没有任何版本：先去「下载版本」装一个。";
        if (java == null) return "没有可用 Java：先去「启动器设置」指定 javaw.exe。";

        var plan = new LaunchService(st.Config).Plan(version, java);
        string gameDir = GameDirResolver.Resolve(st.Config.GameDir, version);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("版本     : " + version.Id);
        sb.AppendLine("游戏目录 : " + gameDir + (gameDir != st.Config.GameDir ? "   (版本隔离)" : ""));
        sb.AppendLine("Java     : " + java.Path);
        sb.AppendLine("主类     : " + plan.MainClass);
        sb.AppendLine("参数总数 : " + plan.Args.Count);
        sb.AppendLine("--------------------------------------------------");
        foreach (var a in plan.Args)
            sb.AppendLine(a.Length > 180 ? a.Substring(0, 180) + " …" : a);
        return sb.ToString();
    }

    private void ApplyToConfig(bool save)
    {
        var c = AppState.Current.Config;
        c.UseDefaultJvmArgs = RdoDefault.IsChecked == true;
        c.CustomJvmArgs = TxtCustomJvm.Text.Trim();
        c.ExtraJvmArgs = TxtExtraJvm.Text.Trim();
        c.ExtraGameArgs = TxtExtraGame.Text.Trim();
        if (save) c.Save();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ApplyToConfig(save: true);
        TxtInfo.Text = "已保存。下次启动生效。";
        _owner.Status("高级参数已保存");
        Preview_Click(sender, e);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var c = AppState.Current.Config;
        c.UseDefaultJvmArgs = true;
        c.CustomJvmArgs = "";
        c.ExtraJvmArgs = "";
        c.ExtraGameArgs = "";
        c.Save();
        Reload();
        TxtInfo.Text = "已恢复默认参数预设。";
    }
}
