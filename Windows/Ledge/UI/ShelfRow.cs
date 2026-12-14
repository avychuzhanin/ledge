using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Строка полки: превью, имя, подпись. Тянешь — вещь уезжает настоящим
/// системным перетаскиванием; клик — быстрое превью; двойной — открыть.
/// </summary>
internal sealed class ShelfRow : Grid
{
    public ShelfItem Item { get; private set; }

    public event Action<ShelfRow>? Removing;
    public event Action<ShelfRow>? Editing;
    public event Action<ShelfRow>? Peeking;
    public event Action<ShelfRow>? Opening;
    public event Action<ShelfRow>? Dragging;

    private readonly Border _hover;
    private readonly Image _thumb = new() { Stretch = Stretch.Uniform };
    private readonly Border _thumbBox;
    private readonly ContentControl _title = new() { Focusable = false, IsTabStop = false };
    private readonly TextBlock _sub;
    private readonly IconButton _edit;
    private readonly IconButton _remove;
    private readonly Rectangle _line;

    private Point _down;
    private bool _pressed;
    private DispatcherTimer? _click;

    public ShelfRow(ShelfItem item)
    {
        Item = item;
        Width = M.CardW;
        Height = M.RowH;
        Background = Brushes.Transparent;

        _hover = Ui.Rounded(M.InnerRadius, K.RowOn);
        _hover.Margin = new Thickness(M.Inset, 0, M.Inset, 0);
        _hover.Opacity = 0;
        Children.Add(_hover);

        var line = new DockPanel { Margin = new Thickness(M.Pad, 0, M.Pad - 4, 0), LastChildFill = true };

        _thumbBox = new Border
        {
            Width = M.Thumb,
            Height = M.Thumb,
            CornerRadius = new CornerRadius(7),
            ClipToBounds = true,
            Child = _thumb,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _thumb.Clip = new RectangleGeometry(new Rect(0, 0, M.Thumb, M.Thumb), 7, 7);
        DockPanel.SetDock(_thumbBox, Dock.Left);
        line.Children.Add(_thumbBox);

        _remove = new IconButton(G.Close, 24, 10) { VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        Ui.Tip(_remove, "Убрать с полки");
        _remove.Click += () => Removing?.Invoke(this);
        DockPanel.SetDock(_remove, Dock.Right);
        line.Children.Add(_remove);

        _edit = new IconButton(G.Edit, 24, 12) { VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        Ui.Tip(_edit, "Разметить: стрелки, рамки, замазка");
        _edit.Click += () => Editing?.Invoke(this);
        DockPanel.SetDock(_edit, Dock.Right);
        line.Children.Add(_edit);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 1) };
        texts.Children.Add(_title);
        _sub = Ui.Text("", 11, K.Text2);
        _sub.Margin = new Thickness(0, 1, 0, 0);
        texts.Children.Add(_sub);
        line.Children.Add(texts);
        Children.Add(line);

        _line = new Rectangle
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(M.TextInset, 0, 0, 0),
            IsHitTestVisible = false,
        };
        _line.SetResourceReference(Shape.FillProperty, K.Hairline);
        Children.Add(_line);

        MouseEnter += (_, _) => Hot(true);
        MouseLeave += (_, _) => Hot(false);
        Fill(item);
    }

    /// <summary>Вещь та же, но могла поменяться (переименовали, разметили).</summary>
    public void Fill(ShelfItem item)
    {
        var same = Item.Id == item.Id && Item.Path == item.Path;
        Item = item;
        if (item.Text != null)
        {
            var t = Ui.Text(item.Name, 13, K.Text, FontWeights.Medium);
            _title.Content = t;
        }
        else
        {
            _title.Content = new MiddleText(item.Name, 13, FontWeights.Medium);
        }
        _sub.Text = item.Subtitle;
        _edit.Visibility = item.IsImage ? Visibility.Visible : Visibility.Collapsed;
        if (!same || _thumb.Source == null) LoadThumb();
    }

    public bool IsLast
    {
        set => _line.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void LoadThumb()
    {
        var item = Item;
        if (item.Text != null)
        {
            _thumb.Source = TextCard.Image(item.Text);
            _thumbBox.Background = null;
            return;
        }
        _thumbBox.Ink(Border.BackgroundProperty, K.Tile);
        if (item.Path == null) return;
        var px = ThumbPx;
        _thumb.Source = Thumbs.Cached(item.Path, px);
        if (_thumb.Source != null) { _thumbBox.Background = null; return; }
        var img = await Thumbs.Get(item.Path, px);
        if (Item.Id != item.Id) return;
        _thumb.Source = img;
        if (img != null) _thumbBox.Background = null;
    }

    /// <summary>Превью строим с запасом под масштаб экрана.</summary>
    public static int ThumbPx => (int)Math.Ceiling(M.Thumb * Math.Max(2, MaxScale));

    public static double MaxScale = 2;

    public void Hot(bool on)
    {
        on = on && IsMouseOver;
        _hover.Opacity = on ? 1 : 0;
        _edit.Opacity = on ? 1 : 0;
        _remove.Opacity = on ? 1 : 0;
    }

    // MARK: мышь

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount >= 2)
        {
            _click?.Stop();
            _click = null;
            _pressed = false;
            Opening?.Invoke(this);
            return;
        }
        _down = e.GetPosition(this);
        _pressed = true;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _down.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(p.Y - _down.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = false;
        ReleaseMouseCapture();
        _click?.Stop();
        _click = null;
        Dragging?.Invoke(this);
        Hot(false);
    }

    /// <summary>
    /// Одиночный клик — быстрое превью. Ждём интервал двойного клика,
    /// чтобы не показать превью перед открытием файла.
    /// </summary>
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_pressed) return;
        _pressed = false;
        ReleaseMouseCapture();
        _click?.Stop();
        _click = new DispatcherTimer { Interval = Ui.DoubleClick };
        _click.Tick += (_, _) =>
        {
            _click?.Stop();
            _click = null;
            Peeking?.Invoke(this);
        };
        _click.Start();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _pressed = false;
    }
}
