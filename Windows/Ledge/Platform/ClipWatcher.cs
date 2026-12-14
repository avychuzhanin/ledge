using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;

namespace Ledge.Platform;

/// <summary>
/// Всё скопированное — текст, картинки, SVG, файлы, ссылки — кладём на полку.
/// Содержимое, помеченное менеджерами паролей, пропускаем.
/// </summary>
internal sealed class ClipWatcher
{
    /// <summary>Мы сами что-то положили в буфер — подбирать это обратно не надо.</summary>
    public static bool SkipNext;

    private const int MaxTries = 8;   // ≈ 3,5 секунды
    private static readonly uint Me = (uint)Environment.ProcessId;

    private readonly ShelfStore _store;
    private readonly Settings _settings;
    private readonly MessageWindow _win;
    private readonly DispatcherTimer _timer;
    private bool _listening;
    private string? _lastPrint;
    /// <summary>
    /// Что легло на полку от последнего копирования. Убрали его с полки —
    /// то же самое, скопированное заново, снова должно туда попасть.
    /// </summary>
    private Guid? _lastItem;
    private int _tries;

    public ClipWatcher(ShelfStore store, Settings settings, MessageWindow win)
    {
        _store = store;
        _settings = settings;
        _win = win;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _timer.Tick += (_, _) => { _timer.Stop(); Check(); };
        _win.Message += (msg, _, _) =>
        {
            if (msg != Win32.WM_CLIPBOARDUPDATE || !IsOn) return;
            _tries = 0;
            Schedule(80);
        };
        _store.Changed += () =>
        {
            if (_lastItem is { } id && _store.Find(id) == null) { _lastPrint = null; _lastItem = null; }
            if (_store.Items.Count == 0) { _lastPrint = null; _lastItem = null; }
        };
    }

    public bool IsOn => _settings.CatchClipboard;

    public void Apply()
    {
        if (IsOn && !_listening)
            _listening = Win32.AddClipboardFormatListener(_win.Handle);
        else if (!IsOn && _listening)
        {
            Win32.RemoveClipboardFormatListener(_win.Handle);
            _listening = false;
        }
    }

    public void Toggle()
    {
        _settings.CatchClipboard = !IsOn;
        Apply();
    }

    private void Schedule(int ms)
    {
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(ms);
        _timer.Start();
    }

    private void Check()
    {
        var owner = Win32.GetClipboardOwner();
        bool ours = Win32.PidOfWindow(owner) == Me;

        IDataObject? data;
        try { data = Clipboard.GetDataObject(); }
        catch
        {
            // Буфер держит другая программа — заглянем чуть позже.
            if (_tries++ < MaxTries) Schedule(450);
            return;
        }
        if (data == null) return;

        if (SkipNext || ours)
        {
            SkipNext = false;
            _tries = 0;
            _lastItem = null;
            try { _lastPrint = Ingest.Fingerprint(data); } catch { }
            return;
        }
        if (Ingest.IsSecret(data)) { _tries = 0; return; }

        string print;
        try { print = Ingest.Fingerprint(data); }
        catch { print = Guid.NewGuid().ToString(); }
        if (print == _lastPrint) { _tries = 0; return; }

        // Браузер иногда дописывает картинку в буфер чуть позже, чем сообщает
        // о копировании. Заглянули рано и ничего не нашли — смотрим ещё раз.
        List<ShelfItem> items = new();
        try
        {
            if (Ingest.CanAccept(data)) items = Ingest.Items(data, _store, ShelfSource.Clip);
        }
        catch (Exception e) { Log.Write("clip: " + e.Message); }
        if (items.Count == 0)
        {
            if (_tries++ < MaxTries) Schedule(450);
            return;
        }
        _tries = 0;

        var from = Win32.ExeOfWindow(owner);
        if (from == null || Apps.IsSelf(from)) from = Apps.Frontmost();
        foreach (var i in items) i.AppId = from;

        // Снимок экрана Windows кладёт и в буфер, и файлом в «Снимки экрана».
        // Файл уже на полке — копия из буфера не нужна.
        if (items.Count == 1 && items[0].IsImage && items[0].Owned
            && ImageHeader.TryGetSize(items[0].Path!, out var w, out var h))
        {
            if (ShotMemory.RecentShot(w, h))
            {
                try { System.IO.File.Delete(items[0].Path!); } catch { }
                _lastPrint = print;
                return;
            }
            ShotMemory.NoteClip(items[0].Id, w, h);
        }

        _lastPrint = print;
        _lastItem = items[0].Id;
        _store.Add(items);
    }
}

/// <summary>Короткая память о свежих снимках: чтобы один снимок не лёг на полку дважды.</summary>
internal static class ShotMemory
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
    private static readonly List<(DateTime at, int w, int h)> Shots = new();
    private static readonly List<(DateTime at, Guid id, int w, int h)> Clips = new();

    public static void NoteShot(int w, int h)
    {
        Shots.RemoveAll(s => DateTime.UtcNow - s.at > Window);
        Shots.Add((DateTime.UtcNow, w, h));
    }

    public static bool RecentShot(int w, int h) =>
        Shots.Any(s => DateTime.UtcNow - s.at <= Window && s.w == w && s.h == h);

    public static void NoteClip(Guid id, int w, int h)
    {
        Clips.RemoveAll(c => DateTime.UtcNow - c.at > Window);
        Clips.Add((DateTime.UtcNow, id, w, h));
    }

    /// <summary>Картинки из буфера, которые оказались копией только что пойманного снимка.</summary>
    public static List<Guid> TakeClips(int w, int h)
    {
        var hits = Clips.Where(c => DateTime.UtcNow - c.at <= Window && c.w == w && c.h == h).Select(c => c.id).ToList();
        Clips.RemoveAll(c => hits.Contains(c.id));
        return hits;
    }
}
