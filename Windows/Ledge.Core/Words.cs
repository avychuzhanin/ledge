using System.Globalization;

namespace Ledge.Core;

public static class Plural
{
    public static string Ru(long n, string one, string few, string many)
    {
        long hundred = Math.Abs(n) % 100, ten = Math.Abs(n) % 10;
        if (hundred is >= 11 and <= 14) return many;
        if (ten == 1) return one;
        if (ten is >= 2 and <= 4) return few;
        return many;
    }
}

/// <summary>Вес файла по-человечески, в тех же единицах, что и Проводник.</summary>
public static class Bytes
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static string Str(long n)
    {
        n = Math.Max(0, n);
        if (n < 1024) return $"{n} {Plural.Ru(n, "байт", "байта", "байт")}";
        double kb = n / 1024.0;
        if (kb < 1000) return $"{Math.Round(kb).ToString("0", Ru)} КБ";
        double mb = kb / 1024.0;
        if (mb < 1000) return $"{mb.ToString(mb < 10 ? "0.#" : "0", Ru)} МБ";
        double gb = mb / 1024.0;
        return $"{gb.ToString(gb < 10 ? "0.##" : "0.#", Ru)} ГБ";
    }
}

public static class When
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Когда попало на полку — коротко и по-человечески.</summary>
    public static string Label(DateTime addedUtc, DateTime nowUtc)
    {
        var s = (long)(nowUtc - addedUtc).TotalSeconds;
        if (s < 60) return "только что";
        var m = s / 60;
        if (m < 60) return $"{m} {Plural.Ru(m, "минуту", "минуты", "минут")} назад";
        var h = m / 60;
        if (h < 24) return $"{h} {Plural.Ru(h, "час", "часа", "часов")} назад";
        var d = h / 24;
        if (d < 7) return $"{d} {Plural.Ru(d, "день", "дня", "дней")} назад";
        return addedUtc.ToLocalTime().ToString("d MMMM", Ru);
    }

    /// <summary>Метка времени для имён файлов: без двоеточий, их Windows не пускает в имя.</summary>
    public static string Stamp(DateTime local) => local.ToString("dd-MM HH-mm-ss", CultureInfo.InvariantCulture);
}
