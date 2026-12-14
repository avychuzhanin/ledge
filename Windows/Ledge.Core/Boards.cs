using System.Text.Json;

namespace Ledge.Core;

/// <summary>
/// Стопка — именованная кучка вещей, которая не тает вместе с историей буфера.
/// Каждой стопке достаётся цвет: им красится корешок карточки, как у книжки
/// на полке, — по корешку и видно, из какой она стопки.
/// </summary>
public sealed class Board
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int Tint { get; set; }
}

public static class Spine
{
    /// <summary>Цвета корешков: читаются и в светлой, и в тёмной теме.</summary>
    public static readonly uint[] Colors =
    {
        0xFFE5484D, // красный
        0xFFF76B15, // оранжевый
        0xFFF5C400, // жёлтый
        0xFF30A46C, // зелёный
        0xFF12A594, // бирюзовый
        0xFF0090FF, // синий
        0xFF8E4EC6, // фиолетовый
        0xFFE93D82, // розовый
    };

    public static readonly string[] Names =
    {
        "красный", "оранжевый", "жёлтый", "зелёный", "бирюзовый", "синий", "фиолетовый", "розовый",
    };

    public static uint Color(int i) => Colors[((i % Colors.Length) + Colors.Length) % Colors.Length];
}

public sealed class BoardStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _file;
    private List<Board> _boards = new();

    public event Action? Changed;

    public BoardStore(string root)
    {
        _file = Path.Combine(root, "boards.json");
        Load();
    }

    public IReadOnlyList<Board> Boards => _boards;

    public Board? Find(Guid? id) => id == null ? null : _boards.FirstOrDefault(b => b.Id == id);

    public uint? ColorOf(Guid? id) => Find(id) is { } b ? Spine.Color(b.Tint) : null;

    public Board Add(string? name = null)
    {
        var board = new Board
        {
            Name = name ?? $"Стопка {_boards.Count + 1}",
            Tint = _boards.Count % Spine.Colors.Length,
        };
        _boards.Add(board);
        Save();
        return board;
    }

    public void Rename(Guid id, string name)
    {
        var clean = name.Trim();
        if (clean.Length == 0 || Find(id) is not { } b) return;
        b.Name = clean;
        Save();
    }

    public void Recolor(Guid id, int tint)
    {
        if (Find(id) is not { } b) return;
        b.Tint = tint;
        Save();
    }

    public void Remove(Guid id)
    {
        _boards.RemoveAll(b => b.Id == id);
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            AtomicFile.WriteAllText(_file, JsonSerializer.Serialize(_boards, Json));
        }
        catch { }
        Changed?.Invoke();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_file))
                _boards = JsonSerializer.Deserialize<List<Board>>(File.ReadAllText(_file), Json) ?? new();
        }
        catch { _boards = new(); }
    }
}
