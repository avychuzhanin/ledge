using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Прозрачное окно поверх всех, без кнопки на панели задач. Не забирает фокус:
/// пока тащишь файл из программы, она остаётся активной.
/// </summary>
internal class OverlayWindow : Window
{
    public OverlayWindow(bool noActivate = true)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = Theme.Font;
        Width = 10;
        Height = 10;
        Left = -32000;
        Top = -32000;
        SourceInitialized += (_, _) => Wnd.MakeTool(this, noActivate);
    }

    public IntPtr Handle => Wnd.Handle(this);

    /// <summary>Вывести на экран, не трогая фокус, и поднять наверх.</summary>
    public void ShowHere()
    {
        Wnd.MoveToCurrentDesktop(this);
        if (!IsVisible) Show();
        Wnd.BringTop(this);
    }

    /// <summary>
    /// Обрезать содержимое по монитору: торчащий край полки не должен
    /// перелезать на соседний экран.
    /// </summary>
    public static void ClipToScreen(FrameworkElement root, RectD frame, ScreenInfo s)
    {
        var b = s.Bounds;
        var l = Math.Max(frame.Left, b.Left);
        var t = Math.Max(frame.Top, b.Top);
        var r = Math.Min(frame.Right, b.Right);
        var bt = Math.Min(frame.Bottom, b.Bottom);
        if (r <= l || bt <= t) { root.Clip = null; return; }
        var k = s.Scale;
        root.Clip = new RectangleGeometry(new Rect((l - frame.Left) / k, (t - frame.Top) / k, (r - l) / k, (bt - t) / k));
    }
}

/// <summary>
/// Карточка с тенью. Тень рисуется отдельным слоем позади: эффект на самой
/// карточке размывал бы и текст.
/// </summary>
internal sealed class CardFrame : Grid
{
    public readonly Border Shadow;
    public readonly Border Body;
    public readonly Border Tint;
    public readonly Border Edge;

    public CardFrame(double radius, string fill = K.Card)
    {
        Shadow = Ui.Rounded(radius, fill);
        Shadow.Effect = Theme.CardShadow();
        Body = Ui.Rounded(radius, fill);
        Body.ClipToBounds = true;
        Tint = Ui.Rounded(radius, K.AccentTint);
        Tint.Opacity = 0;
        Tint.IsHitTestVisible = false;
        Edge = Ui.Rounded(radius);
        Edge.BorderThickness = new Thickness(1);
        Edge.Ink(Border.BorderBrushProperty, K.CardBorder);
        Edge.IsHitTestVisible = false;
        Children.Add(Shadow);
        Children.Add(Body);
        Children.Add(Tint);
        Children.Add(Edge);
        Theme.Changed += () => Shadow.Effect = Theme.CardShadow();
    }

    public UIElement? Content
    {
        get => Body.Child;
        set => Body.Child = value;
    }

    /// <summary>Подсветка «отпускай сюда».</summary>
    public void Target(bool on)
    {
        Anim.To(Tint, OpacityProperty, on ? 1 : 0, 0.15);
        Edge.BorderThickness = new Thickness(on ? 1.5 : 1);
        Edge.Ink(Border.BorderBrushProperty, on ? K.Accent : K.CardBorder);
    }
}
