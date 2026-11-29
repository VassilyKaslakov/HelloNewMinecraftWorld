using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hnmw.Core;

namespace Hnmw.Ui;

/// <summary>主题色 / 背景图运行时可改：整块替换 Brush，配合 XAML 里的 DynamicResource 立即生效。</summary>
public static class ThemeRuntime
{
    public static void Apply(AppConfig cfg)
    {
        var res = Application.Current?.Resources;
        if (res == null) return;

        Set(res, "C.Accent", cfg.AccentHex, 0x34, 0xE0, 0xA1);
        Set(res, "C.Accent2", cfg.Accent2Hex, 0x3F, 0xA9, 0xFF);
        Set(res, "C.Panel", cfg.PanelHex, 0x12, 0x1A, 0x20);
        Set(res, "C.Card", cfg.CardHex, 0x17, 0x22, 0x2A);
        Set(res, "C.Bg", cfg.BgHex, 0x0B, 0x10, 0x13);
        Set(res, "C.Line", cfg.LineHex, 0x22, 0x30, 0x3A);
        Set(res, "C.Text", cfg.TextHex, 0xE6, 0xF1, 0xF4);
        Set(res, "C.Sub", cfg.SubHex, 0x8F, 0xA3, 0xAD);
        Set(res, "C.Input", cfg.InputHex, 0x0E, 0x16, 0x1B);
        Set(res, "C.Hover", cfg.HoverHex, 0x17, 0x22, 0x2A);
        Set(res, "C.LogText", cfg.LogTextHex, 0xA9, 0xBE, 0xC7);
    }

    private static void Set(ResourceDictionary res, string key, string hex, byte r, byte g, byte b)
    {
        var color = Parse(hex, Color.FromRgb(r, g, b));
        res[key] = color;

        // 同时整块替换画笔：DynamicResource 会立刻拿到新画笔，
        // 避免"调色板换了但画笔被冻结、界面没变"的问题。
        string brushKey = "B." + key.Substring(2);
        res[brushKey] = new SolidColorBrush(color);
    }

    public static void ApplyBackground(Border layer, ImageBrush brush, AppConfig cfg)
    {
        if (layer == null || brush == null) return;
        try
        {
            if (!string.IsNullOrWhiteSpace(cfg.BackgroundImage) && File.Exists(cfg.BackgroundImage))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(cfg.BackgroundImage, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                brush.ImageSource = bmp;
                layer.Opacity = Math.Clamp(cfg.BackgroundOpacity, 0, 100) / 100.0;
            }
            else
            {
                // 没选自定义背景时用内置的像素风「经典 MC」壁纸；把不透明度拉到 0 即可隐藏
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri("pack://application:,,,/Assets/classic-wallpaper.png", UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                brush.ImageSource = bmp;
                layer.Opacity = Math.Clamp(cfg.BackgroundOpacity, 0, 100) / 100.0;
            }
        }
        catch
        {
            brush.ImageSource = null;
            layer.Opacity = 0;
        }
    }

    public static Color Parse(string hex, Color fallback)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            hex = hex.Trim();
            if (!hex.StartsWith("#")) hex = "#" + hex;
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch { return fallback; }
    }

    public static string ToHex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
}
