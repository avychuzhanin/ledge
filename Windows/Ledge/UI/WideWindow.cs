using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Расширенный режим: широкая лента карточек вдоль той грани, где стоит полка.
/// У боковых граней — колонка в два ряда, у верхней и нижней — лента.
/// Вся история буфера, поиск, стопки и вставка с клавиш.
/// </summary>
internal sealed class WideWindow : OverlayWindow
{
    private readonly ShelfStore _store;
    private readonly BoardStore _boards;
    private readonly Settings _settings;
    private readonly Placement _place;

    // MARK: состояние
    private bool _shown;
    private ShelfEdge _edge = ShelfEdge.Left;
    private ScreenInfo _screen;
    private string _query = "";
    private Guid? _board;
    private KindFilter _filter = KindFilter.All;
    private Guid? _cursor;
    private readonly List<Guid> _picked = new();
    private bool _quick;
    private ShelfItem? _peekItem;
    private bool _keys;
    private Guid? _renaming;
    private IntPtr _backTo;
    private double _wDip, _hDip;
    private DispatcherTimer? _hideTimer;

    private bool Lane => !_edge.IsVertical();

    // MARK: вид
    private readonly Grid _root = new();
    private readonly Grid _mover = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TranslateTransform _enter = new();
    private readonly CardFrame _card = new(M.Radius);
    private readonly Grid _panel = new();
    private readonly Border _barHost = new();
    private readonly Border _searchBox;
    private readonly TextBox _search;
    private readonly TextBlock _searchHint;
    private readonly IconButton _searchClear;
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScrollViewer _chipScroll;
    private readonly IconButton _more;
    private readonly IconButton _collapse;
    private readonly Grid _deck = new() { Background = Brushes.Transparent };
    private readonly ScrollViewer _scroll;
    private readonly CardPanel _cardsPanel = new();
    private readonly StackPanel _empty;
    private readonly TextBlock _emptyGlyph;
    private readonly TextBlock _emptyText;
    private readonly Grid _overlay = new() { Visibility = Visibility.Collapsed };
    private readonly Border _overlayBox = new();
    private MediaElement? _media;
    private readonly Dictionary<Guid, WideCard> _cards = new();
    private List<ShelfItem> _visible = new();

    /// <summary>Разметка картинки живёт у приложения — зовём её оттуда.</summary>
    public event Action<ShelfItem>? Markup;
    /// <summary>Лента открылась — полке на экране делать нечего.</summary>
    public event Action? Opening;

    public WideWindow(ShelfStore store, BoardStore boards, Settings settings, Placement place) : base(noActivate: false)
    {
        _store = store;
        _boards = boards;
        _settings = settings;
        _place = place;
        Title = "Ledge — лента";
        _screen = Screens.UnderCursor();

        _mover.RenderTransform = _enter;
        _mover.Margin = new Thickness(M.Gutter);
        _mover.Children.Add(_card);
        _root.Children.Add(_mover);
        Content = _root;
        _card.Content = _panel;

        // Поиск
        var searchLine = new DockPanel { Margin = new Thickness(9, 0, 3, 0) };
        var glass = Ui.Glyph(G.Search, 11);
        glass.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(glass, Dock.Left);
        searchLine.Children.Add(glass);
        _searchClear = new IconButton(G.Close, 20, 8) { Visibility = Visibility.Collapsed };
        Ui.Tip(_searchClear, "Очистить поиск");
        _searchClear.Click += () => { _search!.Text = ""; _search.Focus(); };
        DockPanel.SetDock(_searchClear, Dock.Right);
        searchLine.Children.Add(_searchClear);
        _search = new TextBox
        {
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontSize = 12,
            FontFamily = Theme.Font,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
        };
        _search.SetResourceReference(Control.ForegroundProperty, K.Text);
        _search.SetResourceReference(TextBoxBase.CaretBrushProperty, K.Text);
        _search.SetResourceReference(TextBoxBase.SelectionBrushProperty, K.Accent);
        _search.TextChanged += (_, _) => Query(_search.Text);
        _searchHint = Ui.Text("Найти", 12, K.Text3);
        _searchHint.IsHitTestVisible = false;
        var searchStack = new Grid { Children = { _searchHint, _search } };
        searchLine.Children.Add(searchStack);
        _searchBox = new Border
        {
            Width = 176,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            BorderThickness = new Thickness(1),
            Child = searchLine,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.IBeam,
        };
        _searchBox.Ink(Border.BackgroundProperty, K.Field);
        _searchBox.Ink(Border.BorderBrushProperty, K.FieldBorder);
        _searchBox.MouseLeftButtonDown += (_, _) => _search.Focus();

        _chipScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _chips,
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _chipScroll.PreviewMouseWheel += (_, e) =>
        {
            _chipScroll.ScrollToHorizontalOffset(_chipScroll.HorizontalOffset - e.Delta / 3.0);
            e.Handled = true;
        };

        _more = new IconButton(G.More, 26, 12, K.RowOn);
        Ui.Tip(_more, "Стопки, фильтр, клавиши");
        _more.Click += ShowMore;
        _collapse = new IconButton(G.Collapse, 26, 11, K.RowOn);
        Ui.Tip(_collapse, "Свернуть обратно в полку — Esc");
        _collapse.Click += () => Hide();

        // Колода
        _scroll = new ScrollViewer
        {
            Content = _cardsPanel,
            Focusable = false,
            Padding = new Thickness(W.Pad),
            PanningMode = PanningMode.Both,
        };
        _scroll.PreviewMouseWheel += (_, e) =>
        {
            if (!Lane) return;
            _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        _emptyGlyph = Ui.Glyph(G.Search, 26);
        _emptyGlyph.Margin = new Thickness(0, 0, 0, 9);
        _emptyText = Ui.Text("", 12, K.Text2);
        _emptyText.TextWrapping = TextWrapping.Wrap;
        _emptyText.TextAlignment = TextAlignment.Center;
        _emptyText.MaxWidth = 340;
        _empty = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { _emptyGlyph, _emptyText },
            IsHitTestVisible = false,
        };
        _deck.Children.Add(_scroll);
        _deck.Children.Add(_empty);
        _deck.AllowDrop = true;
        _deck.DragEnter += DeckDragOver;
        _deck.DragOver += DeckDragOver;
        _deck.DragLeave += DeckDragLeave;
        _deck.Drop += DeckDrop;
        _deck.MouseLeftButtonDown += (_, _) => { _search.Focus(); };

        var hair = new Rectangle { Height = 1 };
        hair.SetResourceReference(Shape.FillProperty, K.Hairline);
        _panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _panel.Children.Add(_barHost);
        Grid.SetRow(hair, 1);
        _panel.Children.Add(hair);
        Grid.SetRow(_deck, 2);
        _panel.Children.Add(_deck);

        // Слой поверх: раскрытое превью или шпаргалка по клавишам.
        var dim = new Border { CornerRadius = new CornerRadius(M.Radius), Background = new SolidColorBrush(Color.FromArgb(0x52, 0, 0, 0)) };
        dim.MouseLeftButtonDown += (_, e) => { e.Handled = true; ClosePeek(); _keys = false; Overlay(); };
        _overlay.Children.Add(dim);
        _overlayBox.CornerRadius = new CornerRadius(12);
        _overlayBox.BorderThickness = new Thickness(1);
        _overlayBox.ClipToBounds = true;
        _overlayBox.Margin = new Thickness(W.PeekPad);
        _overlayBox.Ink(Border.BackgroundProperty, K.Paper);
        _overlayBox.Ink(Border.BorderBrushProperty, K.CardBorder);
        _overlay.Children.Add(_overlayBox);
        Grid.SetRowSpan(_overlay, 3);
        _panel.Children.Add(_overlay);

        PreviewKeyDown += OnKey;
        PreviewKeyUp += (_, e) => Quick(Ui.Ctrl);
        Deactivated += (_, _) => FocusLost();

        _store.Changed += () => Dispatcher.BeginInvoke(() => { if (IsVisible) Rebuild(relayout: true); });
        _boards.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            if (_board is { } b && _boards.Find(b) == null) _board = null;
            // Пока стопку переименовывают, корешки не пересобираем — иначе поле ввода
            // пересоздавалось бы на каждой букве.
            if (IsVisible && _renaming == null) { Chips(); Rebuild(relayout: true); }
        });
        Theme.Changed += () => { if (IsVisible) Rebuild(relayout: false); };
    }

    public bool IsOpen => IsVisible && _shown;

    // MARK: показать и спрятать

    public void Toggle()
    {
        if (IsOpen) Hide(); else Show();
    }

    public new void Show()
    {
        if (!_settings.WideMode) return;
        _hideTimer?.Stop();
        Opening?.Invoke();
        var front = Win32.GetForegroundWindow();
        if (front != IntPtr.Zero && front != Handle && Win32.PidOfWindow(front) != Environment.ProcessId) _backTo = front;

        _screen = Screens.UnderCursor();
        _edge = _place.Edge;
        _peekItem = null;
        _keys = false;
        _renaming = null;
        _picked.Clear();
        _visible = Visible();
        _cursor = _visible.FirstOrDefault()?.Id;
        if (_cursor is { } id) _picked.Add(id);

        BuildBar();
        Chips();
        Rebuild(relayout: true);
        Overlay();
        foreach (var c in _cards.Values) c.Tick();

        if (!_shown)
        {
            var (ax, ay) = Placement.Away(_edge, _wDip, _hDip);
            Anim.Set(_enter, TranslateTransform.XProperty, ax);
            Anim.Set(_enter, TranslateTransform.YProperty, ay);
            Anim.Set(_mover, OpacityProperty, 0);
        }
        _shown = true;
        ShowHere();
        Activate();
        if (!IsActive) Wnd.Activate(Handle);
        _search.Focus();
        Keyboard.Focus(_search);
        _search.SelectAll();
        Anim.To(_enter, TranslateTransform.XProperty, 0, 0.42, Anim.Spring);
        Anim.To(_enter, TranslateTransform.YProperty, 0, 0.42, Anim.Spring);
        Anim.To(_mover, OpacityProperty, 1, 0.12);
    }

    public new void Hide() => Hide(restoreFocus: true);

    private void Hide(bool restoreFocus)
    {
        if (!IsVisible || !_shown) return;
        _shown = false;
        ClosePeek();
        _keys = false;
        _renaming = null;
        Quick(false);
        var (ax, ay) = Placement.Away(_edge, _wDip, _hDip);
        Anim.To(_enter, TranslateTransform.XProperty, ax, 0.14, Anim.In);
        Anim.To(_enter, TranslateTransform.YProperty, ay, 0.14, Anim.In);
        Anim.To(_mover, OpacityProperty, 0, 0.14, Anim.In);
        // Фокус возвращаем прежней программе, только если он ещё у нас:
        // ушли кликом в другое окно — туда и надо.
        if (restoreFocus && Win32.GetForegroundWindow() == Handle && _backTo != IntPtr.Zero) Wnd.Activate(_backTo);
        _hideTimer?.Stop();
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.16) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer?.Stop();
            if (!_shown) base.Hide();
        };
        _hideTimer.Start();
    }

    private void FocusLost()
    {
        if (!_shown || _renaming != null) return;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (IsActive || !_shown) return;
            // Своё меню (⋯ или правый клик) фокус не забирает.
            if (Win32.PidOfWindow(Win32.GetForegroundWindow()) == Environment.ProcessId && ContextMenuOpen) return;
            Hide(restoreFocus: false);
        };
        t.Start();
    }

    private bool ContextMenuOpen;

    // MARK: геометрия

    private void Layout()
    {
        var (panel, w, h) = _place.WidePanel(_screen, _visible.Count);
        _wDip = w;
        _hDip = h;
        _card.Width = w;
        _card.Height = h;
        var g = Math.Round(M.Gutter * _screen.Scale);
        var frame = panel.Inflate(g, g);
        Wnd.Place(this, frame);
        ClipToScreen(_root, frame, _screen);
        ShelfRow.MaxScale = Math.Max(ShelfRow.MaxScale, _screen.Scale);
    }

    // MARK: верхняя строка

    /// <summary>
    /// В ленте всё влезает в строку. В колонке ширины мало — корешки стопок
    /// уезжают на второй этаж, чтобы ничего не обрезалось.
    /// </summary>
    private void BuildBar()
    {
        Detach(_searchBox);
        Detach(_chipScroll);
        Detach(_more);
        Detach(_collapse);
        _more.Margin = new Thickness(10, 0, 0, 0);
        _collapse.Margin = new Thickness(8, 0, 0, 0);
        _more.VerticalAlignment = _collapse.VerticalAlignment = VerticalAlignment.Center;

        if (Lane)
        {
            var line = new DockPanel { Margin = new Thickness(W.Pad, 0, W.Pad, 0), Height = W.BarH, LastChildFill = false };
            DockPanel.SetDock(_searchBox, Dock.Left);
            line.Children.Add(_searchBox);
            _chipScroll.Margin = new Thickness(10, 0, 0, 0);
            _chipScroll.MaxWidth = 420;
            DockPanel.SetDock(_chipScroll, Dock.Left);
            line.Children.Add(_chipScroll);
            DockPanel.SetDock(_collapse, Dock.Right);
            line.Children.Add(_collapse);
            DockPanel.SetDock(_more, Dock.Right);
            line.Children.Add(_more);
            _barHost.Child = line;
        }
        else
        {
            var top = new DockPanel { LastChildFill = false, Height = 26 };
            DockPanel.SetDock(_searchBox, Dock.Left);
            top.Children.Add(_searchBox);
            DockPanel.SetDock(_collapse, Dock.Right);
            top.Children.Add(_collapse);
            DockPanel.SetDock(_more, Dock.Right);
            top.Children.Add(_more);
            _chipScroll.Margin = new Thickness(0, 8, 0, 0);
            _chipScroll.MaxWidth = double.PositiveInfinity;
            var col = new StackPanel { Margin = new Thickness(W.Pad, 0, W.Pad, 0), VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(top);
            col.Children.Add(_chipScroll);
            _barHost.Child = new Grid { Height = W.BarTallH, Children = { col } };
        }
    }

    private static void Detach(FrameworkElement e)
    {
        switch (e.Parent)
        {
            case Panel p: p.Children.Remove(e); break;
            case Decorator d: d.Child = null; break;
        }
    }

    /// <summary>Корешки стопок: «Вся полка», дальше свои стопки, дальше «плюс».</summary>
    private void Chips()
    {
        _chips.Children.Clear();
        _chips.Children.Add(Chip("Вся полка", null, _store.Items.Count, _board == null, null));
        foreach (var b in _boards.Boards)
        {
            if (_renaming == b.Id) _chips.Children.Add(RenameBox(b));
            else _chips.Children.Add(Chip(b.Name, Spine.Color(b.Tint), _store.CountIn(b.Id), _board == b.Id, b.Id));
        }
        var plus = new IconButton(G.Add, 26, 11, K.RowOn) { Margin = new Thickness(6, 0, 0, 0) };
        Ui.Tip(plus, "Новая стопка — Ctrl+Shift+N");
        plus.Click += NewBoard;
        _chips.Children.Add(plus);
    }

    private FrameworkElement Chip(string title, uint? tint, int count, bool active, Guid? board)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (tint is { } c)
        {
            line.Children.Add(new Border
            {
                Width = 3,
                Height = 13,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)),
                Margin = new Thickness(0, 0, 6, 0),
            });
        }
        var t = Ui.Text(title, 12, K.Text, active ? FontWeights.Medium : FontWeights.Normal);
        t.MaxWidth = 150;
        line.Children.Add(t);
        var n = Ui.Text(count.ToString(), 11, K.Text2);
        n.Margin = new Thickness(6, 0, 0, 0);
        line.Children.Add(n);

        var chip = new Border
        {
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(9, 0, 9, 0),
            Margin = new Thickness(0, 0, 6, 0),
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Child = line,
            AllowDrop = true,
            Tag = board,
        };
        chip.Ink(Border.BackgroundProperty, active ? K.AccentSoft : K.RowOn);
        Ui.Tip(chip, board == null ? "Всё, что лежит на полке" : $"Стопка «{title}» — брось сюда вещь, и она останется здесь");
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount >= 2 && board is { } id) { StartRename(id); return; }
            SelectBoard(board);
        };
        chip.DragEnter += (_, e) => ChipDragOver(chip, board, e);
        chip.DragOver += (_, e) => ChipDragOver(chip, board, e);
        chip.DragLeave += (_, e) => { e.Handled = true; chip.BorderBrush = Brushes.Transparent; };
        chip.Drop += (_, e) =>
        {
            e.Handled = true;
            chip.BorderBrush = Brushes.Transparent;
            e.Effects = Accept(e.Data, board) ? DragDropEffects.Copy : DragDropEffects.None;
        };
        return chip;
    }

    private FrameworkElement RenameBox(Board b)
    {
        var box = new TextBox
        {
            Text = b.Name,
            Width = 120,
            Height = 26,
            FontSize = 12,
            FontFamily = Theme.Font,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
        };
        box.SetResourceReference(Control.ForegroundProperty, K.Text);
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, K.Text);
        box.TextChanged += (_, _) => { if (box.Text.Trim().Length > 0) _boards.Rename(b.Id, box.Text.Trim()); };
        box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (_renaming == b.Id) EndRename(); });
        var host = new Border
        {
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(9, 0, 9, 0),
            Margin = new Thickness(0, 0, 6, 0),
            BorderThickness = new Thickness(1.5),
            Child = box,
        };
        host.Ink(Border.BackgroundProperty, K.Field);
        host.Ink(Border.BorderBrushProperty, K.Accent);
        Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); box.SelectAll(); }, DispatcherPriority.Input);
        return host;
    }

    private void StartRename(Guid id)
    {
        _renaming = id;
        Chips();
    }

    private void EndRename()
    {
        _renaming = null;
        Chips();
        _search.Focus();
    }

    private void NewBoard()
    {
        var b = _boards.Add();
        _board = b.Id;
        _renaming = b.Id;
        _picked.Clear();
        _cursor = null;
        Chips();
        Rebuild(relayout: true);
    }

    private void SelectBoard(Guid? board)
    {
        _board = board;
        _cursor = null;
        _picked.Clear();
        Chips();
        Rebuild(relayout: true);
        _cursor = _visible.FirstOrDefault()?.Id;
        Mark();
    }

    // MARK: меню «⋯»

    private void ShowMore()
    {
        var m = new ContextMenu { PlacementTarget = _more, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var f in KindFilterExt.AllCases)
        {
            var filter = f;
            m.Items.Add(Item(f.Title(), () => { _filter = filter; Rebuild(relayout: true); }, check: _filter == f));
        }

        if (_board is { } id && _boards.Find(id) is { } board)
        {
            m.Items.Add(new Separator());
            m.Items.Add(Item($"Переименовать «{board.Name}»", () => StartRename(id)));
            var colors = new MenuItem { Header = "Цвет корешка" };
            for (int i = 0; i < Spine.Names.Length; i++)
            {
                var tint = i;
                var c = Spine.Color(i);
                var item = Item(Spine.Names[i], () => _boards.Recolor(id, tint));
                if (board.Tint == i) item.FontWeight = FontWeights.SemiBold;
                item.Icon = new Border
                {
                    Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)),
                };
                colors.Items.Add(item);
            }
            m.Items.Add(colors);
            m.Items.Add(Item("Убрать стопку", () =>
            {
                _store.ForgetBoard(id);
                _boards.Remove(id);
                SelectBoard(null);
            }));
        }

        if (_picked.Count > 0)
        {
            m.Items.Add(new Separator());
            m.Items.Add(PutIntoBoard(_picked.ToList(), anyInBoard: true));
        }

        m.Items.Add(new Separator());
        m.Items.Add(Item("Клавиши", () => { _keys = !_keys; Overlay(); }));
        m.Items.Add(Item("Очистить историю буфера", () => _store.RemoveHistory()));
        Open(m);
    }

    private MenuItem PutIntoBoard(List<Guid> ids, bool anyInBoard)
    {
        var put = new MenuItem { Header = "Положить в стопку" };
        foreach (var b in _boards.Boards)
        {
            var bid = b.Id;
            put.Items.Add(Item(b.Name, () => _store.SetBoard(ids, bid)));
        }
        put.Items.Add(Item("Новая стопка…", () =>
        {
            var b = _boards.Add();
            _store.SetBoard(ids, b.Id);
            StartRename(b.Id);
        }));
        if (anyInBoard)
        {
            put.Items.Add(new Separator());
            put.Items.Add(Item("Вынуть из стопки", () => _store.SetBoard(ids, null)));
        }
        return put;
    }

    private void Open(ContextMenu m)
    {
        ContextMenuOpen = true;
        m.Closed += (_, _) =>
        {
            ContextMenuOpen = false;
            if (_shown && !IsActive) Activate();
        };
        m.IsOpen = true;
    }

    private static MenuItem Item(string title, Action act, bool? check = null, string? gesture = null)
    {
        var i = new MenuItem { Header = title };
        if (check != null) { i.IsCheckable = true; i.IsChecked = check.Value; }
        if (gesture != null) i.InputGestureText = gesture;
        i.Click += (_, _) => act();
        return i;
    }

    private void CardMenu(WideCard card)
    {
        var item = card.Item;
        var m = new ContextMenu { PlacementTarget = card, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        m.Items.Add(Item("Вставить", () => Paste(new[] { item }, false), gesture: "Enter"));
        m.Items.Add(Item("Вставить простым текстом", () => Paste(new[] { item }, true), gesture: "Shift+Enter"));
        m.Items.Add(Item("Скопировать", () => Paster.Copy(new[] { item }), gesture: "Ctrl+C"));
        m.Items.Add(new Separator());
        if (item.Path != null)
        {
            m.Items.Add(Item("Открыть", () => OpenItem(item), gesture: "Ctrl+O"));
            m.Items.Add(Item("Показать в папке", () => { Hide(restoreFocus: false); Launch.Reveal(item.Path); }));
        }
        if (item.IsImage) m.Items.Add(Item("Разметить", () => DoMarkup(item), gesture: "Ctrl+E"));
        m.Items.Add(PutIntoBoard(new List<Guid> { item.Id }, anyInBoard: item.Board != null));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Убрать с полки", () => Remove(new List<Guid> { item.Id }), gesture: "Delete"));
        Open(m);
    }

    // MARK: колода

    private List<ShelfItem> Visible() =>
        KindFilterExt.Visible(_store.Items, _board, _filter, _query, Apps.Name);

    private void Query(string q)
    {
        _query = q;
        _searchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _searchClear.Visibility = q.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (!IsVisible) return;
        // Поиск размер панели не трогает, иначе она дёргалась бы на каждой букве.
        Rebuild(relayout: false);
        if (_cursor == null || _visible.All(i => i.Id != _cursor))
        {
            _cursor = _visible.FirstOrDefault()?.Id;
            _picked.Clear();
            if (_cursor is { } id) _picked.Add(id);
            Mark();
        }
    }

    private void Rebuild(bool relayout)
    {
        _visible = Visible();
        if (relayout || _wDip == 0) Layout();
        var height = Lane ? W.BandCardH : W.CardH;
        var keep = new HashSet<Guid>(_store.Items.Select(i => i.Id));
        foreach (var gone in _cards.Keys.Where(k => !keep.Contains(k)).ToList()) _cards.Remove(gone);

        _cardsPanel.Lane = Lane;
        _cardsPanel.Children.Clear();
        foreach (var item in _visible)
        {
            var tint = _boards.ColorOf(item.Board);
            if (_cards.TryGetValue(item.Id, out var card) && card.Height == height) card.Fill(item, tint);
            else
            {
                card = new WideCard(item, height);
                card.Fill(item, tint);
                card.Down += CardDown;
                card.Opening += c => Paste(new[] { c.Item }, false);
                card.Dragging += CardDrag;
                card.MouseRightButtonUp += (_, e) => { e.Handled = true; CardMenu(card); };
                _cards[item.Id] = card;
            }
            _cardsPanel.Children.Add(card);
        }
        _scroll.HorizontalScrollBarVisibility = Lane ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled;
        _scroll.VerticalScrollBarVisibility = Lane ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;

        var none = _visible.Count == 0;
        _empty.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        _emptyGlyph.Text = _query.Length > 0 ? G.Search : G.Folder;
        _emptyText.Text = _query.Length > 0 ? $"По «{_query}» ничего нет"
                        : _board != null ? "Стопка пустая — брось сюда вещь с полки"
                        : "Пока пусто. Копируй, снимай экран, таскай файлы — всё окажется здесь";
        _picked.RemoveAll(id => !keep.Contains(id));
        if (_cursor is { } c && !keep.Contains(c)) _cursor = _visible.FirstOrDefault()?.Id;
        Mark();
        Numbers();
        // Счётчики на корешках; пока стопку переименовывают — не трогаем.
        if (_renaming == null) Chips();
    }

    /// <summary>Рамки выбранного и прокрутка к текущей карточке.</summary>
    private void Mark()
    {
        foreach (var (id, card) in _cards) card.Picked = _picked.Contains(id);
        if (_cursor is { } cur && _cards.TryGetValue(cur, out var c) && _cardsPanel.Children.Contains(c))
            Dispatcher.BeginInvoke(() => c.BringIntoView(new Rect(-W.Pad, -W.Pad, c.Width + W.Pad * 2, c.Height + W.Pad * 2)),
                                   DispatcherPriority.Loaded);
    }

    private void Numbers()
    {
        for (int i = 0; i < _cardsPanel.Children.Count; i++)
            ((WideCard)_cardsPanel.Children[i]).Number = _quick && i < 9 ? i + 1 : null;
    }

    private void Quick(bool on)
    {
        if (_quick == on) return;
        _quick = on;
        Numbers();
    }

    // MARK: выбор

    private ShelfItem? Current =>
        _cursor is { } id ? _store.Find(id) : _visible.FirstOrDefault();

    /// <summary>Выбранное — в том порядке, в каком его набирали.</summary>
    private List<ShelfItem> Selection()
    {
        if (_picked.Count == 0) return Current is { } c ? new List<ShelfItem> { c } : new();
        return _picked.Select(id => _store.Find(id)).Where(i => i != null).Select(i => i!).ToList();
    }

    private void CardDown(WideCard card, bool ctrl)
    {
        var id = card.Item.Id;
        if (ctrl)
        {
            if (!_picked.Remove(id)) _picked.Add(id);
        }
        else if (!(_picked.Contains(id) && _picked.Count > 1))
        {
            _picked.Clear();
            _picked.Add(id);
        }
        _cursor = id;
        Mark();
    }

    /// <summary>Ходим по карточкам. С Shift выбранное копится, без него — заменяется.</summary>
    private void Move(int delta, bool extend)
    {
        if (_visible.Count == 0) return;
        var now = Math.Max(0, _visible.FindIndex(i => i.Id == _cursor));
        var next = Math.Clamp(now + delta, 0, _visible.Count - 1);
        var id = _visible[next].Id;
        _cursor = id;
        if (extend) { if (!_picked.Contains(id)) _picked.Add(id); }
        else { _picked.Clear(); _picked.Add(id); }
        Mark();
        if (_peekItem != null) { _peekItem = _visible[next]; Overlay(); }
    }

    /// <summary>Между стопками: сначала вся полка, потом свои стопки по кругу.</summary>
    private void Hop(int delta)
    {
        var lanes = new List<Guid?> { null };
        lanes.AddRange(_boards.Boards.Select(b => (Guid?)b.Id));
        if (lanes.Count < 2) return;
        var now = Math.Max(0, lanes.IndexOf(_board));
        SelectBoard(lanes[(now + delta + lanes.Count) % lanes.Count]);
    }

    // MARK: действия

    private void Paste(IReadOnlyList<ShelfItem> items, bool plain)
    {
        if (items.Count == 0) return;
        var target = _backTo;
        Hide(restoreFocus: false);
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.18) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            Paster.Paste(items, target, plain);
        };
        t.Start();
    }

    private void OpenItem(ShelfItem item)
    {
        if (item.Text != null) Paster.Copy(new[] { item }, plain: true);
        Hide(restoreFocus: item.Path == null);
        if (item.Path != null) Launch.Open(item.Path);
    }

    private void DoMarkup(ShelfItem item)
    {
        Hide(restoreFocus: false);
        Markup?.Invoke(item);
    }

    private void Remove(List<Guid> ids)
    {
        if (ids.Count == 0) return;
        var next = _visible.FindIndex(i => i.Id == _cursor);
        _picked.RemoveAll(ids.Contains);
        var cursorGone = _cursor is { } cur && ids.Contains(cur);
        _store.Remove(ids);
        if (cursorGone)
        {
            var fresh = Visible();
            _cursor = fresh.Count == 0 ? null : fresh[Math.Clamp(next, 0, fresh.Count - 1)].Id;
            if (_cursor is { } id) { _picked.Clear(); _picked.Add(id); }
            Mark();
        }
    }

    private void CardDrag(WideCard card)
    {
        var items = card.Picked && _picked.Count > 1 ? Selection() : new List<ShelfItem> { card.Item };
        var (done, moved) = DragOut.Run(items, _screen.Scale);
        if (done && _settings.ShouldRemoveAfterDrag(moved)) Remove(items.Select(i => i.Id).ToList());
    }

    // MARK: бросили в ленту

    private void DeckDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var ok = DragOut.IsInternal ? _board != null : Ingest.CanAccept(e.Data);
        e.Effects = ok ? DragDropEffects.Copy & e.AllowedEffects : DragDropEffects.None;
        if (e.Effects == DragDropEffects.None && ok) e.Effects = DragDropEffects.Link & e.AllowedEffects;
        _card.Target(e.Effects != DragDropEffects.None);
    }

    private void DeckDragLeave(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var p = e.GetPosition(_deck);
        if (p.X >= 0 && p.Y >= 0 && p.X < _deck.ActualWidth && p.Y < _deck.ActualHeight) return;
        _card.Target(false);
    }

    private void DeckDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _card.Target(false);
        e.Effects = Accept(e.Data, _board) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void ChipDragOver(Border chip, Guid? board, DragEventArgs e)
    {
        e.Handled = true;
        var ok = DragOut.IsInternal || Ingest.CanAccept(e.Data);
        e.Effects = ok ? (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link
                       : DragDropEffects.None;
        if (!ok) return;
        chip.Ink(Border.BorderBrushProperty, K.Accent);
    }

    /// <summary>
    /// Что-то бросили в ленту или на корешок стопки. Если это вещь, которая
    /// уже лежит на полке, — не плодим копию, а перекладываем в стопку.
    /// </summary>
    private bool Accept(IDataObject data, Guid? board)
    {
        try
        {
            if (DragOut.Current is { Count: > 0 } ids)
            {
                DragOut.DroppedInside = true;
                _store.SetBoard(ids, board);
                return true;
            }
            var known = AlreadyHere(data);
            if (known.Count > 0)
            {
                _store.SetBoard(known, board);
                return true;
            }
            var fresh = Ingest.Items(data, _store);
            if (fresh.Count == 0) return false;
            var added = _store.Add(fresh);
            if (board != null) _store.SetBoard(added.Select(i => i.Id), board);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("wide drop: " + ex.Message);
            return false;
        }
    }

    private List<Guid> AlreadyHere(IDataObject data)
    {
        var files = Ingest.Files(data);
        if (files.Length > 0)
        {
            var paths = new HashSet<string>(files.Select(ShelfItem.NormalizePath));
            var hits = _store.Items.Where(i => i.Path != null && paths.Contains(ShelfItem.NormalizePath(i.Path))).Select(i => i.Id).ToList();
            if (hits.Count > 0) return hits;
            return new();
        }
        if (Ingest.Text(data) is { } text)
            return _store.Items.Where(i => i.Text == text).Select(i => i.Id).ToList();
        return new();
    }

    // MARK: слои поверх

    private void ClosePeek()
    {
        _peekItem = null;
        if (_media != null)
        {
            try { _media.Stop(); _media.Close(); } catch { }
            _media = null;
        }
        Overlay();
    }

    private void Overlay()
    {
        if (_media != null && _peekItem == null)
        {
            try { _media.Stop(); _media.Close(); } catch { }
            _media = null;
        }
        if (_peekItem is { } item)
        {
            _overlayBox.Child = PeekContent.Build(item, _screen.Scale, m => _media = m, 13);
            _overlay.Visibility = Visibility.Visible;
        }
        else if (_keys)
        {
            _overlayBox.Child = KeysBox();
            _overlay.Visibility = Visibility.Visible;
        }
        else
        {
            _overlayBox.Child = null;
            _overlay.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Шпаргалка по клавишам — чтобы не держать их в голове.</summary>
    private UIElement KeysBox()
    {
        var rows = new (string key, string what)[]
        {
            (_settings.HotKey.Title(), "открыть и закрыть ленту"),
            ("← → ↑ ↓", "ходить по карточкам"),
            ("Shift + стрелки", "взять несколько подряд"),
            ("Ctrl + клик", "добавить к выбранным"),
            ("Enter", "вставить туда, где работал"),
            ("Shift+Enter", "вставить простым текстом"),
            ("Ctrl+1 … Ctrl+9", "вставить карточку по номеру"),
            ("Ctrl+C", "скопировать"),
            ("Пробел", "раскрыть превью"),
            ("Ctrl+O", "открыть файл или ссылку"),
            ("Ctrl+E", "разметить картинку"),
            ("Delete", "убрать с полки"),
            ("Ctrl+F", "искать"),
            ("Ctrl+← Ctrl+→", "между стопками"),
            ("Ctrl+Shift+N", "новая стопка"),
            ("Esc", "закрыть"),
        };
        var grid = new Grid { Margin = new Thickness(20, 18, 20, 18) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            var k = Ui.Text(rows[i].key, 12, K.Text, FontWeights.Medium);
            Grid.SetRow(k, i);
            grid.Children.Add(k);
            var w = Ui.Text(rows[i].what, 12, K.Text2);
            Grid.SetRow(w, i);
            Grid.SetColumn(w, 1);
            grid.Children.Add(w);
        }
        return new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    // MARK: клавиши

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = Ui.Ctrl;
        var shift = Ui.Shift;
        Quick(ctrl);
        var renaming = _renaming != null;
        var plain = _query.Length == 0 && !renaming;

        switch (key)
        {
            case Key.Escape:
                e.Handled = true;
                if (_peekItem != null) { ClosePeek(); return; }
                if (_keys) { _keys = false; Overlay(); return; }
                if (renaming) { EndRename(); return; }
                if (_query.Length > 0) { _search.Text = ""; return; }
                Hide();
                return;
            case Key.Enter:
                e.Handled = true;
                if (renaming) { EndRename(); return; }
                Paste(Selection(), shift);
                return;
            case Key.Space when !ctrl:
                if (_peekItem != null) { e.Handled = true; ClosePeek(); return; }
                if (!plain) return;
                e.Handled = true;
                _peekItem = Current;
                _keys = false;
                Overlay();
                return;
            case Key.Delete:
            case Key.Back:
                if (!plain) return;
                e.Handled = true;
                Remove(_picked.Count > 0 ? _picked.ToList() : _cursor is { } c ? new List<Guid> { c } : new List<Guid>());
                return;
            case Key.Left:
            case Key.Right:
                if (renaming) return;
                e.Handled = true;
                if (ctrl) Hop(key == Key.Left ? -1 : 1);
                else Move(key == Key.Left ? -1 : 1, shift);
                return;
            case Key.Up:
            case Key.Down:
                if (renaming) return;
                e.Handled = true;
                var step = Lane ? 1 : 2;
                Move(key == Key.Up ? -step : step, shift);
                return;
        }

        if (!ctrl || renaming) return;

        if (key >= Key.D1 && key <= Key.D9 || key >= Key.NumPad1 && key <= Key.NumPad9)
        {
            e.Handled = true;
            var n = key >= Key.NumPad1 ? key - Key.NumPad1 : key - Key.D1;
            if (n < _visible.Count) Paste(new[] { _visible[n] }, shift);
            return;
        }

        switch (key)
        {
            case Key.F:
                e.Handled = true;
                _search.Focus();
                _search.SelectAll();
                return;
            case Key.A:
                e.Handled = true;
                _picked.Clear();
                _picked.AddRange(_visible.Select(i => i.Id));
                Mark();
                return;
            case Key.C:
                e.Handled = true;
                Paster.Copy(Selection(), shift);
                return;
            case Key.O:
                e.Handled = true;
                if (Current is { } o) OpenItem(o);
                return;
            case Key.E:
                e.Handled = true;
                if (Current is { IsImage: true } img) DoMarkup(img);
                return;
            case Key.N when shift:
                e.Handled = true;
                NewBoard();
                return;
            case Key.W:
                e.Handled = true;
                Hide();
                return;
        }
    }
}

/// <summary>
/// Раскладка карточек: у боковых граней — два ряда сверху вниз,
/// у верхней и нижней — одна строка слева направо.
/// </summary>
internal sealed class CardPanel : Panel
{
    public bool Lane { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement c in InternalChildren) c.Measure(new Size(W.CardW, double.PositiveInfinity));
        var n = InternalChildren.Count;
        if (n == 0) return new Size(0, 0);
        double h = Lane ? W.BandCardH : W.CardH;
        if (Lane) return new Size(n * W.CardW + (n - 1) * W.Gap, h);
        var rows = (n + 1) / 2;
        return new Size(W.CardW * 2 + W.Gap, rows * h + (rows - 1) * W.Gap);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double h = Lane ? W.BandCardH : W.CardH;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            double x, y;
            if (Lane) { x = i * (W.CardW + W.Gap); y = 0; }
            else { x = i % 2 * (W.CardW + W.Gap); y = i / 2 * (h + W.Gap); }
            InternalChildren[i].Arrange(new Rect(x, y, W.CardW, h));
        }
        return final;
    }
}
