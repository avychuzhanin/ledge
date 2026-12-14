using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledge.Core;

/// <summary>Список вещей на полке + запись на диск, чтобы переживало перезапуск.</summary>
public sealed class ShelfStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private List<ShelfItem> _items = new();
    private readonly Func<int> _historyLimit;

    public string Root { get; }
    public string Blobs => System.IO.Path.Combine(Root, "blobs");
    private string IndexPath => System.IO.Path.Combine(Root, "items.json");

    /// <summary>Что-то поменялось — полка и лента перерисовываются.</summary>
    public event Action? Changed;

    public ShelfStore(string root, Func<int> historyLimit)
    {
        Root = root;
        _historyLimit = historyLimit;
        EnsureRoot();
        Load();
    }

    public IReadOnlyList<ShelfItem> Items => _items;

    public long TotalBytes => _items.Sum(i => i.ByteSize);

    public ShelfItem? Find(Guid id) => _items.FirstOrDefault(i => i.Id == id);

    // MARK: изменения

    /// <summary>Новые вещи встают наверх. То, что уже лежит, второй раз не кладём.</summary>
    public IReadOnlyList<ShelfItem> Add(IEnumerable<ShelfItem> fresh)
    {
        var known = _items.Select(i => i.Key).ToHashSet();
        var added = new List<ShelfItem>();
        foreach (var item in fresh)
            if (known.Add(item.Key)) added.Add(item);
        if (added.Count == 0) return added;
        _items.InsertRange(0, added);
        TrimClipboard();
        Save();
        return added;
    }

    /// <summary>
    /// История буфера не должна выдавливать то, что притащили руками,
    /// и то, что разложено по стопкам: стопка держит вещь, пока сам не уберёшь.
    /// </summary>
    private void TrimClipboard()
    {
        var limit = _historyLimit();
        var clips = _items.Where(i => i.Source == ShelfSource.Clip && i.Board == null).ToList();
        if (clips.Count <= limit) return;
        var doomed = clips.Skip(limit).Select(i => i.Id).ToHashSet();
        foreach (var item in _items.Where(i => doomed.Contains(i.Id))) Discard(item);
        _items.RemoveAll(i => doomed.Contains(i.Id));
    }

    /// <summary>Удаляем только то, что полка создала сама.</summary>
    private static void Discard(ShelfItem item)
    {
        if (!item.Owned || item.Path == null) return;
        try { File.Delete(item.Path); } catch { }
    }

    public void Remove(Guid id) => Remove(new[] { id });

    public void Remove(IEnumerable<Guid> ids)
    {
        var doomed = ids.ToHashSet();
        if (doomed.Count == 0) return;
        foreach (var item in _items.Where(i => doomed.Contains(i.Id))) Discard(item);
        if (_items.RemoveAll(i => doomed.Contains(i.Id)) > 0) Save();
    }

    public void RemoveAll()
    {
        foreach (var item in _items) Discard(item);
        _items.Clear();
        Save();
    }

    /// <summary>Убрать только историю буфера, оставив принесённое руками и стопки.</summary>
    public void RemoveHistory() =>
        Remove(_items.Where(i => i.Source == ShelfSource.Clip && i.Board == null).Select(i => i.Id).ToList());

    // MARK: стопки

    public void SetBoard(IEnumerable<Guid> ids, Guid? board)
    {
        var touched = ids.ToHashSet();
        if (touched.Count == 0) return;
        foreach (var item in _items.Where(i => touched.Contains(i.Id))) item.Board = board;
        Save();
    }

    /// <summary>Стопку убрали — вещи из неё возвращаются в общий список.</summary>
    public void ForgetBoard(Guid board)
    {
        foreach (var item in _items.Where(i => i.Board == board)) item.Board = null;
        Save();
    }

    public IEnumerable<ShelfItem> ItemsIn(Guid? board) =>
        board == null ? _items : _items.Where(i => i.Board == board);

    public int CountIn(Guid board) => _items.Count(i => i.Board == board);

    /// <summary>Файл переписали — пересобираем вещь, чтобы обновились превью и размер.</summary>
    public void Reload(Guid id)
    {
        var i = _items.FindIndex(x => x.Id == id);
        if (i < 0) return;
        _items[i] = _items[i].Refreshed();
        Save();
    }

    public void DropMissing()
    {
        var alive = _items.Where(i => i.Exists).ToList();
        if (alive.Count == _items.Count) return;
        _items = alive;
        Save();
    }

    // MARK: диск

    /// <summary>Папку могли снести из-под нас — восстанавливаем перед записью.</summary>
    private void EnsureRoot()
    {
        try { Directory.CreateDirectory(Blobs); } catch { }
    }

    private void Save()
    {
        EnsureRoot();
        try { AtomicFile.WriteAllText(IndexPath, JsonSerializer.Serialize(_items, Json)); }
        catch { }
        Changed?.Invoke();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(IndexPath)) return;
            var list = JsonSerializer.Deserialize<List<ShelfItem>>(File.ReadAllText(IndexPath), Json);
            _items = (list ?? new()).Where(i => i.Exists).ToList();
        }
        catch { _items = new(); }
    }

    // MARK: материализация не-файлов

    /// <summary>Свободное имя в своей папке для картинки, вектора или ссылки.</summary>
    public string BlobPath(string name, string ext)
    {
        EnsureRoot();
        return FileNames.Unique(Blobs, name, ext);
    }
}
