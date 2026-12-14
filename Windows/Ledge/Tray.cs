using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Ledge.Core;
using Ledge.Native;
using Ledge.Platform;
using Forms = System.Windows.Forms;

namespace Ledge;

/// <summary>
/// Значок в трее: клик — полка, правый клик — меню. Знак тот же, что на
/// иконке, белый на тёмной панели задач и чёрный на светлой.
/// </summary>
internal sealed class Tray : IDisposable
{
    private readonly App _app;
    private readonly Forms.NotifyIcon _icon;
    private Icon? _drawn;
    private ContextMenu? _menu;

    public Tray(App app)
    {
        _app = app;
        _icon = new Forms.NotifyIcon { Text = "Ledge", Visible = true };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _app.ToggleShelf();
            else if (e.Button == Forms.MouseButtons.Right) ShowMenu();
        };
        Redraw();
        Theme.Changed += Redraw;
    }

    public void Update()
    {
        var n = _app.Store.Items.Count;
        var text = n == 0 ? "Ledge — полка пуста"
                          : $"Ledge — {n} {Plural.Ru(n, "вещь", "вещи", "вещей")} на полке";
        _icon.Text = text.Length > 63 ? text[..63] : text;
    }

    /// <summary>Всплывающая подсказка из трея.</summary>
    public void Hint(string title, string text)
    {
        try { _icon.ShowBalloonTip(6000, title, text, Forms.ToolTipIcon.Info); }
        catch { }
    }

    // MARK: значок

    private void Redraw()
    {
        var side = Forms.SystemInformation.SmallIconSize.Width;
        if (side < 16) side = 16;
        using var bmp = new Bitmap(side, side);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            var w = side * 15f / 16f;
            var h = side * 12f / 16f;
            var x = (side - w) / 2f;
            var y = (side - h) / 2f;
            using var path = Mark(x, y, w, h);
            using var brush = new SolidBrush(Theme.TaskbarDark ? Color.White : Color.FromArgb(0x1C, 0x1C, 0x1C));
            g.FillPath(brush, path);
        }
        var hIcon = bmp.GetHicon();
        var fresh = (Icon)Icon.FromHandle(hIcon).Clone();
        Win32.DestroyIcon(hIcon);
        _icon.Icon = fresh;
        _drawn?.Dispose();
        _drawn = fresh;
    }

    /// <summary>Силуэт полки с губой — как Ui.MarkGeometry, только для GDI+.</summary>
    private static GraphicsPath Mark(float x, float y, float w, float h)
    {
        float bw = w * 0.82f, lip = h * 0.26f, r = Math.Min(w, h) * 0.12f, d = r * 2;
        var p = new GraphicsPath();
        p.AddLine(x, y, x + bw - r, y);
        p.AddArc(x + bw - d, y, d, d, 270, 90);
        p.AddLine(x + bw, y + r, x + bw, y + h - lip);
        p.AddLine(x + bw, y + h - lip, x + w - r, y + h - lip);
        p.AddArc(x + w - d, y + h - lip, d, d, 270, 90);
        p.AddLine(x + w, y + h - lip + r, x + w, y + h - r);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddLine(x + w - r, y + h, x, y + h);
        p.CloseFigure();
        return p;
    }

    // MARK: меню

    private void ShowMenu()
    {
        if (_menu is { IsOpen: true }) { _menu.IsOpen = false; return; }
        var s = _app.Settings;
        var wide = s.WideMode;
        var m = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };

        m.Items.Add(Item("Показать полку", _app.ToggleShelf));
        var lane = Item("Открыть ленту", _app.ToggleLane, enabled: wide,
                        tip: "Вся история буфера карточками, поиск и стопки");
        lane.InputGestureText = s.HotKey.Title();
        m.Items.Add(lane);
        m.Items.Add(Item("Очистить", _app.Clear, enabled: _app.Store.Items.Count > 0));
        m.Items.Add(Item("Вернуть полку на место", _app.ResetPlacement));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Расширенный режим", _app.ToggleWide, check: wide,
                         tip: "Полка разворачивается в ленту карточек по клавише ленты: история буфера, поиск, стопки и вставка с клавиш"));
        var keys = new MenuItem { Header = "Клавиша ленты", IsEnabled = wide };
        foreach (var k in new[] { LaneHotKey.CtrlAltV, LaneHotKey.WinAltV, LaneHotKey.CtrlShiftV })
        {
            var key = k;
            keys.Items.Add(Item(k.Title(), () => _app.SetHotKey(key), check: s.HotKey == k));
        }
        m.Items.Add(keys);
        m.Items.Add(Item("Скриншоты — сразу на полку", () => _app.Shots.Toggle(), check: _app.Shots.IsOn,
                         tip: "Снимок экрана (Win+Shift+S, PrtScn, Win+PrtScn) сам ложится на полку"));
        m.Items.Add(Item("Буфер обмена — на полку", () => _app.Clips.Toggle(), check: _app.Clips.IsOn,
                         tip: "Всё, что копируешь, попадает на полку — история буфера"));
        m.Items.Add(Item("Оставлять после перетаскивания", () => s.KeepAfterDrag = !s.KeepAfterDrag,
                         check: s.KeepAfterDrag, tip: "Вещь остаётся на полке, даже когда её утащили наружу"));
        m.Items.Add(Item("Папка снимков", () => Launch.Folder(ShotCatcher.Folder)));
        m.Items.Add(Item("Папка хранилища", () => Launch.Folder(Paths.Root)));
        m.Items.Add(Item("Запускать при входе", () => { if (!Autostart.Toggle()) Wnd.Beep(); }, check: Autostart.IsOn));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Выйти из Ledge", _app.Quit));

        // Меню из трея закрывается кликом мимо, только если его окно впереди.
        m.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(m) is HwndSource src) Win32.SetForegroundWindow(src.Handle);
        };
        _menu = m;
        m.IsOpen = true;
    }

    private static MenuItem Item(string title, Action act, bool enabled = true, bool? check = null, string? tip = null)
    {
        var i = new MenuItem { Header = title, IsEnabled = enabled };
        if (check != null)
        {
            i.IsCheckable = true;
            i.IsChecked = check.Value;
        }
        if (tip != null) i.ToolTip = tip;
        i.Click += (_, _) => act();
        return i;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _drawn?.Dispose();
    }
}
