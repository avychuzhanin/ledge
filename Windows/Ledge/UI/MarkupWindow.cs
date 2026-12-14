using System;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;
using Ledge.Platform;

namespace Ledge.UI;

/// <summary>
/// Окно разметки: одно на всё приложение, открывается карандашом с полки или
/// из ленты. Стрелка, рамка, карандаш и замазка — и обратно в тот же файл.
/// </summary>
internal sealed class MarkupWindow : Window
{
    private static MarkupWindow? _open;

    private readonly MarkupModel _model;
    private readonly Action _saved;
    private readonly IntPtr _backTo;
    private readonly Grid _stage = new();
    private readonly Border _frame;
    private readonly Image _image;
    private readonly MarkCanvas _canvas;
    private readonly Border _bar;
    private readonly IconButton _undo;
    private readonly TextBlock _note;
    private readonly Border[] _toolButtons = new Border[4];
    private readonly Border[] _colorRings = new Border[5];
    private readonly Border[] _widthButtons = new Border[3];
    private readonly Ellipse[] _widthDots = new Ellipse[3];
    private DispatcherTimer? _noteTimer;
    private bool _drawing;

    public static void Open(ShelfItem item, Action saved)
    {
        var model = MarkupModel.Load(item);
        if (model == null) { Wnd.Beep(); return; }
        var front = Win32.GetForegroundWindow();
        _open?.Close();
        var w = new MarkupWindow(model, saved, Win32.PidOfWindow(front) == Environment.ProcessId ? IntPtr.Zero : front);
        _open = w;
        w.Show();
        w.Activate();
    }

    private MarkupWindow(MarkupModel model, Action saved, IntPtr backTo)
    {
        _model = model;
        _saved = saved;
        _backTo = backTo;
        Title = $"{model.Item.Name} — разметка";
        FontFamily = Theme.Font;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        this.Ink(BackgroundProperty, K.Canvas);
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Ledge;component/Assets/Ledge.ico")); } catch { }

        var s = Screens.UnderCursor();
        var natural = new Size(model.Size.Width / s.Scale, model.Size.Height / s.Scale);
        var work = new Size(s.Work.W / s.Scale, s.Work.H / s.Scale);
        var k = Math.Min(Math.Min(work.Width * 0.82 / natural.Width, work.Height * 0.82 / natural.Height), 1);
        Width = Math.Max(680, natural.Width * k + 48);
        Height = Math.Max(500, natural.Height * k + 108 + 32);
        MinWidth = 520;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = s.Work.CenterX / s.Scale - Width / 2;
        Top = s.Work.CenterY / s.Scale - Height / 2;

        // Холст
        _image = new Image { Source = model.Base, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _canvas = new MarkCanvas(model) { Cursor = Cursors.Cross };
        var pic = new Grid { Children = { _image, _canvas } };
        _frame = new Border
        {
            CornerRadius = new CornerRadius(8),
            Child = pic,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 30, ShadowDepth = 10, Direction = 270, Opacity = 0.28, Color = Colors.Black,
            },
        };
        _stage.Children.Add(_frame);
        _stage.SizeChanged += (_, _) => Fit();
        _canvas.MouseLeftButtonDown += Down;
        _canvas.MouseMove += MoveTo;
        _canvas.MouseLeftButtonUp += Up;
        _canvas.LostMouseCapture += (_, _) => { if (_drawing) { _drawing = false; _model.Finish(); } };

        // Панель инструментов — плашка того же языка, что и полка.
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
        {
            var tool = (MarkTool)i;
            var b = ToolButton(ToolIcon(tool), $"{tool.Title()} — {i + 1}", () => { _model.Tool = tool; Paint(); });
            _toolButtons[i] = b;
            tools.Children.Add(b);
        }
        tools.Children.Add(Divider());
        for (int i = 0; i < 5; i++)
        {
            var c = (MarkColor)i;
            var ring = new Border
            {
                Width = 23,
                Height = 23,
                CornerRadius = new CornerRadius(11.5),
                BorderThickness = new Thickness(2),
                Child = new Ellipse
                {
                    Width = 16,
                    Height = 16,
                    Fill = new SolidColorBrush(c.Color()),
                    Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)),
                    StrokeThickness = 1,
                },
            };
            var hit = new Border { Width = 28, Height = 30, Background = Brushes.Transparent, Child = ring, Cursor = Cursors.Hand };
            hit.MouseLeftButtonUp += (_, _) => { _model.Color = c; Paint(); };
            _colorRings[i] = ring;
            tools.Children.Add(hit);
        }
        tools.Children.Add(Divider());
        for (int i = 0; i < 3; i++)
        {
            var w = (MarkWidth)i;
            var dot = new Ellipse { Width = w.Dot(), Height = w.Dot() };
            var b = new Border
            {
                Width = 26,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Child = dot,
                Background = Brushes.Transparent,
                Margin = new Thickness(1, 0, 1, 0),
                Cursor = Cursors.Hand,
            };
            Ui.Tip(b, "Толщина линии");
            b.MouseLeftButtonUp += (_, _) => { _model.Weight = w; Paint(); };
            _widthButtons[i] = b;
            _widthDots[i] = dot;
            tools.Children.Add(b);
        }
        tools.Children.Add(Divider());
        _undo = new IconButton(G.Undo, 30, 14, brush: K.Text, round: false);
        Ui.Tip(_undo, "Отменить — Ctrl+Z");
        _undo.Click += () => _model.Undo();
        tools.Children.Add(_undo);
        var copy = new IconButton(G.Copy, 30, 14, brush: K.Text, round: false);
        Ui.Tip(copy, "Скопировать — Ctrl+C");
        copy.Click += CopyOut;
        tools.Children.Add(copy);
        var save = new IconButton(G.Check, 30, 14, brush: K.Text, round: false);
        Ui.Tip(save, "Сохранить — Ctrl+S");
        save.Click += Save;
        tools.Children.Add(save);
        _note = Ui.Text("", 11.5, K.Text2, FontWeights.Medium);
        _note.Margin = new Thickness(4, 0, 2, 0);
        tools.Children.Add(_note);

        _bar = new Border
        {
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(10, 0, 10, 0),
            BorderThickness = new Thickness(1),
            Child = tools,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 18),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = Theme.Dark ? 0.5 : 0.18, Color = Colors.Black,
            },
        };
        _bar.Ink(Border.BackgroundProperty, K.MenuBg);
        _bar.Ink(Border.BorderBrushProperty, K.CardBorder);

        var root = new Grid();
        root.Children.Add(_stage);
        root.Children.Add(_bar);
        Content = root;

        _model.Changed += () => { _canvas.InvalidateVisual(); _undo.Enabled = _model.CanUndo; _note.Text = ""; };
        _undo.Enabled = false;
        Paint();

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Win32.SetDwm(h, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, Theme.Dark ? 1 : 0);
        };
        PreviewKeyDown += Key;
        Closed += (_, _) =>
        {
            if (_open == this) _open = null;
            if (_backTo != IntPtr.Zero) Wnd.Activate(_backTo);
        };
    }

    // MARK: холст

    /// <summary>Картинка вписана в окно с полями, но не больше двойного размера.</summary>
    private void Fit()
    {
        var box = new Size(Math.Max(1, _stage.ActualWidth - 48), Math.Max(1, _stage.ActualHeight - 108));
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var natural = new Size(_model.Size.Width / dpi, _model.Size.Height / dpi);
        var k = Math.Min(Math.Min(box.Width / natural.Width, box.Height / natural.Height), 2);
        _frame.Width = natural.Width * k;
        _frame.Height = natural.Height * k;
        _frame.Margin = new Thickness(0, 0, 0, 54);
        _canvas.Scale = _frame.Width / _model.Size.Width;
        _frame.Child.Clip = new RectangleGeometry(new Rect(0, 0, _frame.Width, _frame.Height), 8, 8);
        _canvas.InvalidateVisual();
    }

    private Point ToImage(MouseEventArgs e)
    {
        var p = e.GetPosition(_canvas);
        return new Point(p.X / _canvas.Scale, p.Y / _canvas.Scale);
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _drawing = true;
        _canvas.CaptureMouse();
        _model.Begin(ToImage(e));
    }

    private void MoveTo(object sender, MouseEventArgs e)
    {
        if (!_drawing) return;
        _model.Extend(ToImage(e));
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (!_drawing) return;
        _drawing = false;
        _model.Extend(ToImage(e));
        _model.Finish();
        _canvas.ReleaseMouseCapture();
    }

    // MARK: наружу

    /// <summary>Кладём в буфер; полка своё же не подберёт.</summary>
    private void CopyOut()
    {
        try
        {
            var bmp = _model.Composed();
            var d = new DataObject();
            d.SetImage(bmp);
            d.SetData("PNG", new System.IO.MemoryStream(MarkupRender.Png(bmp)));
            Paster.Set(d);
            Note("Скопировано");
        }
        catch (Exception e)
        {
            Log.Write("markup copy: " + e.Message);
            Wnd.Beep();
        }
    }

    private void Save()
    {
        var path = _model.Item.Path;
        if (path == null) { Wnd.Beep(); return; }
        try
        {
            var data = MarkupRender.ForFile(path, _model.Composed());
            AtomicFile.WriteAllBytes(path, data);
            Thumbs.Forget(path);
            Note("Сохранено");
            _saved();
        }
        catch (Exception e)
        {
            Log.Write("markup save: " + e.Message);
            Wnd.Beep();
        }
    }

    private void Note(string text)
    {
        _note.Text = text;
        _noteTimer?.Stop();
        _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _noteTimer.Tick += (_, _) => { _noteTimer?.Stop(); _note.Text = ""; };
        _noteTimer.Start();
    }

    // MARK: клавиши

    /// <summary>Сочетания сверяем по клавише, а не по букве — на русской раскладке они те же.</summary>
    private void Key(object sender, KeyEventArgs e)
    {
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (Ui.Ctrl)
        {
            switch (key)
            {
                case System.Windows.Input.Key.Z: _model.Undo(); e.Handled = true; return;
                case System.Windows.Input.Key.S: Save(); e.Handled = true; return;
                case System.Windows.Input.Key.C: CopyOut(); e.Handled = true; return;
                case System.Windows.Input.Key.W: Close(); e.Handled = true; return;
            }
            return;
        }
        switch (key)
        {
            case System.Windows.Input.Key.D1 or System.Windows.Input.Key.NumPad1: _model.Tool = MarkTool.Arrow; break;
            case System.Windows.Input.Key.D2 or System.Windows.Input.Key.NumPad2: _model.Tool = MarkTool.Box; break;
            case System.Windows.Input.Key.D3 or System.Windows.Input.Key.NumPad3: _model.Tool = MarkTool.Pen; break;
            case System.Windows.Input.Key.D4 or System.Windows.Input.Key.NumPad4: _model.Tool = MarkTool.Blur; break;
            case System.Windows.Input.Key.Escape: Close(); e.Handled = true; return;
            default: return;
        }
        e.Handled = true;
        Paint();
    }

    // MARK: панель

    private void Paint()
    {
        for (int i = 0; i < 4; i++)
        {
            var on = (int)_model.Tool == i;
            var b = _toolButtons[i];
            if (on) b.Ink(Border.BackgroundProperty, K.Accent); else b.Background = Brushes.Transparent;
            var icon = (Path)b.Child;
            icon.SetResourceReference(Shape.StrokeProperty, on ? K.OnAccent : K.Text);
        }
        for (int i = 0; i < 5; i++)
        {
            if ((int)_model.Color == i) _colorRings[i].Ink(Border.BorderBrushProperty, K.Text);
            else _colorRings[i].BorderBrush = Brushes.Transparent;
        }
        for (int i = 0; i < 3; i++)
        {
            var on = (int)_model.Weight == i;
            if (on) _widthButtons[i].Ink(Border.BackgroundProperty, K.Accent); else _widthButtons[i].Background = Brushes.Transparent;
            _widthDots[i].SetResourceReference(Shape.FillProperty, on ? K.OnAccent : K.Text2);
        }
    }

    private Border ToolButton(Geometry icon, string tip, Action act)
    {
        var path = new Path
        {
            Data = icon,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 16,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var b = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Child = path,
            Background = Brushes.Transparent,
            Margin = new Thickness(1, 0, 1, 0),
            Cursor = Cursors.Hand,
        };
        Ui.Tip(b, tip);
        b.MouseLeftButtonUp += (_, _) => act();
        return b;
    }

    /// <summary>Значки инструментов рисуем сами: так они одинаковы на Windows 10 и 11.</summary>
    private static Geometry ToolIcon(MarkTool t) => Geometry.Parse(t switch
    {
        MarkTool.Arrow => "M 3,13 L 13,3 M 7,3 L 13,3 L 13,9",
        MarkTool.Box => "M 2.5,3.5 L 13.5,3.5 L 13.5,12.5 L 2.5,12.5 Z",
        MarkTool.Pen => "M 2,11 C 4,4 6,4 7,8 C 8,12 10,12 11,7 C 11.6,4.5 13,4 14,5",
        _ => "M 2.5,2.5 L 6.5,2.5 L 6.5,6.5 L 2.5,6.5 Z M 9.5,2.5 L 13.5,2.5 L 13.5,6.5 L 9.5,6.5 Z M 6.5,6.5 L 9.5,6.5 L 9.5,9.5 L 6.5,9.5 Z M 2.5,9.5 L 6.5,9.5 L 6.5,13.5 L 2.5,13.5 Z M 9.5,9.5 L 13.5,9.5 L 13.5,13.5 L 9.5,13.5 Z",
    });

    private static FrameworkElement Divider()
    {
        var r = new Rectangle { Width = 1, Height = 20, Margin = new Thickness(5, 0, 5, 0) };
        r.SetResourceReference(Shape.FillProperty, K.Hairline);
        return r;
    }
}

/// <summary>Слой штрихов поверх картинки.</summary>
internal sealed class MarkCanvas : FrameworkElement
{
    private readonly MarkupModel _model;

    public double Scale { get; set; } = 1;

    public MarkCanvas(MarkupModel model)
    {
        _model = model;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.PushTransform(new ScaleTransform(Scale, Scale));
        var all = new System.Collections.Generic.List<Stroke>(_model.Marks);
        if (_model.Draft != null) all.Add(_model.Draft);
        MarkupRender.Draw(dc, _model.Pixels, _model.Size, all);
        dc.Pop();
    }
}
