using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Native;

namespace Ledge.Platform;

/// <summary>
/// Снимки и записи экрана — сразу на полку. Windows кладёт их в «Изображения\Снимки
/// экрана» (Win+PrtScn, «Ножницы»), записи — в «Видео\Записи экрана» и «Видео\Клипы»
/// (Xbox Game Bar). Полка следит за этими папками и показывает новый снимок,
/// как только он дописан. Сами файлы остаются там, где их положила Windows.
/// </summary>
internal sealed class ShotCatcher
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".mp4", ".mov", ".mkv", ".webm",
    };

    private readonly ShelfStore _store;
    private readonly Settings _settings;
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long size, DateTime seen)> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _settle;
    private readonly DispatcherTimer _guard;

    /// <summary>Поймали снимок — полка выезжает показать его.</summary>
    public event Action? Caught;

    public ShotCatcher(ShelfStore store, Settings settings)
    {
        _store = store;
        _settings = settings;
        _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _settle.Tick += (_, _) => Settle();
        // Раз в двадцать секунд проверяем, что следим за всеми папками:
        // «Записи экрана» появляются только после первой записи.
        _guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _guard.Tick += (_, _) => Watch();
    }

    public bool IsOn => _settings.CatchShots;

    /// <summary>Куда Windows кладёт снимки экрана.</summary>
    public static string Folder =>
        Win32.KnownFolder(Win32.FolderScreenshots)
        ?? Path.Combine(Win32.KnownFolder(Win32.FolderPictures)
                        ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    private static IEnumerable<string> Folders()
    {
        yield return Folder;
        var videos = Win32.KnownFolder(Win32.FolderVideos)
                     ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (!string.IsNullOrEmpty(videos))
        {
            yield return Path.Combine(videos, "Screen Recordings");
            yield return Path.Combine(videos, "Captures");
        }
    }

    public void Apply()
    {
        if (IsOn) Enable(); else Disable();
    }

    public void Toggle()
    {
        _settings.CatchShots = !IsOn;
        Apply();
    }

    private void Enable()
    {
        try { Directory.CreateDirectory(Folder); } catch { }
        Watch();
        _guard.Start();
    }

    private void Disable()
    {
        _guard.Stop();
        _settle.Stop();
        _pending.Clear();
        foreach (var w in _watchers.Values) w.Dispose();
        _watchers.Clear();
    }

    private void Watch()
    {
        if (!IsOn) return;
        foreach (var dir in Folders())
        {
            if (_watchers.ContainsKey(dir) || !Directory.Exists(dir)) continue;
            try
            {
                var w = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                    InternalBufferSize = 32 * 1024,
                };
                w.Created += (_, e) => Post(e.FullPath);
                w.Renamed += (_, e) => Post(e.FullPath);
                w.Error += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => Rewatch(dir));
                w.EnableRaisingEvents = true;
                _watchers[dir] = w;
                Log.Write("слежу за снимками: " + dir);
            }
            catch (Exception e) { Log.Write($"не вышло следить за {dir}: {e.Message}"); }
        }
    }

    /// <summary>Папку снесли или слежка сломалась — подключаемся заново.</summary>
    private void Rewatch(string dir)
    {
        if (_watchers.Remove(dir, out var w)) w.Dispose();
        Watch();
    }

    private void Post(string path) => Application.Current?.Dispatcher.BeginInvoke(() => Seen(path));

    private void Seen(string path)
    {
        var name = Path.GetFileName(path);
        if (!IsOn || name.StartsWith('.') || name.StartsWith('~')) return;
        if (!Extensions.Contains(Path.GetExtension(path)) || _known.Contains(path)) return;
        if (!_pending.ContainsKey(path)) _pending[path] = (-1, DateTime.UtcNow);
        if (!_settle.IsEnabled) _settle.Start();
    }

    /// <summary>Запись экрана пишется постепенно — ждём, пока размер перестанет расти.</summary>
    private void Settle()
    {
        var landed = new List<string>();
        foreach (var (path, (last, seen)) in _pending.ToList())
        {
            long size;
            try { size = new FileInfo(path).Length; }
            catch { _pending.Remove(path); continue; }
            if (DateTime.UtcNow - seen > TimeSpan.FromHours(3)) { _pending.Remove(path); continue; }
            if (size > 0 && size == last && CanRead(path))
            {
                _pending.Remove(path);
                _known.Add(path);
                landed.Add(path);
            }
            else _pending[path] = (size, seen);
        }
        if (_pending.Count == 0) _settle.Stop();
        if (landed.Count == 0) return;

        foreach (var p in landed)
        {
            if (!ImageHeader.TryGetSize(p, out var w, out var h)) continue;
            ShotMemory.NoteShot(w, h);
            // Тот же снимок уже приехал через буфер — убираем копию, оставляем файл.
            var dup = ShotMemory.TakeClips(w, h);
            if (dup.Count > 0) _store.Remove(dup);
        }
        _store.Add(landed.Select(p => ShelfItem.FromFile(p, false, ShelfSource.Shot)));
        Caught?.Invoke();
    }

    private static bool CanRead(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return true;
        }
        catch { return false; }
    }
}
