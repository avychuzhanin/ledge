using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Native;

namespace Ledge.Platform;

/// <summary>
/// Настоящие превью файлов — те же, что рисует Проводник, с откатом на значок.
/// Оболочку зовём из отдельного потока: видео и PDF думают заметное время,
/// а полка не должна при этом замирать.
/// </summary>
internal static class Thumbs
{
    private static readonly BlockingCollection<Action> Queue = new();
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Lock = new();

    static Thumbs()
    {
        var t = new Thread(() =>
        {
            foreach (var job in Queue.GetConsumingEnumerable())
            {
                try { job(); } catch (Exception e) { Log.Write("thumbs: " + e.Message); }
            }
        })
        {
            IsBackground = true,
            Name = "Ledge thumbnails",
        };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    private static string Key(string path, int px, bool icon) => $"{path}|{px}|{(icon ? 1 : 0)}";

    public static BitmapSource? Cached(string path, int px, bool iconOnly = false)
    {
        lock (Lock) return Cache.TryGetValue(Key(path, px, iconOnly), out var b) ? b : null;
    }

    /// <summary>Файл изменился — превью надо построить заново.</summary>
    public static void Forget(string path)
    {
        lock (Lock)
        {
            var doomed = new List<string>();
            foreach (var k in Cache.Keys)
                if (k.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase)) doomed.Add(k);
            foreach (var k in doomed) Cache.Remove(k);
        }
    }

    /// <summary>Превью размером px×px физических пикселей.</summary>
    public static Task<BitmapSource?> Get(string path, int px, bool iconOnly = false)
    {
        if (Cached(path, px, iconOnly) is { } hit) return Task.FromResult<BitmapSource?>(hit);
        var tcs = new TaskCompletionSource<BitmapSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() =>
        {
            var img = Make(path, px, iconOnly) ?? (iconOnly ? null : Make(path, px, true));
            if (img != null) lock (Lock) Cache[Key(path, px, iconOnly)] = img;
            tcs.TrySetResult(img);
        });
        return tcs.Task;
    }

    private const int SIIGBF_RESIZETOFIT = 0x00;
    private const int SIIGBF_BIGGERSIZEOK = 0x01;
    private const int SIIGBF_ICONONLY = 0x04;

    private static BitmapSource? Make(string path, int px, bool iconOnly)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return null;
        var iid = typeof(IShellItemImageFactory).GUID;
        IShellItemImageFactory? f = null;
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            Win32.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f);
            var flags = SIIGBF_RESIZETOFIT | (iconOnly ? SIIGBF_ICONONLY : SIIGBF_BIGGERSIZEOK);
            if (f.GetImage(new Win32.SIZE { cx = px, cy = px }, flags, out hbmp) != 0 || hbmp == IntPtr.Zero)
                return null;
            return FromHBitmap(hbmp);
        }
        catch (Exception e)
        {
            Debug.WriteLine(e);
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) Win32.DeleteObject(hbmp);
            if (f != null) Marshal.ReleaseComObject(f);
        }
    }

    /// <summary>
    /// HBITMAP оболочки в картинку WPF. Стандартное преобразование теряет
    /// прозрачность и переворачивает «снизу вверх» сохранённые картинки,
    /// поэтому разбираем пиксели сами.
    /// </summary>
    private static BitmapSource? FromHBitmap(IntPtr hbmp)
    {
        if (Win32.GetObject(hbmp, Marshal.SizeOf<Win32.DIBSECTION>(), out var ds) == 0) return null;
        int w = ds.dsBm.bmWidth, h = Math.Abs(ds.dsBm.bmHeight), stride = ds.dsBm.bmWidthBytes;
        if (ds.dsBm.bmBitsPixel != 32 || ds.dsBm.bmBits == IntPtr.Zero || w <= 0 || h <= 0)
        {
            var b = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty,
                                                          BitmapSizeOptions.FromEmptyOptions());
            b.Freeze();
            return b;
        }

        var buf = new byte[stride * h];
        Marshal.Copy(ds.dsBm.bmBits, buf, 0, buf.Length);
        if (ds.dsBmih.biHeight > 0)
        {
            var row = new byte[stride];
            for (int y = 0; y < h / 2; y++)
            {
                int a = y * stride, z = (h - 1 - y) * stride;
                Buffer.BlockCopy(buf, a, row, 0, stride);
                Buffer.BlockCopy(buf, z, buf, a, stride);
                Buffer.BlockCopy(row, 0, buf, z, stride);
            }
        }

        bool anyAlpha = false, premultiplied = true;
        for (int i = 0; i < buf.Length; i += 4)
        {
            byte alpha = buf[i + 3];
            if (alpha != 0) anyAlpha = true;
            if (buf[i] > alpha || buf[i + 1] > alpha || buf[i + 2] > alpha) premultiplied = false;
        }
        PixelFormat fmt;
        if (!anyAlpha)
        {
            for (int i = 3; i < buf.Length; i += 4) buf[i] = 255;
            fmt = PixelFormats.Bgr32;
        }
        else fmt = premultiplied ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;

        var src = BitmapSource.Create(w, h, 96, 96, fmt, null, buf, stride);
        src.Freeze();
        return src;
    }

    /// <summary>
    /// Загрузить картинку целиком, не держа файл открытым: иначе его нельзя
    /// будет ни переписать разметкой, ни удалить.
    /// </summary>
    public static BitmapSource? LoadImage(string path, int decodeWidth = 0)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
            bi.StreamSource = fs;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch (Exception e)
        {
            Log.Write($"image {Path.GetFileName(path)}: {e.Message}");
            return null;
        }
    }
}
