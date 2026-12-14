using System.Text.Json.Serialization;

namespace Ledge.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShelfSource
{
    Drop,   // притащили мышкой
    Shot,   // снимок экрана
    Clip,   // скопировали в буфер
}

/// <summary>Чем вещь является на вид — этим и различаются карточки в ленте.</summary>
public enum ShelfKind { Text, Image, Link, Folder, File }

/// <summary>
/// Одна вещь на полке. Файлы держим ссылкой на оригинал, картинки и векторы
/// из буфера материализуем в свою папку (Owned), а простой текст живёт прямо
/// в списке — без файла, чтобы вытаскиваться обратно текстом.
/// </summary>
public sealed class ShelfItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? Path { get; init; }
    public string? Text { get; init; }
    public string Name { get; init; } = "";
    public bool Owned { get; init; }
    public DateTime AddedAt { get; init; } = DateTime.UtcNow;
    public ShelfSource Source { get; init; } = ShelfSource.Drop;
    /// <summary>В какой стопке лежит. Вещи из стопок история буфера не выдавливает.</summary>
    public Guid? Board { get; set; }
    /// <summary>Откуда скопировали — путь к программе, которая была впереди.</summary>
    public string? AppId { get; set; }

    public static ShelfItem FromFile(string path, bool owned, ShelfSource source = ShelfSource.Drop,
                                     string? appId = null) => new()
    {
        Path = path,
        Name = System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : path,
        Owned = owned,
        Source = source,
        AppId = appId,
    };

    public static ShelfItem FromText(string text, ShelfSource source = ShelfSource.Drop,
                                     string? appId = null) => new()
    {
        Text = text,
        Name = Title(text),
        Source = source,
        AppId = appId,
    };

    /// <summary>Та же вещь заново — после правки файла. Стопка и источник остаются.</summary>
    public ShelfItem Refreshed() => new()
    {
        Id = Id,
        Path = Path,
        Text = Text,
        Name = Name,
        Owned = Owned,
        AddedAt = AddedAt,
        Source = Source,
        Board = Board,
        AppId = AppId,
    };

    // MARK: вид вещи

    public static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".tif", ".tiff", ".webp",
        ".heic", ".heif", ".avif", ".ico",
    };

    public static readonly HashSet<string> VideoExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg",
    };

    public static readonly HashSet<string> TextExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".json", ".xml", ".csv", ".tsv", ".log", ".ini", ".cfg",
        ".conf", ".yaml", ".yml", ".toml", ".svg", ".html", ".htm", ".css", ".js", ".ts",
        ".jsx", ".tsx", ".cs", ".py", ".rb", ".go", ".rs", ".swift", ".kt", ".java", ".c",
        ".h", ".cpp", ".hpp", ".sql", ".sh", ".ps1", ".bat", ".cmd", ".gitignore", ".env",
    };

    [JsonIgnore] public string Ext => Path == null ? "" : System.IO.Path.GetExtension(Path);

    [JsonIgnore] public bool IsText => Text != null;

    /// <summary>Картинку можно разметить карандашом прямо с полки (SVG — нет).</summary>
    [JsonIgnore] public bool IsImage => Path != null && ImageExt.Contains(Ext) && !IsFolder;

    [JsonIgnore] public bool IsVideo => Path != null && VideoExt.Contains(Ext);

    [JsonIgnore] public bool IsLink => Path != null && Ext.Equals(".url", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore] public bool IsFolder => Path != null && Directory.Exists(Path);

    [JsonIgnore]
    public ShelfKind Kind =>
        IsText ? ShelfKind.Text
        : IsLink ? ShelfKind.Link
        : IsImage ? ShelfKind.Image
        : IsFolder ? ShelfKind.Folder
        : ShelfKind.File;

    [JsonIgnore] public string? LinkAddress => IsLink ? Links.ReadUrlFile(Path!) : null;

    /// <summary>
    /// Вещь на месте. Флешку вынули или сетевая папка недоступна — считаем,
    /// что файл есть: иначе полка молча съест то, что на ней лежало.
    /// </summary>
    [JsonIgnore]
    public bool Exists
    {
        get
        {
            if (Text != null) return true;
            if (Path == null) return false;
            if (File.Exists(Path) || Directory.Exists(Path)) return true;
            try
            {
                var root = System.IO.Path.GetPathRoot(Path);
                if (string.IsNullOrEmpty(root)) return false;
                if (root.StartsWith(@"\\")) return !Directory.Exists(root);
                return !Directory.Exists(root);
            }
            catch { return false; }
        }
    }

    [JsonIgnore]
    public long ByteSize
    {
        get
        {
            if (Text != null) return System.Text.Encoding.UTF8.GetByteCount(Text);
            try { return Path != null && File.Exists(Path) ? new FileInfo(Path).Length : 0; }
            catch { return 0; }
        }
    }

    private int FolderCount()
    {
        try { return Directory.EnumerateFileSystemEntries(Path!).Take(10_000).Count(); }
        catch { return 0; }
    }

    [JsonIgnore]
    public string Subtitle
    {
        get
        {
            if (Text != null)
            {
                var n = Text.Length;
                return $"текст · {n} {Plural.Ru(n, "знак", "знака", "знаков")}";
            }
            if (IsFolder)
            {
                var n = FolderCount();
                return n == 0 ? "папка · пусто" : $"папка · {n}";
            }
            return Bytes.Str(ByteSize);
        }
    }

    /// <summary>Как система называет вид файла («Файл PNG»). Подставляет приложение.</summary>
    public static Func<string, string?>? TypeName;

    [JsonIgnore]
    public string KindLabel
    {
        get
        {
            if (IsText) return "текст";
            if (Path == null) return "";
            if (IsLink) return "ссылка";
            if (IsFolder) return "папка";
            return TypeName?.Invoke(Path) ?? Ext.TrimStart('.').ToUpperInvariant();
        }
    }

    /// <summary>
    /// Мера вещи для карточки: у текста — знаки, у картинки — пиксели,
    /// у файла — вес. Пиксели читаем из заголовка, не грузя картинку.
    /// </summary>
    [JsonIgnore]
    public string Measure
    {
        get
        {
            if (Text != null)
            {
                var n = Text.Length;
                return $"{n} {Plural.Ru(n, "знак", "знака", "знаков")}";
            }
            if (IsImage && ImageHeader.TryGetSize(Path!, out var w, out var h))
                return $"{w} × {h}";
            if (IsFolder) return Subtitle;
            return Bytes.Str(ByteSize);
        }
    }

    public string WhenLabel(DateTime nowUtc) => When.Label(AddedAt, nowUtc);

    /// <summary>По чему ищем: имя, содержимое, вид, программа-источник.</summary>
    public string Haystack(Func<string, string?>? appName = null) =>
        string.Join(' ', Name, Text ?? "", Path ?? "", KindLabel, LinkAddress ?? "",
                    AppId != null ? appName?.Invoke(AppId) ?? "" : "").ToLowerInvariant();

    /// <summary>Заголовок куска текста — первая непустая строка.</summary>
    internal static string Title(string text)
    {
        var line = text.Split('\n', '\r')
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.Length > 0) ?? "Текст";
        return line.Length > 44 ? line[..44] + "…" : line;
    }

    /// <summary>Чем отличаем одну вещь от другой: файл — путём, текст — содержимым.</summary>
    [JsonIgnore]
    public string Key => Path != null ? NormalizePath(Path) : "текст:" + (Text ?? "");

    public static string NormalizePath(string p)
    {
        try { p = System.IO.Path.GetFullPath(p); } catch { }
        return p.TrimEnd('\\', '/').ToLowerInvariant();
    }
}
