namespace Ledge.Core;

/// <summary>
/// Размеры полки в независимых от масштаба единицах (DIP). На экране они
/// умножаются на масштаб монитора. Скругления — как у Windows 11.
/// </summary>
public static class M
{
    public const double CardW = 262;
    public const double Radius = 8;
    /// <summary>Отступ подсветки строки от края карточки.</summary>
    public const double Inset = 6;
    public const double InnerRadius = 4;

    public const double EdgeGap = 10;    // отступ карточки от торца экрана
    public const double HotZone = 4;     // полоска у края, будящая полку
    public const double HotBand = 460;   // высота «привычного места» у левой грани

    public const double GrabH = 20;      // полоска-хваталка сверху
    public const double HeaderH = 34;
    public const double RowH = 56;
    public const double PadBot = 10;
    public const double EmptyH = 112;
    public const int MaxRows = 7;
    public const double Thumb = 40;
    public const double Pad = 16;        // поля контента
    public const double TextInset = 66;  // куда сдвинут разделитель
    public const double Gutter = 40;     // поле под тень со всех сторон
    public const double PeekW = 380;     // быстрое превью по клику
    public const double PeekH = 300;
    public const double PeekGap = 12;
    public const double TeasePeek = 34;  // сколько торчит краешка при «я тут»

    public static double CardHeight(int rows)
    {
        var list = rows == 0 ? EmptyH : Math.Min(rows, MaxRows) * RowH;
        return GrabH + HeaderH + list + PadBot;
    }
}

/// <summary>
/// Метрики расширенного режима: у боковых граней — колонка в два ряда,
/// у верхней и нижней — лента.
/// </summary>
public static class W
{
    public const double CardW = 194;
    public const double CardH = 186;      // карточка в колонке
    public const double BandCardH = 288;  // карточка в ленте
    public const double CardRadius = 8;
    public const double Spine = 3;        // корешок стопки

    public const double Pad = 14;
    public const double Gap = 12;
    public const double BarH = 48;        // строка над лентой
    public const double BarTallH = 86;    // у боковых граней она в два этажа
    public const double FootH = 24;
    public const double HeadH = 28;

    public static double ColW => Pad * 2 + CardW * 2 + Gap;
    public static double StripH => BarH + Pad * 2 + BandCardH;
    public static double ColMinH => BarTallH + Pad * 2 + CardH;

    public const double PeekPad = 28;
}
