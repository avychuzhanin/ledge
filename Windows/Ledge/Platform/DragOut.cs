using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Ledge.UI;
using Forms = System.Windows.Forms;

namespace Ledge.Platform;

/// <summary>
/// Вытащить вещи с полки настоящим системным перетаскиванием: файл уезжает
/// файлом, текст — текстом, ссылка — и адресом, и ярлыком. Под курсором —
/// превью вещи, как у Проводника.
/// </summary>
internal static class DragOut
{
    /// <summary>Что тащат прямо сейчас изнутри Ledge (чтобы не принять своё же как новое).</summary>
    public static IReadOnlyList<Guid>? Current { get; private set; }

    public static bool IsInternal => Current != null;

    /// <summary>Вещь бросили на саму Ledge (на корешок стопки) — это не «утащили наружу».</summary>
    public static bool DroppedInside { get; set; }

    private static Forms.Control? _host;

    /// <summary>
    /// Перетащить. Возвращает: удалось ли, уехал ли файл насовсем (перенос)
    /// и не бросили ли вещь на саму Ledge.
    /// </summary>
    public static (bool done, bool moved) Run(IReadOnlyList<ShelfItem> items, double scale)
    {
        if (items.Count == 0) return (false, false);
        DroppedInside = false;
        static bool Here(string p) => File.Exists(p) || Directory.Exists(p);
        var present = items.Where(i => i.Path != null && Here(i.Path)).Select(i => i.Path!).ToList();
        var data = Pack(items);
        var image = DragImage.Make(items, scale);
        Current = items.Select(i => i.Id).ToList();
        Forms.DragDropEffects result = Forms.DragDropEffects.None;
        try
        {
            _host ??= new Forms.Control();
            var allowed = Forms.DragDropEffects.Copy | Forms.DragDropEffects.Move | Forms.DragDropEffects.Link;
            result = image != null
                ? _host.DoDragDrop(data, allowed, image, new System.Drawing.Point(image.Width / 2, image.Height / 2), false)
                : _host.DoDragDrop(data, allowed);
        }
        catch (Exception e)
        {
            Log.Write("drag: " + e.Message);
        }
        finally
        {
            Current = null;
            image?.Dispose();
        }

        // Проводник при переносе в пределах диска часто отвечает «ничего не было»,
        // а файл уже уехал. Поэтому сверяемся с диском.
        bool performedMove = data.GetData("Performed DropEffect") is MemoryStream ms
                             && ms.Length >= 4 && BitConverter.ToInt32(ms.ToArray(), 0) == 2;
        bool gone = present.Any(p => !Here(p));
        bool moved = result.HasFlag(Forms.DragDropEffects.Move) || performedMove || gone;
        bool done = result != Forms.DragDropEffects.None || moved;
        if (DroppedInside) return (false, false);
        return (done, moved);
    }

    private static Forms.DataObject Pack(IReadOnlyList<ShelfItem> items)
    {
        var d = new Forms.DataObject();
        var files = new StringCollection();
        foreach (var i in items.Where(i => i.Path != null)) files.Add(i.Path!);
        if (files.Count > 0)
        {
            d.SetFileDropList(files);
            // Полка — то, что носишь с собой: по умолчанию копируем, а Shift — перенос.
            d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1)));
        }
        var texts = items.Select(i => i.Text ?? i.LinkAddress).Where(t => !string.IsNullOrEmpty(t)).ToList();
        if (texts.Count > 0) d.SetText(string.Join(Environment.NewLine, texts), Forms.TextDataFormat.UnicodeText);
        if (items.FirstOrDefault(i => i.IsLink)?.LinkAddress is { } url)
            d.SetData("UniformResourceLocatorW", new MemoryStream(Encoding.Unicode.GetBytes(url + "\0")));
        return d;
    }
}

/// <summary>Картинка под курсором при перетаскивании: стопка превью.</summary>
internal static class DragImage
{
    public static System.Drawing.Bitmap? Make(IReadOnlyList<ShelfItem> items, double scale)
    {
        try
        {
            const double side = 64, step = 7;
            var shown = items.Take(3).ToList();
            double total = side + step * (shown.Count - 1);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                for (int i = shown.Count - 1; i >= 0; i--)
                {
                    var r = new Rect(i * step, i * step, side, side);
                    var clip = new RectangleGeometry(r, 7, 7);
                    dc.PushClip(clip);
                    Draw(dc, shown[i], r, scale);
                    dc.Pop();
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), 1), clip);
                }
            }
            int px = (int)Math.Ceiling(total * scale);
            var rtb = new RenderTargetBitmap(px, px, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            enc.Save(ms);
            ms.Position = 0;
            using var tmp = new System.Drawing.Bitmap(ms);
            return new System.Drawing.Bitmap(tmp);
        }
        catch (Exception e)
        {
            Log.Write("drag image: " + e.Message);
            return null;
        }
    }

    private static void Draw(DrawingContext dc, ShelfItem item, Rect r, double scale)
    {
        if (item.Text != null)
        {
            TextCard.Draw(dc, item.Text, r, scale);
            return;
        }
        var px = (int)Math.Round(M.Thumb * scale);
        var img = item.Path == null ? null
            : Thumbs.Cached(item.Path, px) ?? Thumbs.Cached(item.Path, px, iconOnly: true);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(235, 250, 250, 250)), null, r);
        if (img == null) return;
        double k = Math.Min(r.Width / img.Width, r.Height / img.Height);
        double w = img.Width * k, h = img.Height * k;
        dc.DrawImage(img, new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h));
    }
}
