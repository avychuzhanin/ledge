namespace Ledge.Core;

/// <summary>Что показываем в ленте: только текст, только картинки и так далее.</summary>
public enum KindFilter { All, Text, Image, Link, File }

public static class KindFilterExt
{
    public static readonly KindFilter[] AllCases =
        { KindFilter.All, KindFilter.Text, KindFilter.Image, KindFilter.Link, KindFilter.File };

    public static string Title(this KindFilter f) => f switch
    {
        KindFilter.Text => "Текст",
        KindFilter.Image => "Картинки",
        KindFilter.Link => "Ссылки",
        KindFilter.File => "Файлы",
        _ => "Всё подряд",
    };

    public static bool Matches(this KindFilter f, ShelfItem item) => f switch
    {
        KindFilter.Text => item.Kind == ShelfKind.Text,
        KindFilter.Image => item.Kind == ShelfKind.Image,
        KindFilter.Link => item.Kind == ShelfKind.Link,
        KindFilter.File => item.Kind is ShelfKind.File or ShelfKind.Folder,
        _ => true,
    };

    /// <summary>Что реально видно в ленте: стопка, фильтр по виду, поиск.</summary>
    public static List<ShelfItem> Visible(IEnumerable<ShelfItem> items, Guid? board, KindFilter filter,
                                          string query, Func<string, string?>? appName = null)
    {
        var q = query.Trim().ToLowerInvariant();
        return items.Where(item =>
        {
            if (board != null && item.Board != board) return false;
            if (!filter.Matches(item)) return false;
            return q.Length == 0 || item.Haystack(appName).Contains(q);
        }).ToList();
    }
}
