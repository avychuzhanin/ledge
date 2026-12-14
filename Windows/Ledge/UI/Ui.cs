using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>Значки Segoe Fluent Icons (на Windows 10 — Segoe MDL2 Assets).</summary>
internal static class G
{
    public const string Close = "";
    public const string Edit = "";
    public const string Expand = "";
    public const string Collapse = "";
    public const string Search = "";
    public const string Add = "";
    public const string More = "";
    public const string Copy = "";
    public const string Undo = "";
    public const string Check = "";
    public const string Link = "";
    public const string Document = "";
    public const string Camera = "";
    public const string Folder = "";
    public const string Play = "";
}

internal static class Ui
{
    public static T Ink<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement
    {
        e.SetResourceReference(p, key);
        return e;
    }

    public static TextBlock Text(string text, double size, string brush = K.Text,
                                 FontWeight? weight = null, FontFamily? family = null)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontFamily = family ?? Theme.Font,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        TextOptions.SetTextFormattingMode(t, TextFormattingMode.Display);
        return t.Ink(TextBlock.ForegroundProperty, brush);
    }

    public static TextBlock Glyph(string glyph, double size, string brush = K.Text2)
    {
        var t = new TextBlock
        {
            Text = glyph,
            FontSize = size,
            FontFamily = Theme.Icons,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return t.Ink(TextBlock.ForegroundProperty, brush);
    }

    public static Border Rounded(double radius, string? fill = null)
    {
        var b = new Border { CornerRadius = new CornerRadius(radius) };
        if (fill != null) b.Ink(Border.BackgroundProperty, fill);
        return b;
    }

    /// <summary>Знак полки — силуэт с губой. Тот же, что в трее и на иконке.</summary>
    public static Geometry MarkGeometry(double w, double h, double lipRatio = 0.26)
    {
        double bw = w * 0.82, lipH = h * lipRatio, r = Math.Min(w, h) * 0.12;
        // Ось y — вниз: верх полки сверху, губа внизу справа.
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, 0), true, true);
            c.LineTo(new Point(bw - r, 0), true, false);
            c.ArcTo(new Point(bw, r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(bw, h - lipH), true, false);
            c.LineTo(new Point(w - r, h - lipH), true, false);
            c.ArcTo(new Point(w, h - lipH + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(w, h - r), true, false);
            c.ArcTo(new Point(w - r, h), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(0, h), true, false);
        }
        g.Freeze();
        return g;
    }

    public static void Tip(FrameworkElement e, string text)
    {
        e.ToolTip = text;
        ToolTipService.SetInitialShowDelay(e, 600);
    }

    /// <summary>Интервал двойного клика из настроек мыши.</summary>
    public static TimeSpan DoubleClick => TimeSpan.FromMilliseconds(Native.Win32.GetDoubleClickTime());

    public static bool Ctrl => (Keyboard.Modifiers & ModifierKeys.Control) != 0;
    public static bool Shift => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
}

/// <summary>Круглая кнопка-значок: серая, на наведении — подложка.</summary>
internal sealed class IconButton : Border
{
    private readonly TextBlock _glyph;
    private bool _pressed;
    private bool _enabled = true;
    private readonly string _fill;

    public event Action? Click;

    public IconButton(string glyph, double size = 26, double glyphSize = 12, string idleFill = "",
                      string brush = K.Text2, bool round = true)
    {
        Width = size;
        Height = size;
        CornerRadius = new CornerRadius(round ? size / 2 : 4);
        _fill = idleFill;
        if (idleFill.Length > 0) this.Ink(BackgroundProperty, idleFill);
        else Background = Brushes.Transparent;
        _glyph = Ui.Glyph(glyph, glyphSize, brush);
        Child = _glyph;
        Cursor = Cursors.Arrow;
        MouseEnter += (_, _) => { if (_enabled) this.Ink(BackgroundProperty, K.RowOn); };
        MouseLeave += (_, _) => Idle();
    }

    public string Glyph { set => _glyph.Text = value; }

    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; Opacity = value ? 1 : 0.35; if (!value) Idle(); }
    }

    private void Idle()
    {
        if (_fill.Length > 0) this.Ink(BackgroundProperty, _fill);
        else Background = Brushes.Transparent;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_enabled) return;
        _pressed = true;
        CaptureMouse();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();
        if (_enabled && IsMouseOver) Click?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressed) e.Handled = true;
    }
}

/// <summary>Надпись-кнопка акцентного цвета («Очистить»).</summary>
internal sealed class TextButton : Border
{
    public event Action? Click;

    public TextButton(string text, double size = 12)
    {
        var t = Ui.Text(text, size, K.Link);
        Child = t;
        Padding = new Thickness(6, 3, 6, 3);
        CornerRadius = new CornerRadius(4);
        Background = Brushes.Transparent;
        MouseEnter += (_, _) => this.Ink(BackgroundProperty, K.RowOn);
        MouseLeave += (_, _) => Background = Brushes.Transparent;
        MouseLeftButtonDown += (_, e) => { e.Handled = true; CaptureMouse(); };
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var over = IsMouseOver;
            ReleaseMouseCapture();
            if (over) Click?.Invoke();
        };
    }
}

/// <summary>
/// Имя файла, обрезанное посередине: «Снимок экрана 2026…18.00.01.png» —
/// видно и начало, и расширение.
/// </summary>
internal sealed class MiddleText : Decorator
{
    private readonly TextBlock _tb;
    private string _full;

    public MiddleText(string text, double size, FontWeight weight, string brush = K.Text)
    {
        _full = text;
        _tb = Ui.Text(text, size, brush, weight);
        _tb.TextTrimming = TextTrimming.None;
        Child = _tb;
    }

    public string Full
    {
        get => _full;
        set { _full = value; InvalidateMeasure(); }
    }

    protected override Size MeasureOverride(Size c)
    {
        _tb.Text = double.IsInfinity(c.Width) ? _full : Fit(_full, c.Width);
        return base.MeasureOverride(c);
    }

    private double TextWidth(string s)
    {
        var ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(_tb.FontFamily, _tb.FontStyle, _tb.FontWeight, _tb.FontStretch),
            _tb.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return ft.WidthIncludingTrailingWhitespace;
    }

    private string Fit(string s, double max)
    {
        if (s.Length < 4 || TextWidth(s) <= max) return s;
        // Хвост держим с расширением, голову сокращаем.
        int lo = 1, hi = s.Length - 1, best = 1;
        while (lo <= hi)
        {
            int keep = (lo + hi) / 2;
            int tail = Math.Max(1, keep * 2 / 5);
            int head = keep - tail;
            var t = s[..head] + "…" + s[^tail..];
            if (TextWidth(t) <= max) { best = keep; lo = keep + 1; }
            else hi = keep - 1;
        }
        int bt = Math.Max(1, best * 2 / 5);
        return s[..Math.Max(0, best - bt)] + "…" + s[^bt..];
    }
}

/// <summary>Пружина: быстрый выезд с лёгким перелётом, как у полки на macOS.</summary>
internal sealed class SpringEase : EasingFunctionBase
{
    public double Damping { get; set; } = 0.85;
    /// <summary>Сколько «периодов» пружины укладывается в длительность анимации.</summary>
    public double Cycles { get; set; } = 1.4;

    public SpringEase() => EasingMode = EasingMode.EaseIn;

    protected override double EaseInCore(double t)
    {
        if (t >= 1) return 1;
        double z = Damping, w = 2 * Math.PI * Cycles;
        double wd = w * Math.Sqrt(1 - z * z);
        return 1 - Math.Exp(-z * w * t) * (Math.Cos(wd * t) + z * w / wd * Math.Sin(wd * t));
    }

    protected override Freezable CreateInstanceCore() => new SpringEase();
}

internal static class Anim
{
    public static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction In = new CubicEase { EasingMode = EasingMode.EaseIn };
    public static readonly IEasingFunction InOut = new SineEase { EasingMode = EasingMode.EaseInOut };
    public static readonly IEasingFunction Spring = new SpringEase();

    public static void To(IAnimatable target, DependencyProperty prop, double to, double seconds,
                          IEasingFunction? ease = null, Action? done = null)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromSeconds(seconds)) { EasingFunction = ease ?? Out };
        if (done != null) a.Completed += (_, _) => done();
        target.BeginAnimation(prop, a);
    }

    /// <summary>Поставить значение сразу, сбросив анимацию.</summary>
    public static void Set(IAnimatable target, DependencyProperty prop, double value)
    {
        target.BeginAnimation(prop, null);
        ((DependencyObject)target).SetValue(prop, value);
    }
}
