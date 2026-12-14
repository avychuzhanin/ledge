using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Ledge.Core;
using Ledge.Native;
using Microsoft.Win32;

namespace Ledge.Platform;

/// <summary>
/// Что делает полка — в файл: %LOCALAPPDATA%\Ledge\ledge.log.
/// Пригодится, если что-то пошло не так.
/// </summary>
internal static class Log
{
    private static readonly object Lock = new();
    public static string? File { get; set; }

    public static void Write(string line)
    {
        Debug.WriteLine(line);
        if (File == null) return;
        lock (Lock)
        {
            try
            {
                var fi = new FileInfo(File);
                if (fi.Exists && fi.Length > 1_000_000)
                    System.IO.File.Move(File, File + ".old", overwrite: true);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {line}\r\n");
            }
            catch { }
        }
    }
}

/// <summary>Где полка держит свои файлы.</summary>
internal static class Paths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledge");

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string LogFile => Path.Combine(Root, "ledge.log");
}

/// <summary>Программа, из которой вещь приехала: имя и значок по пути к .exe.</summary>
internal static class Apps
{
    private static readonly Dictionary<string, string?> Names = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string Self = Environment.ProcessPath ?? "";

    public static string? Name(string exe)
    {
        if (Names.TryGetValue(exe, out var hit)) return hit;
        string? name = null;
        try
        {
            if (System.IO.File.Exists(exe))
            {
                var v = FileVersionInfo.GetVersionInfo(exe);
                name = !string.IsNullOrWhiteSpace(v.FileDescription) ? v.FileDescription.Trim()
                     : !string.IsNullOrWhiteSpace(v.ProductName) ? v.ProductName.Trim()
                     : Path.GetFileNameWithoutExtension(exe);
            }
        }
        catch { }
        Names[exe] = name;
        return name;
    }

    public static BitmapSource? CachedIcon(string exe, int px) => Thumbs.Cached(exe, px, iconOnly: true);

    public static System.Threading.Tasks.Task<BitmapSource?> Icon(string exe, int px) =>
        Thumbs.Get(exe, px, iconOnly: true);

    /// <summary>Программа впереди (нас самих не считаем).</summary>
    public static string? Frontmost()
    {
        var exe = Win32.ExeOfWindow(Win32.GetForegroundWindow());
        return IsSelf(exe) ? null : exe;
    }

    public static bool IsSelf(string? exe) =>
        exe != null && string.Equals(exe, Self, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Как система называет вид файла: «Файл PNG», «Документ Microsoft Word».</summary>
internal static class FileTypes
{
    private static readonly Dictionary<string, string?> ByExt = new(StringComparer.OrdinalIgnoreCase);

    public static string? Name(string path)
    {
        var ext = Path.GetExtension(path);
        if (ByExt.TryGetValue(ext, out var hit)) return hit;
        var info = new Win32.SHFILEINFO();
        string? name = null;
        try
        {
            Win32.SHGetFileInfo(string.IsNullOrEmpty(ext) ? "file" : ext, Win32.FILE_ATTRIBUTE_NORMAL, ref info,
                (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.SHFILEINFO>(),
                Win32.SHGFI_TYPENAME | Win32.SHGFI_USEFILEATTRIBUTES);
            name = string.IsNullOrWhiteSpace(info.szTypeName) ? null : info.szTypeName;
        }
        catch { }
        ByExt[ext] = name;
        return name;
    }
}

/// <summary>Запуск при входе в Windows — строчкой в Run текущего пользователя.</summary>
internal static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Ledge";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsOn
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                return k?.GetValue(Name) is string s
                    && s.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    public static bool Toggle()
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (IsOn) k.DeleteValue(Name, false);
            else k.SetValue(Name, Command);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Программу перенесли в другую папку — поправляем путь, если автозапуск был включён.</summary>
    public static void Refresh()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true);
            if (k?.GetValue(Name) is string s && !s.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                k.SetValue(Name, Command);
        }
        catch { }
    }
}

/// <summary>
/// Невидимое окно для системных сообщений: буфер обмена и горячая клавиша
/// приходят сюда.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _src;

    public event Action<int, IntPtr, IntPtr>? Message;

    public MessageWindow()
    {
        var p = new HwndSourceParameters("Ledge.Messages")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = Win32.HWND_MESSAGE,
        };
        _src = new HwndSource(p);
        _src.AddHook(Hook);
    }

    public IntPtr Handle => _src.Handle;

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg is Win32.WM_CLIPBOARDUPDATE or Win32.WM_HOTKEY) Message?.Invoke(msg, wp, lp);
        return IntPtr.Zero;
    }

    public void Dispose() => _src.Dispose();
}

/// <summary>Глобальная клавиша ленты — работает поверх любой программы.</summary>
internal sealed class HotKey
{
    private const int Id = 0x4C45; // 'LE'
    private readonly MessageWindow _win;
    private bool _on;

    public event Action? Fired;

    public HotKey(MessageWindow win)
    {
        _win = win;
        _win.Message += (msg, wp, _) =>
        {
            if (msg == Win32.WM_HOTKEY && wp.ToInt32() == Id) Fired?.Invoke();
        };
    }

    public bool IsOn => _on;

    /// <summary>Зарегистрировать. false — сочетание уже занято другой программой.</summary>
    public bool Register(LaneHotKey key)
    {
        Unregister();
        uint mods = Win32.MOD_NOREPEAT | key switch
        {
            LaneHotKey.WinAltV => Win32.MOD_WIN | Win32.MOD_ALT,
            LaneHotKey.CtrlShiftV => Win32.MOD_CONTROL | Win32.MOD_SHIFT,
            _ => Win32.MOD_CONTROL | Win32.MOD_ALT,
        };
        _on = Win32.RegisterHotKey(_win.Handle, Id, mods, (uint)Win32.VK_V);
        if (!_on) Log.Write($"горячая клавиша {key.Title()} занята");
        return _on;
    }

    public void Unregister()
    {
        if (_on) Win32.UnregisterHotKey(_win.Handle, Id);
        _on = false;
    }
}

/// <summary>Открыть вещь так, как её открыл бы Проводник.</summary>
internal static class Launch
{
    public static void Open(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Log.Write("open: " + e.Message);
            Wnd.Beep();
        }
    }

    /// <summary>Показать файл в его папке, выделенным.</summary>
    public static void Reveal(string path)
    {
        try
        {
            if (Directory.Exists(path) && !File.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
            else
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception e) { Log.Write("reveal: " + e.Message); }
    }

    public static void Folder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
        }
        catch (Exception e) { Log.Write("folder: " + e.Message); }
    }
}
