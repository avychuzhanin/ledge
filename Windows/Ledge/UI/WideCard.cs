using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Карточка вещи в ленте. Слева — корешок цвета стопки: вещи стоят на полке
/// корешками наружу, по корешку и видно, откуда она.
/// </summary>
internal sealed class WideCard : Grid
{
    public ShelfItem Item { get; private set; }

    /// <summary>Нажали: с Ctrl — добавить к выбранным, без — выбрать только эту.</summary>
    public event Action<WideCard, bool>? Down;
    public event Action<WideCard>? Opening;
    public event Action<WideCard>? Dragging;

    private readonly Border _bg;
    private readonly Border _edge;
    private readonly Rectangle _spine;
    private readonly Grid _content;
    private readonly TextBlock _title;
    private readonly ContentControl _source = new() { Focusable = false, IsTabStop = false, Width = 13, Height = 13 };
    private readonly Border _preview = new() { ClipToBounds = true };
    private readonly TextBlock _measure;
    private readonly TextBlock _when;
    private readonly Border _badge;
    private readonly TextBlock _badgeText;

    private bool _picked;
    private bool _hot;
    private Point _down;
    private bool _pressed;
    private uint? _tint;

    public WideCard(ShelfItem item, double height)
    {
        Item = item;
        Width = W.CardW;
        Height = height;
        ClipToBounds = false;

        _bg = Ui.Rounded(W.CardRadius, K.Tile);
        Children.Add(_bg);

        _content = new Grid { ClipToBounds = true };
        _content.Clip = new RectangleGeometry(new Rect(0, 0, W.CardW, height), W.CardRadius, W.CardRadius);
        _content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(W.HeadH) });
        _content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(W.FootH) });
        Children.Add(_content);

        _spine = new Rectangle { Width = W.Spine, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        Grid.SetRowSpan(_spine, 3);
        _content.Children.Add(_spine);

        var head = new DockPanel { Margin = new Thickness(10, 0, 10, 0) };
        DockPanel.SetDock(_source, Dock.Right);
        _source.VerticalAlignment = VerticalAlignment.Center;
        _source.Margin = new Thickness(6, 0, 0, 0);
        head.Children.Add(_source);
        _title = Ui.Text("", 12, K.Text, FontWeights.Medium);
        head.Children.Add(_title);
        _content.Children.Add(head);

        Grid.SetRow(_preview, 1);
        _content.Children.Add(_preview);

        var foot = new DockPanel { Margin = new Thickness(10, 0, 10, 0) };
        _when = Ui.Text("", 10.5, K.Text2);
        DockPanel.SetDock(_when, Dock.Right);
        foot.Children.Add(_when);
        _measure = Ui.Text("", 10.5, K.Text2);
        foot.Children.Add(_measure);
        Grid.SetRow(foot, 2);
        _content.Children.Add(foot);

        _edge = Ui.Rounded(W.CardRadius);
        _edge.BorderThickness = new Thickness(1);
        _edge.Ink(Border.BorderBrushProperty, K.Hairline);
        _edge.IsHitTestVisible = false;
        Children.Add(_edge);

        // Номер для быстрой вставки: проступает, пока держишь Ctrl.
        _badgeText = Ui.Text("", 11, K.Text, FontWeights.SemiBold);
        _badgeText.HorizontalAlignment = HorizontalAlignment.Center;
        _badgeText.TextTrimming = TextTrimming.None;
        _badge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 6, 6),
            Child = _badgeText,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        _badge.Ink(Border.BackgroundProperty, K.MenuBg);
        _badge.Ink(Border.BorderBrushProperty, K.CardBorder);
        Children.Add(_badge);

        Background = Brushes.Transparent;
        MouseEnter += (_, _) => { _hot = true; Paint(); };
        MouseLeave += (_, _) => { _hot = false; Paint(); };
        Fill(item, null, true);
    }

    public void Fill(ShelfItem item, uint? tint, bool force = false)
    {
        var changed = force || item.Id != Item.Id || item.Path != Item.Path || item.Text != Item.Text;
        Item = item;
        _tint = tint;
        if (tint is { } c)
        {
            _spine.Fill = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
            _spine.Visibility = Visibility.Visible;
        }
        else _spine.Visibility = Visibility.Collapsed;
        var inset = tint == null ? 0 : W.Spine;
        ((FrameworkElement)_content.Children[1]).Margin = new Thickness(10 + inset, 0, 10, 0);
        ((FrameworkElement)_content.Children[3]).Margin = new Thickness(10 + inset, 0, 10, 0);
        _preview.Margin = new Thickness(inset, 0, 0, 0);

        _title.Text = Title(item);
        _measure.Text = item.Measure;
        _when.Text = item.WhenLabel(DateTime.UtcNow);
        Source(item);
        if (changed) Preview(item);
    }

    /// <summary>Подпись «когда» стареет сама — обновляем при каждом показе ленты.</summary>
    public void Tick() => _when.Text = Item.WhenLabel(DateTime.UtcNow);

    /// <summary>
    /// У файла в шапке имя, у текста — откуда он приехал: сам текст и так
    /// виден в карточке, дублировать его строкой выше незачем.
    /// </summary>
    private static string Title(ShelfItem item)
    {
        if (!item.IsText) return item.Name;
        if (item.AppId != null && Apps.Name(item.AppId) is { } app) return app;
        return item.Source == ShelfSource.Shot ? "Снимок" : "Текст";
    }

    /// <summary>Откуда приехало: значок программы или камера у снимков экрана.</summary>
    private async void Source(ShelfItem item)
    {
        _source.Content = null;
        _source.ToolTip = null;
        if (item.AppId is { } exe)
        {
            var px = (int)Math.Ceiling(13 * Math.Max(2, ShelfRow.MaxScale));
            var icon = Apps.CachedIcon(exe, px) ?? await Apps.Icon(exe, px);
            if (Item.Id != item.Id || icon == null) return;
            _source.Content = new Image { Source = icon, Width = 13, Height = 13 };
            _source.ToolTip = Apps.Name(exe) ?? System.IO.Path.GetFileNameWithoutExtension(exe);
        }
        else if (item.Source == ShelfSource.Shot)
        {
            _source.Content = Ui.Glyph(G.Camera, 11);
            _source.ToolTip = "Снимок экрана";
        }
    }

    private async void Preview(ShelfItem item)
    {
        switch (item.Kind)
        {
            case ShelfKind.Text:
            {
                var t = Ui.Text(item.Text ?? "", 11.5, K.Text);
                t.TextWrapping = TextWrapping.Wrap;
                t.TextTrimming = TextTrimming.None;
                t.VerticalAlignment = VerticalAlignment.Top;
                t.LineHeight = 15;
                t.Margin = new Thickness(10, 2, 10, 0);
                t.Opacity = 0.88;
                // Длинный текст не обрывается по-живому, а тает к нижнему краю.
                t.OpacityMask = new LinearGradientBrush(new GradientStopCollection
                {
                    new(Colors.Black, 0), new(Colors.Black, 0.86), new(Colors.Transparent, 1),
                }, 90);
                _preview.Child = t;
                return;
            }
            case ShelfKind.Link:
            {
                var s = new StackPanel { Margin = new Thickness(10, 4, 10, 0) };
                var g = Ui.Glyph(G.Link, 16, K.Accent);
                g.HorizontalAlignment = HorizontalAlignment.Left;
                s.Children.Add(g);
                var a = Ui.Text(item.LinkAddress ?? item.Name, 11, K.Text2);
                a.TextWrapping = TextWrapping.Wrap;
                a.MaxHeight = 15 * 4;
                a.Margin = new Thickness(0, 6, 0, 0);
                s.Children.Add(a);
                _preview.Child = s;
                return;
            }
        }

        _preview.Ink(Border.BackgroundProperty, K.Tile);
        _preview.Child = null;
        if (item.Path == null) return;
        var px = (int)Math.Ceiling(Math.Max(W.CardW, W.BandCardH) * Math.Max(1.5, ShelfRow.MaxScale));
        var img = Thumbs.Cached(item.Path, px) ?? await Thumbs.Get(item.Path, px);
        if (Item.Id != item.Id) return;
        if (img == null)
        {
            img = Thumbs.Cached(item.Path, 96, iconOnly: true) ?? await Thumbs.Get(item.Path, 96, iconOnly: true);
            if (Item.Id != item.Id || img == null) return;
        }
        var isImage = item.Kind == ShelfKind.Image;
        var view = new Image
        {
            Source = img,
            Stretch = isImage ? Stretch.UniformToFill : Stretch.Uniform,
            Margin = new Thickness(isImage ? 0 : 12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (!isImage && img.PixelWidth < 160)
        {
            view.Stretch = Stretch.None;
        }
        RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
        _preview.Background = isImage ? null : _preview.Background;
        _preview.Child = view;
    }

    public bool Picked
    {
        get => _picked;
        set { if (_picked == value) return; _picked = value; Paint(); }
    }

    public int? Number
    {
        set
        {
            _badge.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
            _badgeText.Text = value?.ToString() ?? "";
        }
    }

    private void Paint()
    {
        _bg.Ink(Border.BackgroundProperty, _picked ? K.TilePicked : _hot ? K.TileHot : K.Tile);
        _edge.BorderThickness = new Thickness(_picked ? 2 : 1);
        _edge.Ink(Border.BorderBrushProperty, _picked ? K.Accent : K.Hairline);
    }

    // MARK: мышь

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount >= 2)
        {
            _pressed = false;
            Opening?.Invoke(this);
            return;
        }
        Down?.Invoke(this, Ui.Ctrl);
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
        Dragging?.Invoke(this);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        _pressed = false;
        ReleaseMouseCapture();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (!_picked) Down?.Invoke(this, false);
        base.OnMouseRightButtonDown(e);
    }
}
