using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledge.Core;

/// <summary>Клавиша, по которой открывается лента расширенного режима.</summary>
public enum LaneHotKey
{
    CtrlAltV,
    WinAltV,
    CtrlShiftV,
}

public static class LaneHotKeyExt
{
    public static string Title(this LaneHotKey k) => k switch
    {
        LaneHotKey.WinAltV => "Win+Alt+V",
        LaneHotKey.CtrlShiftV => "Ctrl+Shift+V",
        _ => "Ctrl+Alt+V",
    };
}

/// <summary>
/// Настройки полки. Пишутся на диск сразу при изменении — как UserDefaults
/// у macOS-версии.
/// </summary>
public sealed class Settings
{
    private sealed class Data
    {
        public bool KeepAfterDrag { get; set; } = true;
        // На Windows лента включена сразу: Ctrl+Alt+V работает с первого запуска.
        public bool WideMode { get; set; } = true;
        public bool CatchShots { get; set; } = true;
        public bool CatchClipboard { get; set; } = true;
        public ShelfEdge ShelfEdge { get; set; } = ShelfEdge.Left;
        /// <summary>Где вдоль грани стоит центр полки: доля рабочей области 0…1.</summary>
        public double? ShelfAlong { get; set; }
        public LaneHotKey HotKey { get; set; } = LaneHotKey.CtrlAltV;
        public bool Welcomed { get; set; }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string? _file;
    private readonly Data _d;

    public Settings(string? file)
    {
        _file = file;
        _d = Load(file) ?? new Data();
    }

    private static Data? Load(string? file)
    {
        if (file == null || !File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<Data>(File.ReadAllText(file), Json); }
        catch { return null; }
    }

    private void Save()
    {
        if (_file == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            AtomicFile.WriteAllText(_file, JsonSerializer.Serialize(_d, Json));
        }
        catch { /* настройки не записались — переживём до следующего раза */ }
    }

    /// <summary>Оставлять вещь на полке после того, как её утащили наружу.</summary>
    public bool KeepAfterDrag { get => _d.KeepAfterDrag; set { _d.KeepAfterDrag = value; Save(); } }

    /// <summary>Расширенный режим: лента, история, стопки.</summary>
    public bool WideMode { get => _d.WideMode; set { _d.WideMode = value; Save(); } }

    public bool CatchShots { get => _d.CatchShots; set { _d.CatchShots = value; Save(); } }

    public bool CatchClipboard { get => _d.CatchClipboard; set { _d.CatchClipboard = value; Save(); } }

    public LaneHotKey HotKey { get => _d.HotKey; set { _d.HotKey = value; Save(); } }

    /// <summary>Подсказку «полка живёт у левого края» уже показали.</summary>
    public bool Welcomed { get => _d.Welcomed; set { _d.Welcomed = value; Save(); } }

    public ShelfEdge ShelfEdge => _d.ShelfEdge;
    public double? ShelfAlong => _d.ShelfAlong;

    public void SetPlacement(ShelfEdge edge, double? along)
    {
        _d.ShelfEdge = edge;
        _d.ShelfAlong = along;
        Save();
    }

    /// <summary>Сколько записей буфера держим. В расширенном режиме история — смысл режима.</summary>
    public int HistoryLimit => WideMode ? 200 : 25;

    /// <summary>
    /// Убирать ли вещь после удачного перетаскивания. Переезд файла — особый
    /// случай: оригинал физически уехал, и строка на полке осталась бы пустой.
    /// </summary>
    public bool ShouldRemoveAfterDrag(bool moved) => moved || !KeepAfterDrag;
}

/// <summary>Запись файла целиком или никак: сначала во временный, потом подменой.</summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    public static void WriteAllBytes(string path, byte[] data)
    {
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }
}
