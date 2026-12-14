using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Ledge.Native;
using IDataObject = System.Windows.IDataObject;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Ledge.Platform;

/// <summary>
/// Превращает то, что бросили на полку или скопировали, в вещи для полки.
/// Файлы — ссылкой, картинки и векторы сохраняем себе файлом, ссылки — ярлыком
/// .url, простой текст оставляем текстом.
/// </summary>
internal static class Ingest
{
    private const string FileGroup = "FileGroupDescriptorW";
    private const string UrlW = "UniformResourceLocatorW";
    private const string UrlA = "UniformResourceLocator";
    private const string MozUrl = "text/x-moz-url";
    private const string Html = "HTML Format";
    private static readonly string[] Png = { "PNG", "image/png" };
    private static readonly string[] Svg = { "image/svg+xml", "image/x-inkscape-svg", "SVG" };

    /// <summary>Метки, которыми менеджеры паролей просят не сохранять содержимое.</summary>
    private static readonly string[] SecretMarks =
    {
        "ExcludeClipboardContentFromMonitorProcessing",
        "Clipboard Viewer Ignore",
    };

    private static bool Has(IDataObject d, string format)
    {
        try { return d.GetDataPresent(format, false); }
        catch { return false; }
    }

    private static object? Get(IDataObject d, string format)
    {
        try { return d.GetData(format, false); }
        catch { return null; }
    }

    private static byte[]? Bytes(object? o) => o switch
    {
        MemoryStream ms => ms.ToArray(),
        Stream s => ReadAll(s),
        byte[] b => b,
        string str => Encoding.UTF8.GetBytes(str),
        _ => null,
    };

    private static byte[] ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool CanAccept(IDataObject d) =>
        Has(d, DataFormats.FileDrop) || Has(d, FileGroup) || Has(d, UrlW) || Has(d, UrlA)
        || Has(d, DataFormats.UnicodeText) || Has(d, DataFormats.Text) || Has(d, DataFormats.Dib)
        || Has(d, DataFormats.Bitmap) || Png.Any(f => Has(d, f)) || Svg.Any(f => Has(d, f));

    public static bool IsSecret(IDataObject d)
    {
        if (SecretMarks.Any(m => Has(d, m))) return true;
        // Windows просит не класть это в журнал буфера — значит, и нам не надо.
        if (Bytes(Get(d, "CanIncludeInClipboardHistory")) is { Length: >= 4 } b && BitConverter.ToInt32(b, 0) == 0)
            return true;
        return false;
    }

    public static string[] Files(IDataObject d) =>
        Get(d, DataFormats.FileDrop) is string[] f ? f.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray()
                                                    : Array.Empty<string>();

    public static string? Text(IDataObject d) =>
        Get(d, DataFormats.UnicodeText) as string ?? Get(d, DataFormats.Text) as string;

    public static List<ShelfItem> Items(IDataObject d, ShelfStore store, ShelfSource source = ShelfSource.Drop)
    {
        var files = Files(d);
        if (files.Length > 0)
            return files.Select(p => ShelfItem.FromFile(Path.GetFullPath(p), false, source)).ToList();

        var virt = VirtualFiles(d, store, source);
        if (virt.Count > 0) return virt;

        foreach (var f in Svg)
        {
            if (Bytes(Get(d, f)) is { Length: > 0 } svg && Write(store, svg, $"Вектор {When.Stamp(DateTime.Now)}", "svg") is { } p)
                return One(p, source);
        }

        var text = Text(d);
        bool hasText = !string.IsNullOrWhiteSpace(text);
        bool hasImage = Png.Any(f => Has(d, f)) || Has(d, DataFormats.Dib) || Has(d, DataFormats.Bitmap);

        // «Копировать картинку» в браузере кладёт рядом и адрес картинки текстом —
        // это всё-таки картинка. А ячейки Excel кладут и картинку — это всё-таки текст.
        bool imageWins = hasImage && hasText && text!.Trim().Length < 2048 && !text.Trim().Contains('\n')
                         && Get(d, Html) is string html && html.Contains("<img", StringComparison.OrdinalIgnoreCase);

        if (hasText && !imageWins) return FromText(text!, d, store, source);

        if (hasImage && Image(d, store) is { } img) return One(img, source);

        if (Url(d) is { } url && WriteLink(store, url) is { } link) return One(link, source);

        return hasText ? FromText(text!, d, store, source) : new();
    }

    private static List<ShelfItem> One(string path, ShelfSource source) =>
        new() { ShelfItem.FromFile(path, true, source) };

    private static List<ShelfItem> FromText(string text, IDataObject d, ShelfStore store, ShelfSource source)
    {
        // Скопированный SVG-код — это вектор, а не просто текст.
        if (Links.LooksLikeSvg(text) && Write(store, Encoding.UTF8.GetBytes(text),
                                              $"Вектор {When.Stamp(DateTime.Now)}", "svg") is { } svg)
            return One(svg, source);

        // Ссылку тащат из браузера: рядом с адресом лежит её подпись текстом.
        var trimmed = text.Trim();
        var url = Links.IsBareLink(trimmed, out var bare) ? bare!.OriginalString
                : Url(d) is { } dragged && trimmed.Length < 300 && !trimmed.Contains('\n') ? dragged
                : null;
        if (url != null && WriteLink(store, url) is { } link) return One(link, source);

        return new() { ShelfItem.FromText(text, source) };
    }

    private static string? Url(IDataObject d)
    {
        string? s = null;
        if (Bytes(Get(d, UrlW)) is { } w) s = Encoding.Unicode.GetString(w);
        else if (Bytes(Get(d, UrlA)) is { } a) s = Encoding.UTF8.GetString(a);
        else if (Get(d, MozUrl) is { } moz) s = moz is string ms ? ms : Bytes(moz) is { } mb ? Encoding.Unicode.GetString(mb) : null;
        if (s == null) return null;
        s = s.Split('\0', '\r', '\n')[0].Trim();
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && !u.IsFile ? s : null;
    }

    // MARK: запись

    private static string? Write(ShelfStore store, byte[] data, string name, string ext)
    {
        var path = store.BlobPath(name, ext);
        try { File.WriteAllBytes(path, data); return path; }
        catch (Exception e) { Log.Write("ingest write: " + e.Message); return null; }
    }

    private static string? WriteLink(ShelfStore store, string url) =>
        Write(store, Encoding.UTF8.GetBytes(Links.UrlFile(url)), Links.HostName(url), "url");

    /// <summary>Картинку из буфера пишем в PNG строго по 8 бит на канал — так её примут все.</summary>
    private static string? Image(IDataObject d, ShelfStore store)
    {
        var name = $"Картинка {When.Stamp(DateTime.Now)}";
        foreach (var f in Png)
        {
            if (Bytes(Get(d, f)) is not { Length: > 8 } png) continue;
            try
            {
                var frame = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat,
                                                 BitmapCacheOption.OnLoad).Frames[0];
                if (frame.Format.BitsPerPixel <= 32) return Write(store, png, name, "png");
                return Write(store, EncodePng(frame), name, "png");
            }
            catch { }
        }

        if (Bytes(Get(d, DataFormats.Dib)) is { Length: > 40 } dib && FromDib(dib) is { } fromDib)
            return Write(store, EncodePng(fromDib), name, "png");

        if (Get(d, DataFormats.Bitmap) is BitmapSource bmp)
            return Write(store, EncodePng(bmp), name, "png");
        return null;
    }

    public static byte[] EncodePng(BitmapSource src)
    {
        if (src.Format.BitsPerPixel > 32)
            src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>DIB из буфера — это BMP без заголовка файла. Дописываем заголовок и читаем как BMP.</summary>
    public static BitmapSource? FromDib(byte[] dib)
    {
        try
        {
            int biSize = BitConverter.ToInt32(dib, 0);
            int bitCount = BitConverter.ToInt16(dib, 14);
            int compression = BitConverter.ToInt32(dib, 16);
            int clrUsed = BitConverter.ToInt32(dib, 32);
            int colors = clrUsed != 0 ? clrUsed : bitCount <= 8 ? 1 << bitCount : 0;
            int masks = compression == 3 && biSize == 40 ? 12 : 0;
            int offset = 14 + biSize + masks + colors * 4;
            var bmp = new byte[14 + dib.Length];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(offset).CopyTo(bmp, 10);
            dib.CopyTo(bmp, 14);
            var frame = BitmapDecoder.Create(new MemoryStream(bmp), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();
            return frame;
        }
        catch (Exception e)
        {
            Log.Write("dib: " + e.Message);
            return null;
        }
    }

    // MARK: виртуальные файлы

    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr h);
    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM m);

    /// <summary>
    /// Файлы, которых ещё нет на диске: вложение из Outlook, картинка из браузера.
    /// Программа отдаёт их потоком — пишем к себе.
    /// </summary>
    private static List<ShelfItem> VirtualFiles(IDataObject d, ShelfStore store, ShelfSource source)
    {
        var list = new List<ShelfItem>();
        if (!Has(d, FileGroup) || d is not ComDataObject com) return list;
        if (Bytes(Get(d, FileGroup)) is not { Length: >= 4 } desc) return list;

        const int size = 592;
        int count = Math.Min(BitConverter.ToInt32(desc, 0), 64);
        var cf = unchecked((short)Win32.RegisterClipboardFormat("FileContents"));
        for (int i = 0; i < count; i++)
        {
            int off = 4 + i * size;
            if (off + size > desc.Length) break;
            uint attrs = BitConverter.ToUInt32(desc, off + 36);
            if ((attrs & 0x10) != 0) continue; // папка
            var raw = Encoding.Unicode.GetString(desc, off + 72, 520);
            var cut = raw.IndexOf('\0');
            var name = Path.GetFileName((cut >= 0 ? raw[..cut] : raw).Replace('/', '\\'));
            if (string.IsNullOrWhiteSpace(name)) continue;

            var fe = new FORMATETC
            {
                cfFormat = cf,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = i,
                ptd = IntPtr.Zero,
                tymed = TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTREAM,
            };
            byte[]? data = null;
            try
            {
                com.GetData(ref fe, out var m);
                try { data = Read(m); }
                finally { ReleaseStgMedium(ref m); }
            }
            catch (Exception e) { Log.Write($"virtual file {name}: {e.Message}"); }
            if (data == null) continue;

            var ext = Path.GetExtension(name).TrimStart('.');
            var path = store.BlobPath(Path.GetFileNameWithoutExtension(name), ext.Length > 0 ? ext : "bin");
            try
            {
                File.WriteAllBytes(path, data);
                list.Add(ShelfItem.FromFile(path, true, source));
            }
            catch (Exception e) { Log.Write("virtual write: " + e.Message); }
        }
        return list;
    }

    private static byte[]? Read(STGMEDIUM m)
    {
        if (m.tymed == TYMED.TYMED_HGLOBAL)
        {
            var p = GlobalLock(m.unionmember);
            if (p == IntPtr.Zero) return null;
            try
            {
                var n = (int)(ulong)GlobalSize(m.unionmember);
                var b = new byte[n];
                Marshal.Copy(p, b, 0, n);
                return b;
            }
            finally { GlobalUnlock(m.unionmember); }
        }
        if (m.tymed == TYMED.TYMED_ISTREAM)
        {
            var s = (IStream)Marshal.GetObjectForIUnknown(m.unionmember);
            using var ms = new MemoryStream();
            var buf = new byte[81920];
            var readPtr = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                while (true)
                {
                    s.Read(buf, buf.Length, readPtr);
                    int got = Marshal.ReadInt32(readPtr);
                    if (got <= 0) break;
                    ms.Write(buf, 0, got);
                }
            }
            finally { Marshal.FreeHGlobal(readPtr); }
            return ms.ToArray();
        }
        return null;
    }

    // MARK: отпечаток

    /// <summary>Чтобы одно и то же копирование не плодило файлы.</summary>
    public static string Fingerprint(IDataObject d)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(byte[]? b) { if (b != null) h.AppendData(b); h.AppendData(new byte[] { 0 }); }
        Add(Encoding.UTF8.GetBytes(string.Join("\n", Files(d))));
        Add(Text(d) is { } t ? Encoding.UTF8.GetBytes(t) : null);
        // Картинку сверяем целиком: две разные картинки одного размера с одинаковым
        // краем иначе выглядели бы как одна.
        Add(Png.Select(f => Bytes(Get(d, f))).FirstOrDefault(b => b != null) ?? Bytes(Get(d, DataFormats.Dib)));
        Add(Bytes(Get(d, FileGroup)));
        return Convert.ToHexString(h.GetHashAndReset());
    }
}
