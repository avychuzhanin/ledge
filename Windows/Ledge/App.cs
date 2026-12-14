using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;
using Ledge.Platform;
using Ledge.UI;

namespace Ledge;

/// <summary>
/// Ledge для Windows: полка у грани экрана, куда складываешь файлы, текст,
/// ссылки и скриншоты, чтобы потом утащить их куда нужно.
/// </summary>
internal sealed class App : Application
{
    private const string MutexName = @"Local\Ledge.Single";
    private const string QuitName = @"Local\Ledge.Quit";

    private Settings _settings = null!;
    private ShelfStore _store = null!;
    private BoardStore _boards = null!;
    private Placement _place = null!;
    private ShelfWindow _shelf = null!;
    private WideWindow _wide = null!;
    private MessageWindow _msg = null!;
    private ClipWatcher _clips = null!;
    private ShotCatcher _shots = null!;
    private HotKey _hotKey = null!;
    private Tray _tray = null!;
    private DispatcherTimer _poll = null!;

    [STAThread]
    public static int Main(string[] args)
    {
        // Две полки сразу — это две истории буфера. Оставляем свежую:
        // так новая версия поверх старой просто занимает её место.
        // Не освобождаем до конца процесса: их ждёт фоновый поток.
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName);
        var single = new Mutex(false, MutexName);
        if (!Acquire(single, quit)) return 1;
        quit.Reset();

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var watcher = new Thread(() =>
        {
            quit.WaitOne();
            app.Dispatcher.BeginInvoke(() => app.Shutdown());
        }) { IsBackground = true, Name = "Ledge quit" };
        watcher.Start();
        try
        {
            return app.Run();
        }
        finally
        {
            try { single.ReleaseMutex(); } catch { }
        }
    }

    private static bool Acquire(Mutex single, EventWaitHandle quit)
    {
        try
        {
            if (single.WaitOne(0)) return true;
        }
        catch (AbandonedMutexException) { return true; }

        quit.Set();
        try
        {
            if (single.WaitOne(TimeSpan.FromSeconds(4))) return true;
        }
        catch (AbandonedMutexException) { return true; }

        // Старая не ответила — закрываем её силой.
        var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(me.ProcessName).Where(p => p.Id != me.Id))
        {
            try { p.Kill(); p.WaitForExit(2000); } catch { }
        }
        try { return single.WaitOne(TimeSpan.FromSeconds(3)); }
        catch (AbandonedMutexException) { return true; }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Directory.CreateDirectory(Paths.Root);
        Log.File = Paths.LogFile;
        Log.Write($"старт {typeof(App).Assembly.GetName().Version}");
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write("сбой: " + ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Write("сбой: " + ex.ExceptionObject);

        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Ledge;component/Theme.xaml", UriKind.Absolute),
        });
        Theme.Start();
        ShelfItem.TypeName = FileTypes.Name;

        _settings = new Settings(Paths.Settings);
        _store = new ShelfStore(Paths.Root, () => _settings.HistoryLimit);
        _store.DropMissing();
        _boards = new BoardStore(Paths.Root);
        _place = new Placement(_settings);
        Autostart.Refresh();

        _shelf = new ShelfWindow(_store, _settings, _place);
        _wide = new WideWindow(_store, _boards, _settings, _place);
        _wide.Markup += Markup;
        _wide.Opening += () => _shelf.Hide();
        _shelf.Expand += () => _wide.Toggle();
        _shelf.Edit += Markup;

        _msg = new MessageWindow();
        _hotKey = new HotKey(_msg);
        _hotKey.Fired += () => _wide.Toggle();

        _shots = new ShotCatcher(_store, _settings);
        _shots.Caught += () => _shelf.Flash();
        _shots.Apply();

        _clips = new ClipWatcher(_store, _settings, _msg);
        _clips.Apply();

        _tray = new Tray(this);
        _store.Changed += () => Dispatcher.BeginInvoke(_tray.Update);
        _tray.Update();
        ApplyHotKey();

        // Курсор у грани экрана — смотрим сами, раз в 40 мс: это дёшево
        // и работает поверх любых программ.
        _poll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
        _poll.Tick += (_, _) =>
        {
            // Пока открыта лента, грань принадлежит ей — полку поверх не выдвигаем.
            if (_wide.IsOpen) return;
            try { _shelf.Tick(Screens.Cursor(), Win32.PrimaryButtonDown()); }
            catch (Exception ex) { Log.Write("tick: " + ex.Message); }
        };
        _poll.Start();

        if (!_settings.Welcomed)
        {
            _settings.Welcomed = true;
            _tray.Hint("Ledge работает в трее",
                       "Подведи курсор к левому краю экрана — выедет полка. Тащи туда файлы, текст и картинки.");
        }

        if (Environment.GetEnvironmentVariable("LEDGE_DEBUG") == "1") _shelf.Pin();
        if (Environment.GetEnvironmentVariable("LEDGE_WIDE") == "1")
        {
            _settings.WideMode = true;
            ApplyHotKey();
            _shelf.Refresh();
            After(0.6, () => _wide.Show());
        }
        if (Environment.GetEnvironmentVariable("LEDGE_MARKUP") is { Length: > 0 } path)
            After(0.6, () => Markup(ShelfItem.FromFile(path, false)));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _poll?.Stop();
            _hotKey?.Unregister();
            _tray?.Dispose();
            _msg?.Dispose();
        }
        catch { }
        Log.Write("выход");
        base.OnExit(e);
    }

    private void After(double seconds, Action a)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    private void Markup(ShelfItem item)
    {
        _shelf.Hide();
        _wide.Hide();
        MarkupWindow.Open(item, () =>
        {
            if (item.Path != null) Thumbs.Forget(item.Path);
            _store.Reload(item.Id);
        });
    }

    private void ApplyHotKey()
    {
        if (!_settings.WideMode) { _hotKey.Unregister(); return; }
        if (_hotKey.Register(_settings.HotKey)) return;
        _tray.Hint("Клавиша ленты занята",
                   $"{_settings.HotKey.Title()} уже взяла другая программа. Выбери другую в меню Ledge → Клавиша ленты.");
    }

    // MARK: для меню в трее

    internal ShelfStore Store => _store;
    internal Settings Settings => _settings;
    internal ClipWatcher Clips => _clips;
    internal ShotCatcher Shots => _shots;

    internal void ToggleShelf() => _shelf.Toggle();
    internal void ToggleLane() => _wide.Toggle();
    internal void Clear() => _store.RemoveAll();
    internal void ResetPlacement() => _shelf.ResetPlacement();

    /// <summary>Расширенный режим: включён — работает клавиша ленты и кнопка разворота на полке.</summary>
    internal void ToggleWide()
    {
        _settings.WideMode = !_settings.WideMode;
        ApplyHotKey();
        _shelf.Refresh();
        if (!_settings.WideMode) _wide.Hide();
    }

    internal void SetHotKey(LaneHotKey key)
    {
        _settings.HotKey = key;
        ApplyHotKey();
    }

    internal void Quit() => Shutdown();
}
