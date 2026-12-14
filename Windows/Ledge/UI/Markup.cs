using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;

namespace Ledge.UI;

/// <summary>Чем рисуем поверх картинки.</summary>
internal enum MarkTool { Arrow, Box, Pen, Blur }

internal enum MarkColor { Red, Yellow, Green, Blue, White }

/// <summary>
/// Толщина считается от размера картинки, иначе на большом скриншоте
/// линия выходит волосяной, а на маленьком — как бревно.
/// </summary>
internal enum MarkWidth { Thin, Medium, Thick }

internal static class MarkExt
{
    public static string Title(this MarkTool t) => t switch
    {
        MarkTool.Arrow => "Стрелка",
        MarkTool.Box => "Рамка",
        MarkTool.Pen => "Карандаш",
        _ => "Замазать",
    };

    public static Color Color(this MarkColor c) => c switch
    {
        MarkColor.Red => Rgb(0.937, 0.267, 0.180),
        MarkColor.Yellow => Rgb(0.976, 0.741, 0.180),
        MarkColor.Green => Rgb(0.204, 0.780, 0.349),
        MarkColor.Blue => Rgb(0.184, 0.502, 1.000),
        _ => Colors.White,
    };

    private static Color Rgb(double r, double g, double b) =>
        System.Windows.Media.Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));

    public static double Factor(this MarkWidth w) => w switch { MarkWidth.Thin => 0.7, MarkWidth.Medium => 1.3, _ => 2.2 };

    public static double Dot(this MarkWidth w) => w switch { MarkWidth.Thin => 5, MarkWidth.Medium => 8, _ => 11 };

    public static double Points(this MarkWidth w, Size size) =>
        Math.Max(2, Math.Min(size.Width, size.Height) / 220) * w.Factor();
}

/// <summary>
/// Один штрих. Координаты — в пикселях самой картинки, чтобы при
/// сохранении ничего не поехало от масштаба окна.
/// </summary>
internal sealed class Stroke
{
    public MarkTool Tool { get; }
    public MarkColor Color { get; }
    public double Width { get; }
    public List<Point> Points { get; } = new();

    public Stroke(MarkTool tool, MarkColor color, double width, Point from)
    {
        Tool = tool;
        Color = color;
        Width = width;
        Points.Add(from);
        Points.Add(from);
    }

    public Rect Rect
    {
        get
        {
            var a = Points[0];
            var b = Points[^1];
            return new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        }
    }

    /// <summary>Заметен ли штрих вообще — совсем короткие не сохраняем.</summary>
    public bool Meaningful
    {
        get
        {
            if (Tool == MarkTool.Pen) return Points.Count > 2;
            var a = Points[0];
            var b = Points[^1];
            return Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) > Width;
        }
    }

    public Geometry Geometry()
    {
        var a = Points[0];
        var b = Points[^1];
        switch (Tool)
        {
            case MarkTool.Box:
            case MarkTool.Blur:
                return new RectangleGeometry(Rect);
            case MarkTool.Pen:
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(Points[0], false, false);
                    for (int i = 1; i < Points.Count; i++) c.LineTo(Points[i], true, true);
                }
                g.Freeze();
                return g;
            }
            default:
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(a, false, false);
                    c.LineTo(b, true, true);
                    var angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
                    var wing = Math.Max(Width * 3.4, 11);
                    const double spread = 0.42;
                    foreach (var side in new[] { -1.0, 1.0 })
                    {
                        var t = angle + Math.PI + spread * side;
                        c.BeginFigure(b, false, false);
                        c.LineTo(new Point(b.X + Math.Cos(t) * wing, b.Y + Math.Sin(t) * wing), true, true);
                    }
                }
                g.Freeze();
                return g;
            }
        }
    }

    public Pen Pen()
    {
        var brush = new SolidColorBrush(Color.Color());
        brush.Freeze();
        var cap = Tool == MarkTool.Box ? PenLineCap.Square : PenLineCap.Round;
        var p = new Pen(brush, Width) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
}

/// <summary>Состояние разметки одной картинки.</summary>
internal sealed class MarkupModel
{
    public ShelfItem Item { get; }
    public BitmapSource Base { get; }
    public BitmapSource? Pixels { get; }
    public Size Size { get; }

    public List<Stroke> Marks { get; } = new();
    public Stroke? Draft { get; private set; }
    public MarkTool Tool { get; set; } = MarkTool.Arrow;
    public MarkColor Color { get; set; } = MarkColor.Red;
    public MarkWidth Weight { get; set; } = MarkWidth.Medium;

    public event Action? Changed;

    private MarkupModel(ShelfItem item, BitmapSource bmp)
    {
        Item = item;
        Base = bmp;
        Size = new Size(bmp.PixelWidth, bmp.PixelHeight);
        Pixels = MarkupRender.Pixelated(bmp);
    }

    public static MarkupModel? Load(ShelfItem item)
    {
        if (item.Path == null || !File.Exists(item.Path)) return null;
        try
        {
            using var fs = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                                           BitmapCacheOption.OnLoad);
            BitmapSource frame = dec.Frames[0];
            if (frame.Format != PixelFormats.Pbgra32) frame = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
            // Пиксели как есть, без поправки на DPI файла: 1 пиксель картинки — 1 пиксель холста.
            var stride = frame.PixelWidth * 4;
            var buf = new byte[stride * frame.PixelHeight];
            frame.CopyPixels(buf, stride, 0);
            var bmp = BitmapSource.Create(frame.PixelWidth, frame.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, buf, stride);
            bmp.Freeze();
            return new MarkupModel(item, bmp);
        }
        catch (Exception e)
        {
            Platform.Log.Write("markup load: " + e.Message);
            return null;
        }
    }

    public double StrokeWidth => Weight.Points(Size);
    public bool CanUndo => Marks.Count > 0;

    public void Undo()
    {
        if (Marks.Count == 0) return;
        Marks.RemoveAt(Marks.Count - 1);
        Changed?.Invoke();
    }

    public void Begin(Point p)
    {
        Draft = new Stroke(Tool, Color, StrokeWidth, Clamp(p));
        Changed?.Invoke();
    }

    public void Extend(Point p)
    {
        if (Draft is not { } d) return;
        var q = Clamp(p);
        if (d.Tool == MarkTool.Pen)
        {
            var last = d.Points[^1];
            if (Math.Sqrt((q.X - last.X) * (q.X - last.X) + (q.Y - last.Y) * (q.Y - last.Y)) < StrokeWidth * 0.4) return;
            d.Points.Add(q);
        }
        else d.Points[1] = q;
        Changed?.Invoke();
    }

    public void Finish()
    {
        if (Draft is { Meaningful: true } d) Marks.Add(d);
        Draft = null;
        Changed?.Invoke();
    }

    private Point Clamp(Point p) =>
        new(Math.Clamp(p.X, 0, Size.Width), Math.Clamp(p.Y, 0, Size.Height));

    public BitmapSource Composed() => MarkupRender.Compose(Base, Pixels, Marks);
}

/// <summary>Сборка картинки со штрихами — и для показа, и для сохранения.</summary>
internal static class MarkupRender
{
    /// <summary>
    /// Крупные квадраты вместо содержимого: замазка должна быть необратимой,
    /// поэтому не размытие, а честная потеря пикселей.
    /// </summary>
    public static BitmapSource? Pixelated(BitmapSource src)
    {
        try
        {
            int w = src.PixelWidth, h = src.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            src.CopyPixels(px, stride, 0);
            int block = Math.Max(6, Math.Min(w, h) / 55);
            var outp = new byte[px.Length];
            for (int by = 0; by < h; by += block)
            {
                int bh = Math.Min(block, h - by);
                for (int bx = 0; bx < w; bx += block)
                {
                    int bw = Math.Min(block, w - bx);
                    long b = 0, g = 0, r = 0, a = 0;
                    for (int y = by; y < by + bh; y++)
                    {
                        int row = y * stride + bx * 4;
                        for (int x = 0; x < bw; x++)
                        {
                            int i = row + x * 4;
                            b += px[i]; g += px[i + 1]; r += px[i + 2]; a += px[i + 3];
                        }
                    }
                    int n = bw * bh;
                    byte cb = (byte)(b / n), cg = (byte)(g / n), cr = (byte)(r / n), ca = (byte)(a / n);
                    for (int y = by; y < by + bh; y++)
                    {
                        int row = y * stride + bx * 4;
                        for (int x = 0; x < bw; x++)
                        {
                            int i = row + x * 4;
                            outp[i] = cb; outp[i + 1] = cg; outp[i + 2] = cr; outp[i + 3] = ca;
                        }
                    }
                }
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, outp, stride);
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public static void Draw(DrawingContext dc, BitmapSource? pixels, Size size, IEnumerable<Stroke> marks)
    {
        var full = new Rect(0, 0, size.Width, size.Height);
        foreach (var m in marks)
        {
            if (m.Tool == MarkTool.Blur)
            {
                if (pixels == null) continue;
                dc.PushClip(new RectangleGeometry(m.Rect));
                dc.DrawImage(pixels, full);
                dc.Pop();
                continue;
            }
            dc.DrawGeometry(null, m.Pen(), m.Geometry());
        }
    }

    public static BitmapSource Compose(BitmapSource base_, BitmapSource? pixels, IEnumerable<Stroke> marks)
    {
        int w = base_.PixelWidth, h = base_.PixelHeight;
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.NearestNeighbor);
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(base_, new Rect(0, 0, w, h));
            Draw(dc, pixels, new Size(w, h), marks);
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public static byte[] Png(BitmapSource bmp) => Encode(new PngBitmapEncoder(), bmp);

    /// <summary>Сохраняем в том же формате, что был у файла; чего WPF писать не умеет — в PNG.</summary>
    public static byte[] ForFile(string path, BitmapSource bmp)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" or ".jfif" => Encode(new JpegBitmapEncoder { QualityLevel = 92 }, Opaque(bmp)),
            ".bmp" => Encode(new BmpBitmapEncoder(), Opaque(bmp)),
            ".tif" or ".tiff" => Encode(new TiffBitmapEncoder(), bmp),
            ".gif" => Encode(new GifBitmapEncoder(), bmp),
            _ => Png(bmp),
        };
    }

    private static BitmapSource Opaque(BitmapSource bmp)
    {
        var c = new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);
        c.Freeze();
        return c;
    }

    private static byte[] Encode(BitmapEncoder enc, BitmapSource bmp)
    {
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
