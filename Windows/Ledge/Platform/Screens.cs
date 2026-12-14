using System;
using System.Windows;
using System.Windows.Interop;
using Ledge.Core;
using Ledge.Native;

namespace Ledge.Platform;

/// <summary>Мониторы и курсор — в физических пикселях.</summary>
internal static class Screens
{
    public static PointD Cursor()
    {
        Win32.GetCursorPos(out var p);
        return new PointD(p.X, p.Y);
    }

    /// <summary>Монитор, на котором стоит точка (или ближайший к ней).</summary>
    public static ScreenInfo At(PointD p)
    {
        var mon = Win32.MonitorFromPoint(new Win32.POINT { X = (int)p.X, Y = (int)p.Y },
                                         Win32.MONITOR_DEFAULTTONEAREST);
        return Info(mon);
    }

    public static ScreenInfo UnderCursor() => At(Cursor());

    public static ScreenInfo OfWindow(IntPtr hwnd) =>
        Info(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST));

    private static ScreenInfo Info(IntPtr mon)
    {
        var mi = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(mon, ref mi))
        {
            var w = SystemParameters.PrimaryScreenWidth;
            var h = SystemParameters.PrimaryScreenHeight;
            return new ScreenInfo(new RectD(0, 0, w, h), new RectD(0, 0, w, h), 1);
        }
        double scale = 1;
        try
        {
            if (Win32.GetDpiForMonitor(mon, Win32.MDT_EFFECTIVE_DPI, out var dx, out _) == 0 && dx > 0)
                scale = dx / 96.0;
        }
        catch { }
        return new ScreenInfo(Rect(mi.rcMonitor), Rect(mi.rcWork), scale);
    }

    private static RectD Rect(Win32.RECT r) => RectD.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
}

/// <summary>Окна полки: где стоят, как показываются, на каком рабочем столе.</summary>
internal static class Wnd
{
    public static IntPtr Handle(Window w) => new WindowInteropHelper(w).EnsureHandle();

    /// <summary>
    /// Окно-инструмент: без кнопки на панели задач и без Alt+Tab. Полка ещё и не
    /// забирает фокус: тащишь файл из программы — программа остаётся активной.
    /// </summary>
    public static void MakeTool(Window w, bool noActivate)
    {
        var h = Handle(w);
        var ex = (long)Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        ex |= Win32.WS_EX_TOOLWINDOW;
        ex &= ~Win32.WS_EX_APPWINDOW;
        if (noActivate) ex |= Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(ex));
        if (noActivate)
        {
            var src = HwndSource.FromHwnd(h);
            src?.AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
            {
                if (msg != Win32.WM_MOUSEACTIVATE) return IntPtr.Zero;
                handled = true;
                return new IntPtr(Win32.MA_NOACTIVATE);
            });
        }
    }

    /// <summary>Сквозное окно: мышь проходит насквозь (призрак перетаскивания).</summary>
    public static void MakeClickThrough(Window w)
    {
        var h = Handle(w);
        var ex = (long)Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE);
        ex |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(ex));
    }

    /// <summary>
    /// Поставить окно в физических пикселях. Если оно переехало на монитор с другим
    /// масштабом, WPF подгонит размер под новый масштаб по-своему — ставим ещё раз.
    /// </summary>
    public static void Place(Window w, RectD r)
    {
        var h = Handle(w);
        var before = Win32.GetDpiForWindow(h);
        const uint flags = Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER;
        Win32.SetWindowPos(h, IntPtr.Zero, (int)Math.Round(r.X), (int)Math.Round(r.Y),
                           (int)Math.Round(r.W), (int)Math.Round(r.H), flags);
        if (Win32.GetDpiForWindow(h) != before)
            Win32.SetWindowPos(h, IntPtr.Zero, (int)Math.Round(r.X), (int)Math.Round(r.Y),
                               (int)Math.Round(r.W), (int)Math.Round(r.H), flags);
    }

    public static RectD Frame(Window w)
    {
        Win32.GetWindowRect(Handle(w), out var r);
        return RectD.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    /// <summary>Поднять поверх остальных «поверх всех», не трогая фокус.</summary>
    public static void BringTop(Window w)
    {
        Win32.SetWindowPos(Handle(w), Win32.HWND_TOPMOST, 0, 0, 0, 0,
                           Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private static IVirtualDesktopManager? _desktops;
    private static bool _desktopsTried;

    /// <summary>
    /// Окна полки живут на том рабочем столе, где ты сейчас. Перешёл на другой
    /// стол — следующий вызов выведет полку уже там.
    /// </summary>
    public static void MoveToCurrentDesktop(Window w)
    {
        try
        {
            if (!_desktopsTried)
            {
                _desktopsTried = true;
                _desktops = (IVirtualDesktopManager)new VirtualDesktopManagerClass();
            }
            if (_desktops == null) return;
            var h = Handle(w);
            if (_desktops.IsWindowOnCurrentVirtualDesktop(h, out var on) == 0 && on != 0) return;
            var front = Win32.GetForegroundWindow();
            if (front == IntPtr.Zero || front == h) return;
            if (_desktops.GetWindowDesktopId(front, out var id) != 0 || id == Guid.Empty) return;
            _desktops.MoveWindowToDesktop(h, ref id);
        }
        catch { }
    }

    /// <summary>Вернуть фокус окну, которое было впереди до нас.</summary>
    public static void Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd)) return;
        if (Win32.IsIconic(hwnd)) Win32.ShowWindow(hwnd, 9 /* SW_RESTORE */);
        if (Win32.SetForegroundWindow(hwnd)) return;
        // Windows не всегда отдаёт фокус с первого раза — привязываемся к его потоку.
        var front = Win32.GetForegroundWindow();
        var me = Win32.GetCurrentThreadId();
        var theirs = Win32.GetWindowThreadProcessId(front, out _);
        if (theirs != 0 && theirs != me) Win32.AttachThreadInput(me, theirs, true);
        Win32.SetForegroundWindow(hwnd);
        if (theirs != 0 && theirs != me) Win32.AttachThreadInput(me, theirs, false);
    }

    public static void Beep() => Win32.MessageBeep(0x00000030);
}
