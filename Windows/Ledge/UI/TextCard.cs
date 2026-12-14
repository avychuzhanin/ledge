using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Ledge.UI;

/// <summary>
/// Карточка текста: настоящие первые строки на листке, а не абстрактный значок.
/// Векторная — одинаково чёткая в строке полки, в ленте и под курсором.
/// </summary>
internal static class TextCard
{
    private static readonly Dictionary<string, DrawingImage> Cache = new();
    private static readonly Brush Paper = Frozen(Color.FromRgb(0xFA, 0xF9, 0xF7));
    private static readonly Brush Ink = Frozen(Color.FromRgb(0x2E, 0x2E, 0x2E));
    private static readonly Pen Edge = FrozenPen(Color.FromArgb(0x24, 0, 0, 0));

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Color c)
    {
        var p = new Pen(Frozen(c), 1);
        p.Freeze();
        return p;
    }

    /// <summary>Листок 72×72 с текстом — для Image.Source.</summary>
    public static ImageSource Image(string text)
    {
        var key = text.Length > 260 ? text[..260] : text;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var g = new DrawingGroup();
        using (var dc = g.Open()) Draw(dc, text, new Rect(0, 0, 72, 72), 1);
        g.Freeze();
        var img = new DrawingImage(g);
        img.Freeze();
        if (Cache.Count > 400) Cache.Clear();
        Cache[key] = img;
        return img;
    }

    public static void Draw(DrawingContext dc, string text, Rect r, double pixelsPerDip)
    {
        var k = r.Width / 72.0;
        dc.DrawRoundedRectangle(Paper, Edge, new Rect(r.X + 0.5, r.Y + 0.5, r.Width - 1, r.Height - 1), 7 * k, 7 * k);
        var body = text.Trim();
        if (body.Length > 220) body = body[..220];
        var ft = new FormattedText(body, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Platform.Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            6.8 * k, Ink, Math.Max(1, pixelsPerDip))
        {
            MaxTextWidth = Math.Max(1, r.Width - 12 * k),
            MaxTextHeight = Math.Max(1, r.Height - 10 * k),
            Trimming = TextTrimming.None,
            LineHeight = 8.4 * k,
        };
        dc.PushClip(new RectangleGeometry(new Rect(r.X + 6 * k, r.Y + 5 * k, r.Width - 12 * k, r.Height - 10 * k)));
        dc.DrawText(ft, new Point(r.X + 6 * k, r.Y + 5 * k));
        dc.Pop();
    }
}
