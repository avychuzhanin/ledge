using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;

namespace Ledge.Platform;

/// <summary>
/// Отдать вещь обратно в работу: положить в буфер и нажать Ctrl+V за пользователя
/// в той программе, которая была впереди до того, как открылась лента.
/// </summary>
internal static class Paster
{
    /// <summary>То же, что вытаскивание, только через буфер.</summary>
    public static DataObject Pack(IReadOnlyList<ShelfItem> items, bool plain)
    {
        var data = new DataObject();
        var texts = items.Select(i => i.Text ?? (plain ? i.LinkAddress ?? i.Path : i.LinkAddress))
                         .Where(t => !string.IsNullOrEmpty(t)).ToList();
        if (plain || items.All(i => i.IsText))
        {
            data.SetText(string.Join(Environment.NewLine, texts), TextDataFormat.UnicodeText);
            return data;
        }

        var files = new StringCollection();
        foreach (var i in items.Where(i => i.Path != null)) files.Add(i.Path!);
        if (files.Count > 0)
        {
            data.SetFileDropList(files);
            // Проводник по умолчанию копирует, а не переносит.
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1)));
        }
        if (texts.Count > 0) data.SetText(string.Join(Environment.NewLine, texts), TextDataFormat.UnicodeText);
        if (items.FirstOrDefault(i => i.IsLink)?.LinkAddress is { } url)
            data.SetData("UniformResourceLocatorW", new MemoryStream(Encoding.Unicode.GetBytes(url + "\0")));

        // Картинку кладём и пикселями, и файлом. Одна ссылка на файл годится только
        // Проводнику — мессенджеры, браузер, Figma ждут саму картинку.
        if (items.Count == 1 && items[0].IsImage)
        {
            var path = items[0].Path!;
            if (Thumbs.LoadImage(path) is { } img)
            {
                data.SetImage(img);
                try
                {
                    var png = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)
                        ? File.ReadAllBytes(path) : Ingest.EncodePng(img);
                    data.SetData("PNG", new MemoryStream(png));
                }
                catch { }
            }
        }
        return data;
    }

    /// <summary>Кладём в буфер. Простым текстом — когда нужно без оформления и без файла.</summary>
    public static void Copy(IReadOnlyList<ShelfItem> items, bool plain = false)
    {
        if (items.Count == 0) return;
        Set(Pack(items, plain));
    }

    public static void CopyText(string text)
    {
        var d = new DataObject();
        d.SetText(text, TextDataFormat.UnicodeText);
        Set(d);
    }

    /// <summary>Буфер бывает занят другой программой — пробуем несколько раз.</summary>
    public static void Set(DataObject data)
    {
        ClipWatcher.SkipNext = true;
        for (int i = 0; i < 6; i++)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
                return;
            }
            catch (COMException) { Thread.Sleep(40); }
            catch (ExternalException) { Thread.Sleep(40); }
        }
        ClipWatcher.SkipNext = false;
        Log.Write("буфер обмена занят — не получилось положить");
    }

    /// <summary>Скопировать и вставить туда, откуда пришли.</summary>
    public static void Paste(IReadOnlyList<ShelfItem> items, IntPtr target, bool plain = false)
    {
        Copy(items, plain);
        if (target == IntPtr.Zero || !Win32.IsWindow(target)) return;
        Wnd.Activate(target);
        After(120, () => Press(0));
    }

    private static void After(int ms, Action a)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    /// <summary>
    /// Само нажатие Ctrl+V. Если ещё держат Shift (⇧↩ — «простым текстом»),
    /// ждём, пока отпустят: иначе программа получит Ctrl+Shift+V.
    /// </summary>
    private static void Press(int waited)
    {
        if (Win32.IsDown(Win32.VK_SHIFT) && waited < 500)
        {
            After(40, () => Press(waited + 40));
            return;
        }
        var inputs = new List<Win32.INPUT>();
        if (Win32.IsDown(Win32.VK_SHIFT)) inputs.Add(Win32.Key(Win32.VK_SHIFT, up: true));
        bool ctrl = Win32.IsDown(Win32.VK_CONTROL);
        if (!ctrl) inputs.Add(Win32.Key(Win32.VK_CONTROL, up: false));
        inputs.Add(Win32.Key(Win32.VK_V, up: false));
        inputs.Add(Win32.Key(Win32.VK_V, up: true));
        if (!ctrl) inputs.Add(Win32.Key(Win32.VK_CONTROL, up: true));
        var arr = inputs.ToArray();
        Win32.SendInput((uint)arr.Length, arr, Marshal.SizeOf<Win32.INPUT>());
    }
}
