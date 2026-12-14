using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Быстрое превью по клику — как пробел в Проводнике, только рядом с полкой:
/// картинка, видео, текст, начало текстового файла или крупное превью оболочки.
/// </summary>
internal sealed class PeekWindow : OverlayWindow
{
    private readonly CardFrame _card = new(M.Radius, K.Paper);
    private MediaElement? _media;

    public Guid? Current { get; private set; }

    /// <summary>Где на экране сама карточка превью (без поля под тень), физические пиксели.</summary>
    public RectD CardFrame { get; private set; }

    public PeekWindow()
    {
        Title = "Ledge — превью";
        _card.Width = M.PeekW;
        _card.Height = M.PeekH;
        _card.Margin = new Thickness(M.Gutter);
        _card.HorizontalAlignment = HorizontalAlignment.Left;
        _card.VerticalAlignment = VerticalAlignment.Top;
        Content = new Grid { Children = { _card } };
    }

    public void Toggle(ShelfItem item, RectD card, ScreenInfo s)
    {
        if (IsVisible && Current == item.Id) Hide();
        else Show(item, card, s);
    }

    public void Show(ShelfItem item, RectD card, ScreenInfo s)
    {
        Current = item.Id;
        StopMedia();
        _card.Content = PeekContent.Build(item, s.Scale, m => _media = m);

        double k = s.Scale, g = Math.Round(M.Gutter * k);
        double w = Math.Round(M.PeekW * k), h = Math.Round(M.PeekH * k), gap = M.PeekGap * k;
        var vf = s.Work;
        var x = card.Right + gap;
        if (x + w > vf.Right) x = card.Left - gap - w;
        var y = card.CenterY - h / 2;
        y = Math.Min(Math.Max(y, vf.Top + gap), vf.Bottom - h - gap);
        CardFrame = new RectD(Math.Round(x), Math.Round(y), w, h);
        Wnd.Place(this, CardFrame.Inflate(g, g));
        ShowHere();
    }

    public new void Hide()
    {
        Current = null;
        StopMedia();
        _card.Content = null;
        base.Hide();
    }

    private void StopMedia()
    {
        if (_media == null) return;
        try { _media.Stop(); _media.Close(); } catch { }
        _media = null;
    }

}

/// <summary>Что показать в превью: одно и то же в окне рядом с полкой и поверх ленты.</summary>
internal static class PeekContent
{
    public static UIElement Build(ShelfItem item, double scale, Action<MediaElement>? media = null, double textSize = 12.5)
    {
        if (item.Text != null) return TextBody(item.Text, false, textSize);
        if (item.Path == null) return new Grid();

        try
        {
            if (item.IsImage && Thumbs.LoadImage(item.Path, (int)(M.PeekW * scale * 1.5)) is { } bmp)
            {
                var img = new Image { Source = bmp, Stretch = Stretch.Uniform, Margin = new Thickness(10) };
                if (bmp.PixelWidth <= M.PeekW && bmp.PixelHeight <= M.PeekH) img.Stretch = Stretch.None;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                return Checker(img);
            }
            if (item.IsVideo)
            {
                var m = new MediaElement
                {
                    Source = new Uri(item.Path),
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Close,
                    Stretch = Stretch.Uniform,
                    Volume = 0.6,
                };
                media?.Invoke(m);
                m.MediaEnded += (_, _) => { m.Position = TimeSpan.Zero; m.Play(); };
                m.Loaded += (_, _) => m.Play();
                return new Grid { Background = Brushes.Black, Children = { m } };
            }
            if (item.IsLink && item.LinkAddress is { } url) return LinkBody(url);
            if (!item.IsFolder && IsTextFile(item.Path) && ReadHead(item.Path) is { } text) return TextBody(text, true);
        }
        catch (Exception e)
        {
            Log.Write("peek: " + e.Message);
        }
        return FileBody(item, scale);
    }

    private static bool IsTextFile(string path) =>
        ShelfItem.TextExt.Contains(Path.GetExtension(path).TrimStart('.'));

    /// <summary>Начало текстового файла: превью ни к чему грузить мегабайты.</summary>
    private static string? ReadHead(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buf = new byte[64 * 1024];
            var n = fs.Read(buf, 0, buf.Length);
            if (Array.IndexOf(buf, (byte)0, 0, Math.Min(n, 4096)) >= 0 && !(n > 1 && (buf[0] == 0xFF || buf[0] == 0xFE)))
                return null;
            using var ms = new MemoryStream(buf, 0, n);
            using var r = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var s = r.ReadToEnd();
            if (fs.Length > n) s += "\n…";
            return s;
        }
        catch { return null; }
    }

    private static UIElement TextBody(string text, bool mono, double size = 12.5)
    {
        var t = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontSize = mono ? 12 : size,
            FontFamily = mono ? new FontFamily("Cascadia Mono, Consolas") : Theme.Font,
            Padding = new Thickness(14, 14, 14, 14),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            IsTabStop = false,
            Cursor = System.Windows.Input.Cursors.Arrow,
        };
        t.SetResourceReference(Control.ForegroundProperty, K.Text);
        return t;
    }

    private static UIElement LinkBody(string url)
    {
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(28, 0, 28, 0) };
        var glyph = Ui.Glyph(G.Link, 40, K.Accent);
        glyph.Margin = new Thickness(0, 0, 0, 16);
        s.Children.Add(glyph);
        var host = Ui.Text(Links.HostName(url), 17, K.Text, FontWeights.SemiBold, Theme.Display);
        host.HorizontalAlignment = HorizontalAlignment.Center;
        s.Children.Add(host);
        var addr = Ui.Text(url, 12, K.Text2);
        addr.TextWrapping = TextWrapping.Wrap;
        addr.TextTrimming = TextTrimming.CharacterEllipsis;
        addr.MaxHeight = 64;
        addr.TextAlignment = TextAlignment.Center;
        addr.Margin = new Thickness(0, 6, 0, 0);
        s.Children.Add(addr);
        return s;
    }

    private static UIElement FileBody(ShelfItem item, double scale)
    {
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
        var img = new Image { Width = 168, Height = 168, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 14) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        s.Children.Add(img);
        var name = new MiddleText(item.Name, 14, FontWeights.SemiBold) { HorizontalAlignment = HorizontalAlignment.Center };
        s.Children.Add(name);
        var sub = Ui.Text(item.Subtitle, 12, K.Text2);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        sub.Margin = new Thickness(0, 4, 0, 0);
        s.Children.Add(sub);
        if (item.Path != null)
        {
            var px = (int)Math.Ceiling(168 * Math.Max(1, scale));
            img.Source = Thumbs.Cached(item.Path, px);
            if (img.Source == null)
            {
                _ = Fill(img, item.Path, px);
            }
        }
        return s;
    }

    private static async System.Threading.Tasks.Task Fill(Image img, string path, int px)
    {
        var b = await Thumbs.Get(path, px);
        img.Source = b;
    }

    /// <summary>Картинку с прозрачностью видно лучше на шахматке.</summary>
    private static UIElement Checker(UIElement inner)
    {
        var tile = new DrawingBrush
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 16, 16),
            ViewportUnits = BrushMappingMode.Absolute,
            Drawing = new GeometryDrawing(
                new SolidColorBrush(Color.FromArgb(Theme.Dark ? (byte)0x14 : (byte)0x0B, 0x80, 0x80, 0x80)),
                null,
                new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 8, 8)), new RectangleGeometry(new Rect(8, 8, 8, 8)) } }),
        };
        tile.Freeze();
        return new Grid { Background = tile, Children = { inner } };
    }
}
