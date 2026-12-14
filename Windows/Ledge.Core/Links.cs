using System.Text;

namespace Ledge.Core;

/// <summary>
/// Ссылки живут на полке файлом-ярлыком .url — Windows-родня .webloc:
/// браузер по нему откроет сайт, Проводник положит ярлык.
/// </summary>
public static class Links
{
    public static string UrlFile(string address) =>
        "[InternetShortcut]\r\nURL=" + address + "\r\n";

    /// <summary>Адрес внутри .url, чтобы в карточке показать сам сайт.</summary>
    public static string? ReadUrlFile(string path)
    {
        try
        {
            bool inSection = false;
            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith('['))
                {
                    inSection = line.Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inSection && line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    return line[4..].Trim();
            }
        }
        catch { }
        return null;
    }

    /// <summary>Текст — это одна ссылка на сайт, и ничего больше.</summary>
    public static bool IsBareLink(string text, out Uri? uri)
    {
        uri = null;
        var t = text.Trim();
        if (t.Length is 0 or > 4096) return false;
        if (t.Any(char.IsWhiteSpace)) return false;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
        if (string.IsNullOrEmpty(u.Host)) return false;
        uri = u;
        return true;
    }

    /// <summary>Скопированный SVG-код — это вектор, а не просто текст.</summary>
    public static bool LooksLikeSvg(string text)
    {
        var head = text.TrimStart();
        if (head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)) return true;
        return head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            && head.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Имя для сайта: хост без www.</summary>
    public static string HostName(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var u) && !string.IsNullOrEmpty(u.Host))
            return u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
        return "Ссылка";
    }
}

/// <summary>Имена файлов, которые Windows примет.</summary>
public static class FileNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static string Clean(string name, int max = 48)
    {
        var sb = new StringBuilder(name.Length);
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        foreach (var c in name)
            sb.Append(bad.Contains(c) || char.IsControl(c) ? '-' : c);
        var s = sb.ToString().Trim();
        if (s.Length > max) s = s[..max].Trim();
        s = s.TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(s)) s = "Без имени";
        if (Reserved.Contains(s)) s = "_" + s;
        return s;
    }

    /// <summary>Свободное имя в папке: «Картинка», «Картинка 2», «Картинка 3»…</summary>
    public static string Unique(string dir, string baseName, string ext)
    {
        var b = Clean(baseName);
        ext = ext.TrimStart('.');
        var candidate = Path.Combine(dir, $"{b}.{ext}");
        for (int n = 2; File.Exists(candidate) || Directory.Exists(candidate); n++)
            candidate = Path.Combine(dir, $"{b} {n}.{ext}");
        return candidate;
    }
}
