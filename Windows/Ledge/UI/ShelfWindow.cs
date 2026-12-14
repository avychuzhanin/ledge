using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Окно-полка: где стоит, когда выезжает, когда прячется. Выезжает из-за той
/// грани экрана, к которой прижата, и уходит, как только курсор её покинул.
/// </summary>
internal sealed class ShelfWindow : OverlayWindow
{
    private readonly ShelfStore _store;
    private readonly Settings _settings;
    private readonly Placement _place;
    private readonly PeekWindow _peek = new();

    // MARK: вид
    private readonly Grid _root = new();
    private readonly Grid _mover = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly CardFrame _card = new(M.Radius);
    private readonly TranslateTransform _enter = new();
    private readonly TranslateTransform _shake = new();
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll;
    private readonly Grid _emptyView;
    private readonly Path _emptyMark;
    private readonly TextBlock _emptyText;
    private readonly Border _countPill;
    private readonly TextBlock _count;
    private readonly IconButton _expand;
    private readonly TextButton _clear;
    private readonly Border _header;
    private readonly Border _headerHover;
    private readonly Border _grab;
    private readonly Border _grabPill;
    private readonly Dictionary<Guid, ShelfRow> _rows = new();

    // MARK: состояние
    private enum Mode { Hidden, Open }
    private Mode _mode = Mode.Hidden;
    private bool _shown;
    private bool _teasing;
    private bool _targeted;
    private bool _moving;
    private bool _armed;
    private DateTime? _outsideSince;
    private DateTime? _holdUntil;
    private DateTime _lastTease = DateTime.MinValue;
    private ScreenInfo _screen;
    private PointD _moveGrab;
    private DispatcherTimer? _hideTimer;

    /// <summary>Полку просят развернуть в ленту.</summary>
    public event Action? Expand;
    /// <summary>Карандаш: разметить картинку.</summary>
    public event Action<ShelfItem>? Edit;

    public ShelfWindow(ShelfStore store, Settings settings, Placement place)
    {
        _store = store;
        _settings = settings;
        _place = place;
        Title = "Ledge — полка";
        _screen = Screens.UnderCursor();

        // Карточка
        _mover.RenderTransform = new TransformGroup { Children = { _enter, _shake } };
        _mover.Margin = new Thickness(M.Gutter);
        _mover.Children.Add(_card);
        _root.Children.Add(_mover);
        Content = _root;

        var stack = new DockPanel { LastChildFill = true };
        _card.Content = stack;

        // Хваталка как у шторки: за неё полка переезжает куда угодно.
        _grabPill = new Border
        {
            Width = 38,
            Height = 5,
            CornerRadius = new CornerRadius(2.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _grabPill.Ink(Border.BackgroundProperty, K.Grabber);
        _grab = new Border { Height = M.GrabH, Background = Brushes.Transparent, Child = _grabPill, Cursor = Cursors.SizeAll };
        Ui.Tip(_grab, "Потяни — переставишь полку к любой грани экрана");
        _grab.MouseEnter += (_, _) => GrabHot(true);
        _grab.MouseLeave += (_, _) => GrabHot(false);
        _grab.MouseLeftButtonDown += GrabDown;
        _grab.MouseMove += GrabMove;
        _grab.MouseLeftButtonUp += GrabUp;
        _grab.LostMouseCapture += (_, _) => { if (_moving) EndMove(); };
        DockPanel.SetDock(_grab, Dock.Top);
        stack.Children.Add(_grab);

        // Заголовок заодно ручка: потянул — уехали все вещи разом.
        var head = new Grid { Height = M.HeaderH };
        _headerHover = Ui.Rounded(M.InnerRadius, K.RowOn);
        _headerHover.Margin = new Thickness(M.Inset, 0, M.Inset, 0);
        _headerHover.Opacity = 0;
        head.Children.Add(_headerHover);
        var headLine = new DockPanel { Margin = new Thickness(M.Pad, 0, M.Pad - 6, 0) };
        _clear = new TextButton("Очистить");
        _clear.VerticalAlignment = VerticalAlignment.Center;
        Ui.Tip(_clear, "Убрать всё с полки");
        _clear.Click += () => _store.RemoveAll();
        DockPanel.SetDock(_clear, Dock.Right);
        headLine.Children.Add(_clear);
        _expand = new IconButton(G.Expand, 24, 11, brush: K.Text2, round: false) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) };
        Ui.Tip(_expand, "Разложить лентой — вся история, поиск и стопки");
        _expand.Click += () => { Hide(); Expand?.Invoke(); };
        DockPanel.SetDock(_expand, Dock.Right);
        headLine.Children.Add(_expand);
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(Ui.Text("Полка", 13, K.Text, FontWeights.SemiBold));
        _count = Ui.Text("", 11, K.Text2, FontWeights.Medium);
        _count.TextTrimming = TextTrimming.None;
        _countPill = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 0.5, 6, 1.5),
            Margin = new Thickness(7, 1, 0, 0),
            Child = _count,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _countPill.Ink(Border.BackgroundProperty, K.TileHot);
        title.Children.Add(_countPill);
        headLine.Children.Add(title);
        head.Children.Add(headLine);
        _header = new Border { Child = head, Background = Brushes.Transparent };
        Ui.Tip(_header, "Потяни заголовок — заберёшь всё разом");
        _header.MouseEnter += (_, _) => HeaderHot(true);
        _header.MouseLeave += (_, _) => HeaderHot(false);
        _header.MouseLeftButtonDown += HeaderDown;
        _header.MouseMove += HeaderMove;
        _header.MouseLeftButtonUp += (_, _) => { _headerPressed = false; _header.ReleaseMouseCapture(); };
        DockPanel.SetDock(_header, Dock.Top);
        stack.Children.Add(_header);

        // Пусто
        _emptyView = new Grid { Height = M.EmptyH, Background = Brushes.Transparent };
        var emptyStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -8, 0, 0) };
        _emptyMark = new Path
        {
            Data = Ui.MarkGeometry(26, 22),
            StrokeThickness = 1.4,
            Width = 28,
            Height = 24,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 10),
        };
        _emptyMark.SetResourceReference(Shape.StrokeProperty, K.Text2);
        emptyStack.Children.Add(_emptyMark);
        _emptyText = Ui.Text("Перетащи файлы сюда", 12, K.Text2);
        _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
        emptyStack.Children.Add(_emptyText);
        _emptyView.Children.Add(emptyStack);

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _list,
            Focusable = false,
            PanningMode = PanningMode.VerticalOnly,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var body = new Grid();
        body.Children.Add(_emptyView);
        body.Children.Add(_scroll);
        stack.Children.Add(body);

        // Бросили на карточку
        _card.AllowDrop = true;
        _card.DragEnter += CardDragOver;
        _card.DragOver += CardDragOver;
        _card.DragLeave += CardDragLeave;
        _card.Drop += DropIn;

        _store.Changed += () => Dispatcher.BeginInvoke(StoreChanged);
        Rebuild();
        Refresh();
    }

    // MARK: снаружи

    /// <summary>Полка на экране по-настоящему: окно выведено и карточка проявлена.</summary>
    public bool ReallyShown => _mode == Mode.Open && IsVisible && _shown && !_teasing;

    public bool IsOpen => _mode == Mode.Open;

    /// <summary>Поменялись настройки — показать или спрятать кнопку ленты.</summary>
    public void Refresh()
    {
        _expand.Visibility = _settings.WideMode ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Каждые 40 мс: где курсор и зажата ли кнопка мыши. Касание грани
    /// выводит полку, уход курсора — прячет.
    /// </summary>
    public void Tick(PointD p, bool buttonDown)
    {
        if (buttonDown != _armed)
        {
            _armed = buttonDown;
            if (!buttonDown) DragEnded();
        }

        var s = Screens.At(p);
        var rows = _store.Items.Count;
        if (_place.HotContains(s, p, rows))
        {
            // из «краешка» тоже разворачиваемся целиком; и если полка на другом мониторе — тоже
            if (!ReallyShown || s.Bounds != _screen.Bounds) Open(s);
        }
        else if (_mode == Mode.Hidden && _place.HomeContains(s, p) && !_place.IsAtHome(s))
        {
            // Рука пошла в привычное место, а полка теперь в другом: высовываем
            // краешек там, где она лежит, и качаем — «привет, я тут».
            Tease(s);
        }
        Watch(p);
    }

    public void Open() => Open(Screens.UnderCursor());

    private void Open(ScreenInfo s)
    {
        _hideTimer?.Stop();
        var fresh = _mode == Mode.Hidden || !IsVisible || s.Bounds != _screen.Bounds;
        _screen = s;
        _teasing = false;
        _holdUntil = null;
        _mode = Mode.Open;
        _mover.IsHitTestVisible = true;
        Apply();
        if (fresh && !_shown) ResetOffscreen();
        ShowHere();
        Shown(true);
    }

    public new void Hide()
    {
        if (_mode == Mode.Hidden) return;
        _mode = Mode.Hidden;
        _teasing = false;
        _outsideSince = null;
        _peek.Hide();
        Shown(false);
        _hideTimer?.Stop();
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.17) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer?.Stop();
            if (_mode == Mode.Hidden) base.Hide();
        };
        _hideTimer.Start();
    }

    /// <summary>
    /// Пункт «Показать полку». Курсор в этот момент в трее, далеко от полки, —
    /// без придержки она пряталась бы сразу. Держим, пока до неё не доберутся.
    /// </summary>
    public void Toggle()
    {
        if (ReallyShown) { Hide(); return; }
        Open(_mode == Mode.Open ? _screen : Screens.UnderCursor());
        _holdUntil = DateTime.Now.AddSeconds(4);
    }

    /// <summary>Показать полку и подержать её на экране (прилетел скриншот).</summary>
    public void Flash(double seconds = 2.6)
    {
        Open(_mode == Mode.Open ? _screen : Screens.UnderCursor());
        _holdUntil = DateTime.Now.AddSeconds(seconds);
    }

    public void ResetPlacement()
    {
        _place.Reset();
        if (_mode == Mode.Open) Apply(); else Open();
    }

    // MARK: показ

    private void Shown(bool on)
    {
        _shown = on;
        var (ax, ay) = Placement.Away(_place.Edge, M.CardW, M.CardHeight(_store.Items.Count));
        if (on)
        {
            Anim.To(_enter, TranslateTransform.XProperty, 0, 0.42, Anim.Spring);
            Anim.To(_enter, TranslateTransform.YProperty, 0, 0.42, Anim.Spring);
            Anim.To(_mover, OpacityProperty, 1, 0.12);
        }
        else
        {
            Anim.To(_enter, TranslateTransform.XProperty, ax, 0.15, Anim.In);
            Anim.To(_enter, TranslateTransform.YProperty, ay, 0.15, Anim.In);
            Anim.To(_mover, OpacityProperty, 0, 0.15, Anim.In);
            _headerHover.Opacity = 0;
            foreach (var r in _rows.Values) r.Hot(false);
        }
    }

    /// <summary>Карточку — за грань, чтобы выехать оттуда.</summary>
    private void ResetOffscreen()
    {
        var (ax, ay) = Placement.Away(_place.Edge, M.CardW, M.CardHeight(_store.Items.Count));
        Anim.Set(_enter, TranslateTransform.XProperty, ax);
        Anim.Set(_enter, TranslateTransform.YProperty, ay);
        Anim.Set(_mover, OpacityProperty, 0);
        Anim.Set(_shake, TranslateTransform.XProperty, 0);
        Anim.Set(_shake, TranslateTransform.YProperty, 0);
    }

    /// <summary>Показать только краешек полки на её грани и качнуть им.</summary>
    private void Tease(ScreenInfo s)
    {
        var now = DateTime.Now;
        if ((now - _lastTease).TotalSeconds < 2.5) return;
        _lastTease = now;

        _hideTimer?.Stop();
        _screen = s;
        _mode = Mode.Open;
        _teasing = true;
        _shown = true;
        _mover.IsHitTestVisible = false;
        Apply();
        ResetOffscreen();
        ShowHere();
        var (tx, ty) = _place.TeaseOffset(s, _store.Items.Count);
        Anim.To(_enter, TranslateTransform.XProperty, tx, 0.36, Anim.Spring);
        Anim.To(_enter, TranslateTransform.YProperty, ty, 0.36, Anim.Spring);
        Anim.To(_mover, OpacityProperty, 1, 0.12);
        _holdUntil = now.AddSeconds(1.6);

        After(0.26, () => { if (_teasing) Shake(); });
        After(1.5, () =>
        {
            if (!_teasing) return;
            _teasing = false;
            _holdUntil = null;
            Hide();
        });
    }

    /// <summary>Качнуть карточку поперёк её грани — первый рывок наружу, из-за края.</summary>
    private void Shake()
    {
        var (ox, oy) = _place.Edge switch
        {
            ShelfEdge.Left => (1.0, 0.0),
            ShelfEdge.Right => (-1.0, 0.0),
            ShelfEdge.Top => (0.0, 1.0),
            _ => (0.0, -1.0),
        };
        double[] amps = { 13, -9, 6, -3, 0 };
        var prop = ox != 0 ? TranslateTransform.XProperty : TranslateTransform.YProperty;
        var k = ox != 0 ? ox : oy;
        var a = new DoubleAnimationUsingKeyFrames();
        for (int i = 0; i < amps.Length; i++)
            a.KeyFrames.Add(new EasingDoubleKeyFrame(amps[i] * k, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.085 * (i + 1))),
                                                     Anim.InOut));
        _shake.BeginAnimation(prop, a);
    }

    private void After(double seconds, Action a)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    // MARK: геометрия

    private void Apply()
    {
        var rows = _store.Items.Count;
        var frame = _place.WindowFrame(_screen, rows);
        _card.Width = M.CardW;
        _card.Height = M.CardHeight(rows);
        Wnd.Place(this, frame);
        ClipToScreen(_root, frame, _screen);
        ShelfRow.MaxScale = Math.Max(ShelfRow.MaxScale, _screen.Scale);
    }

    // MARK: указатель

    private bool PointerInside(PointD p)
    {
        if (_place.LiveRect(_screen, _store.Items.Count).Contains(p)) return true;
        return _peek.IsVisible && _peek.CardFrame.Inflate(10, 10).Contains(p);
    }

    private void Watch(PointD p)
    {
        if (_mode != Mode.Open) return;
        var inside = PointerInside(p);
        var now = DateTime.Now;
        // Добрались курсором до полки — придержка больше не нужна.
        if (inside && !_teasing) _holdUntil = null;
        if (_holdUntil is { } hold && now < hold) { _outsideSince = null; return; }
        if (inside || _armed || _targeted || _moving)
        {
            _outsideSince = null;
            return;
        }
        if (_outsideSince is { } since)
        {
            if ((now - since).TotalSeconds > 0.25) Hide();
        }
        else _outsideSince = now;
    }

    /// <summary>Кнопку мыши отпустили: перетаскивание (если было) кончилось.</summary>
    private void DragEnded()
    {
        After(0.35, () =>
        {
            if (_armed) return;
            if (_targeted) Target(false);
        });
    }

    // MARK: перестановка

    private void GrabHot(bool on)
    {
        var hot = on || _moving;
        _grabPill.Width = hot ? 46 : 38;
        _grabPill.Ink(Border.BackgroundProperty, hot ? K.GrabOn : K.Grabber);
    }

    private void GrabDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _moving = true;
        _peek.Hide();
        var c = Screens.Cursor();
        var f = Wnd.Frame(this);
        _moveGrab = new PointD(c.X - f.X, c.Y - f.Y);
        _grab.CaptureMouse();
        GrabHot(true);
    }

    private void GrabMove(object sender, MouseEventArgs e)
    {
        if (!_moving) return;
        var c = Screens.Cursor();
        var s = Screens.At(c);
        _screen = s;
        var frame = _place.Snap(s, new PointD(c.X - _moveGrab.X, c.Y - _moveGrab.Y), _store.Items.Count);
        Wnd.Place(this, frame);
        ClipToScreen(_root, frame, s);
    }

    private void GrabUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _grab.ReleaseMouseCapture();
        if (_moving) EndMove();
    }

    private void EndMove()
    {
        _moving = false;
        _outsideSince = null;
        GrabHot(_grab.IsMouseOver);
        Apply();
    }

    // MARK: заголовок — забрать всё разом

    private bool _headerPressed;
    private Point _headerDown;

    private void HeaderHot(bool on) =>
        _headerHover.Opacity = on && _store.Items.Count > 0 && !_teasing ? 1 : 0;

    private void HeaderDown(object sender, MouseButtonEventArgs e)
    {
        if (_store.Items.Count == 0) return;
        e.Handled = true;
        _headerPressed = true;
        _headerDown = e.GetPosition(_header);
        _header.CaptureMouse();
    }

    private void HeaderMove(object sender, MouseEventArgs e)
    {
        if (!_headerPressed || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(_header);
        if (Math.Abs(p.X - _headerDown.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(p.Y - _headerDown.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _headerPressed = false;
        _header.ReleaseMouseCapture();
        HeaderHot(false);
        var all = _store.Items.ToList();
        var (done, moved) = DragOut.Run(all, _screen.Scale);
        if (done && _settings.ShouldRemoveAfterDrag(moved)) _store.Remove(all.Select(i => i.Id));
    }

    // MARK: перетаскивание внутрь

    private void CardDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DragOut.IsInternal || _teasing || !Ingest.CanAccept(e.Data))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        // Полка только запоминает, где вещь лежит, — никогда не просим источник её переносить.
        e.Effects = (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy
                  : (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link
                  : DragDropEffects.None;
        if (e.Effects != DragDropEffects.None) Target(true);
    }

    private void CardDragLeave(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var p = e.GetPosition(_card);
        if (p.X >= 0 && p.Y >= 0 && p.X < _card.ActualWidth && p.Y < _card.ActualHeight) return;
        Target(false);
    }

    private void DropIn(object sender, DragEventArgs e)
    {
        e.Handled = true;
        Target(false);
        if (DragOut.IsInternal) { e.Effects = DragDropEffects.None; return; }
        try
        {
            var items = Ingest.Items(e.Data, _store);
            if (items.Count == 0) { e.Effects = DragDropEffects.None; return; }
            _store.Add(items);
            e.Effects = DragDropEffects.Copy;
        }
        catch (Exception ex)
        {
            Log.Write("drop: " + ex.Message);
            e.Effects = DragDropEffects.None;
        }
    }

    private void Target(bool on)
    {
        if (_targeted == on) return;
        _targeted = on;
        _card.Target(on);
        _emptyText.Text = on ? "Отпускай" : "Перетащи файлы сюда";
        _emptyMark.SetResourceReference(Shape.StrokeProperty, on ? K.Accent : K.Text2);
        if (on) _emptyMark.SetResourceReference(Shape.FillProperty, K.AccentSoft);
        else _emptyMark.ClearValue(Shape.FillProperty);
    }

    // MARK: строки

    private void StoreChanged()
    {
        Rebuild();
        if (_mode == Mode.Open && !_moving) Apply();
        if (_peek.IsVisible && _peek.Current is { } id && _store.Find(id) == null) _peek.Hide();
    }

    private void Rebuild()
    {
        var items = _store.Items;
        var keep = new HashSet<Guid>(items.Select(i => i.Id));
        foreach (var gone in _rows.Keys.Where(k => !keep.Contains(k)).ToList()) _rows.Remove(gone);

        _list.Children.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (_rows.TryGetValue(item.Id, out var row)) row.Fill(item);
            else
            {
                row = new ShelfRow(item);
                row.Removing += r => _store.Remove(r.Item.Id);
                row.Editing += r => { _peek.Hide(); Hide(); Edit?.Invoke(r.Item); };
                row.Peeking += r => PeekAt(r.Item);
                row.Opening += r => OpenItem(r.Item);
                row.Dragging += r => DragRow(r.Item);
                _rows[item.Id] = row;
            }
            row.IsLast = i == items.Count - 1;
            _list.Children.Add(row);
        }

        var n = items.Count;
        _emptyView.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        _scroll.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        _scroll.Height = Math.Min(n, M.MaxRows) * M.RowH;
        _countPill.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        _clear.Visibility = n == 0 ? Visibility.Collapsed : Visibility.Visible;
        _count.Text = n.ToString();
        _card.Height = M.CardHeight(n);
    }

    private void DragRow(ShelfItem item)
    {
        _peek.Hide();
        var (done, moved) = DragOut.Run(new[] { item }, _screen.Scale);
        if (done && _settings.ShouldRemoveAfterDrag(moved)) _store.Remove(item.Id);
    }

    /// <summary>Двойной клик: файл открываем, текст кладём в буфер — открывать нечего.</summary>
    private void OpenItem(ShelfItem item)
    {
        if (item.Text != null) Paster.CopyText(item.Text);
        else if (item.Path != null) Launch.Open(item.Path);
    }

    private void PeekAt(ShelfItem item)
    {
        if (_teasing || _mode != Mode.Open) return;
        var g = Math.Round(M.Gutter * _screen.Scale);
        var card = Wnd.Frame(this).Inflate(-g, -g);
        _peek.Toggle(item, card, _screen);
    }

    /// <summary>Отладка: держать полку открытой.</summary>
    public void Pin() { Open(); _holdUntil = DateTime.MaxValue; }
}
