using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Ledge.Platform;

/// <summary>Ключи кистей темы. Всё оформление берёт цвета отсюда и перекрашивается само.</summary>
internal static class K
{
    public const string Card = "L.Card";
    public const string CardBorder = "L.CardBorder";
    public const string Text = "L.Text";
    public const string Text2 = "L.Text2";
    public const string Text3 = "L.Text3";
    public const string RowOn = "L.RowOn";
    public const string RowPress = "L.RowPress";
    public const string Hairline = "L.Hairline";
    public const string Accent = "L.Accent";
    public const string AccentSoft = "L.AccentSoft";
    public const string AccentTint = "L.AccentTint";
    public const string OnAccent = "L.OnAccent";
    public const string Link = "L.Link";
    public const string Paper = "L.Paper";
    public const string Overlay = "L.Overlay";
    public const string MenuBg = "L.MenuBg";
    public const string MenuBorder = "L.MenuBorder";
    public const string MenuHover = "L.MenuHover";
    public const string Field = "L.Field";
    public const string FieldBorder = "L.FieldBorder";
    public const string Tile = "L.Tile";
    public const string TileHot = "L.TileHot";
    public const string TilePicked = "L.TilePicked";
    public const string Canvas = "L.Canvas";
    public const string Grabber = "L.Grabber";
    public const string GrabOn = "L.GrabOn";
    public const string PaperCard = "L.PaperCard";
    public const string PaperInk = "L.PaperInk";
}

/// <summary>
/// Оформление в духе Windows 11: светлая и тёмная тема как у системы,
/// системный акцентный цвет. Сменил тему в параметрах — полка перекрасилась.
/// </summary>
internal static class Theme
{
    public static bool Dark { get; private set; }
    public static bool TaskbarDark { get; private set; }
    public static Color Accent { get; private set; } = Color.FromRgb(0x00, 0x67, 0xC0);

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static event Action? Changed;

    public static void Start()
    {
        Read();
        Apply();
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color
                or UserPreferenceCategory.VisualStyle)) return;
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var was = (Dark, TaskbarDark, Accent);
                Read();
                if (was == (Dark, TaskbarDark, Accent)) return;
                Apply();
                Changed?.Invoke();
            });
        };
    }

    private static void Read()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            Dark = k?.GetValue("AppsUseLightTheme") is int a && a == 0;
            TaskbarDark = k?.GetValue("SystemUsesLightTheme") is not int s || s == 0;
        }
        catch { Dark = false; TaskbarDark = true; }

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (k?.GetValue("AccentColor") is int abgr)
            {
                var v = unchecked((uint)abgr);
                Accent = Color.FromRgb((byte)(v & 0xFF), (byte)(v >> 8 & 0xFF), (byte)(v >> 16 & 0xFF));
            }
            else
            {
                var c = SystemParameters.WindowGlassColor;
                if (c.A > 0) Accent = Color.FromRgb(c.R, c.G, c.B);
            }
        }
        catch { }
    }

    private static Color A(uint argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)Math.Round(a * 255), c.R, c.G, c.B);

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>На акценте пишем белым или чёрным — что читается.</summary>
    private static Color OnAccentColor(Color c)
    {
        var lum = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
        return lum > 160 ? Colors.Black : Colors.White;
    }

    /// <summary>Акцент для тёмной темы светлее — иначе тёмно-синий тонет в фоне.</summary>
    public static Color AccentForTheme => Dark ? Mix(Accent, Colors.White, 0.35) : Accent;

    private static void Apply()
    {
        var r = Application.Current.Resources;
        void Set(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }

        var accent = AccentForTheme;
        if (Dark)
        {
            Set(K.Card, A(0xFA2B2B2B));
            Set(K.CardBorder, A(0x33FFFFFF));
            Set(K.Text, A(0xFFFFFFFF));
            Set(K.Text2, A(0xC5FFFFFF));
            Set(K.Text3, A(0x87FFFFFF));
            Set(K.RowOn, A(0x12FFFFFF));
            Set(K.RowPress, A(0x0BFFFFFF));
            Set(K.Hairline, A(0x17FFFFFF));
            Set(K.Paper, A(0xFF202020));
            Set(K.Overlay, A(0x80000000));
            Set(K.MenuBg, A(0xFF2C2C2C));
            Set(K.MenuBorder, A(0x40000000));
            Set(K.MenuHover, A(0x14FFFFFF));
            Set(K.Field, A(0x0FFFFFFF));
            Set(K.FieldBorder, A(0x14FFFFFF));
            Set(K.Tile, A(0x0DFFFFFF));
            Set(K.TileHot, A(0x17FFFFFF));
            Set(K.TilePicked, A(0x21FFFFFF));
            Set(K.Canvas, A(0xFF1C1C1C));
            Set(K.Grabber, A(0x5CFFFFFF));
            Set(K.GrabOn, A(0xA6FFFFFF));
            Set(K.PaperCard, A(0xFF3A3A3A));
            Set(K.PaperInk, A(0xD9FFFFFF));
        }
        else
        {
            Set(K.Card, A(0xFAF9F9F9));
            Set(K.CardBorder, A(0x1A000000));
            Set(K.Text, A(0xE4000000));
            Set(K.Text2, A(0x9E000000));
            Set(K.Text3, A(0x72000000));
            Set(K.RowOn, A(0x0D000000));
            Set(K.RowPress, A(0x08000000));
            Set(K.Hairline, A(0x14000000));
            Set(K.Paper, A(0xFFFFFFFF));
            Set(K.Overlay, A(0x52000000));
            Set(K.MenuBg, A(0xFFF9F9F9));
            Set(K.MenuBorder, A(0x24000000));
            Set(K.MenuHover, A(0x0F000000));
            Set(K.Field, A(0xB3FFFFFF));
            Set(K.FieldBorder, A(0x17000000));
            Set(K.Tile, A(0x0A000000));
            Set(K.TileHot, A(0x12000000));
            Set(K.TilePicked, A(0x1C000000));
            Set(K.Canvas, A(0xFFE8E8E8));
            Set(K.Grabber, A(0x5C000000));
            Set(K.GrabOn, A(0xA6000000));
            Set(K.PaperCard, A(0xFFFAF9F7));
            Set(K.PaperInk, A(0xFF2E2E2E));
        }
        Set(K.Accent, accent);
        Set(K.AccentSoft, WithAlpha(accent, Dark ? 0.28 : 0.18));
        Set(K.AccentTint, WithAlpha(accent, 0.12));
        Set(K.OnAccent, OnAccentColor(accent));
        Set(K.Link, accent);
    }

    /// <summary>Тень карточки: широкая рассеянная — как у всплывающих окон Windows.</summary>
    public static System.Windows.Media.Effects.DropShadowEffect CardShadow() => new()
    {
        BlurRadius = 30,
        ShadowDepth = 8,
        Direction = 270,
        Color = Colors.Black,
        Opacity = Dark ? 0.55 : 0.2,
        RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance,
    };
}
