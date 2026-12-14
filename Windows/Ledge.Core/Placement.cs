namespace Ledge.Core;

/// <summary>
/// Полка живёт только на гранях экрана, на одном и том же отступе.
/// Куда её переставили — оттуда она и вызывается касанием курсора к грани.
/// Всё считается в физических пикселях экрана; ось y смотрит вниз.
/// </summary>
public sealed class Placement
{
    private const double Slack = 40;   // запас зоны вызова вдоль грани, DIP

    private readonly Settings? _settings;

    public ShelfEdge Edge { get; private set; } = ShelfEdge.Left;
    /// <summary>Центр полки вдоль грани, доля рабочей области. null — посередине.</summary>
    public double? Along { get; private set; }

    public Placement(Settings? settings)
    {
        _settings = settings;
        if (settings == null) return;
        Edge = settings.ShelfEdge;
        Along = settings.ShelfAlong;
    }

    public void Reset()
    {
        Edge = ShelfEdge.Left;
        Along = null;
        _settings?.SetPlacement(Edge, null);
    }

    private void Save() => _settings?.SetPlacement(Edge, Along);

    /// <summary>Полка стоит в привычном месте — у левой грани посередине.</summary>
    public bool IsAtHome(ScreenInfo s)
    {
        if (Along == null) return true;
        if (Edge != ShelfEdge.Left) return false;
        var y = s.Work.Top + Along.Value * s.Work.H;
        return Math.Abs(y - s.Work.CenterY) <= M.HotBand * s.Scale / 2;
    }

    // MARK: геометрия

    /// <summary>Прямоугольник карточки на экране.</summary>
    public RectD CardRect(ScreenInfo s, int rows) => CardRect(s, M.CardW, M.CardHeight(rows));

    public RectD CardRect(ScreenInfo s, double wDip, double hDip)
    {
        double w = wDip * s.Scale, h = hDip * s.Scale, gap = M.EdgeGap * s.Scale;
        var vf = s.Work;
        switch (Edge)
        {
            case ShelfEdge.Left:
            case ShelfEdge.Right:
            {
                var value = Along is { } a ? vf.Top + a * vf.H : vf.CenterY;
                var x = Edge == ShelfEdge.Left ? vf.Left + gap : vf.Right - gap - w;
                var mid = Clamp(value, vf.Top + h / 2, vf.Bottom - h / 2);
                return new RectD(Math.Round(x), Math.Round(mid - h / 2), Math.Round(w), Math.Round(h));
            }
            default:
            {
                var value = Along is { } a ? vf.Left + a * vf.W : vf.CenterX;
                var y = Edge == ShelfEdge.Top ? vf.Top + gap : vf.Bottom - gap - h;
                var mid = Clamp(value, vf.Left + w / 2, vf.Right - w / 2);
                return new RectD(Math.Round(mid - w / 2), Math.Round(y), Math.Round(w), Math.Round(h));
            }
        }
    }

    /// <summary>Окно — карточка плюс поле под тень со всех сторон.</summary>
    public RectD WindowFrame(ScreenInfo s, int rows)
    {
        var g = Math.Round(M.Gutter * s.Scale);
        return CardRect(s, rows).Inflate(g, g);
    }

    /// <summary>Пользователь тянет полку: прилипаем к ближайшей грани.</summary>
    public RectD Snap(ScreenInfo s, PointD windowOrigin, int rows)
    {
        double g = Math.Round(M.Gutter * s.Scale);
        double w = M.CardW * s.Scale, h = M.CardHeight(rows) * s.Scale;
        var c = new PointD(windowOrigin.X + g + w / 2, windowOrigin.Y + g + h / 2);
        var vf = s.Work;
        var d = new (ShelfEdge edge, double dist)[]
        {
            (ShelfEdge.Left, c.X - vf.Left), (ShelfEdge.Right, vf.Right - c.X),
            (ShelfEdge.Top, c.Y - vf.Top), (ShelfEdge.Bottom, vf.Bottom - c.Y),
        };
        Edge = d.MinBy(x => x.dist).edge;
        Along = Edge.IsVertical()
            ? Clamp((c.Y - vf.Top) / vf.H, 0, 1)
            : Clamp((c.X - vf.Left) / vf.W, 0, 1);
        Save();
        return WindowFrame(s, rows);
    }

    /// <summary>
    /// Насколько увести карточку за свою грань, чтобы торчал только краешек.
    /// Считаем от физической грани экрана, иначе из-за панели задач «краешек»
    /// выходит в треть карточки. Результат — в DIP, для сдвига содержимого.
    /// </summary>
    public (double dx, double dy) TeaseOffset(ScreenInfo s, int rows)
    {
        var card = CardRect(s, rows);
        var f = s.Bounds;
        var peek = M.TeasePeek * s.Scale;
        return Edge switch
        {
            ShelfEdge.Left => (((f.Left + peek) - card.Right) / s.Scale, 0),
            ShelfEdge.Right => (((f.Right - peek) - card.Left) / s.Scale, 0),
            ShelfEdge.Top => (0, ((f.Top + peek) - card.Bottom) / s.Scale),
            _ => (0, ((f.Bottom - peek) - card.Top) / s.Scale),
        };
    }

    /// <summary>Сдвиг, на который карточка уезжает целиком за свою грань (DIP).</summary>
    public static (double dx, double dy) Away(ShelfEdge edge, double wDip, double hDip) => edge switch
    {
        ShelfEdge.Left => (-(wDip + M.Gutter), 0),
        ShelfEdge.Right => (wDip + M.Gutter, 0),
        ShelfEdge.Top => (0, -(hDip + M.Gutter)),
        _ => (0, hDip + M.Gutter),
    };

    /// <summary>
    /// Живая зона: карточка плюс полоса до самой грани экрана. Без неё полка
    /// у нижней грани пряталась сразу — курсор на краю, а карточка над панелью задач.
    /// </summary>
    public RectD LiveRect(ScreenInfo s, int rows)
    {
        var pad = 12 * s.Scale;
        var r = CardRect(s, rows).Inflate(pad, pad);
        var f = s.Bounds;
        return Edge switch
        {
            ShelfEdge.Left => RectD.FromLTRB(f.Left, r.Top, r.Right, r.Bottom),
            ShelfEdge.Right => RectD.FromLTRB(r.Left, r.Top, f.Right, r.Bottom),
            ShelfEdge.Top => RectD.FromLTRB(r.Left, f.Top, r.Right, r.Bottom),
            _ => RectD.FromLTRB(r.Left, r.Top, r.Right, f.Bottom),
        };
    }

    // MARK: зоны вызова

    /// <summary>Курсор коснулся грани там, где лежит полка.</summary>
    public bool HotContains(ScreenInfo s, PointD p, int rows)
    {
        var card = CardRect(s, rows);
        var f = s.Bounds;
        var vf = s.Work;
        var zone = M.HotZone * s.Scale;
        var slack = Slack * s.Scale;
        // Курсор не заходит дальше последнего пикселя: Right − 1 и Bottom − 1.
        return Edge switch
        {
            ShelfEdge.Left => p.X <= f.Left + zone && Band(p.Y, card.Top, card.Bottom, slack),
            ShelfEdge.Right => p.X >= f.Right - 1 - zone && Band(p.Y, card.Top, card.Bottom, slack),
            ShelfEdge.Top => p.Y <= vf.Top + zone && Band(p.X, card.Left, card.Right, slack),
            _ => p.Y >= vf.Bottom - 1 - zone && Band(p.X, card.Left, card.Right, slack),
        };
    }

    /// <summary>Курсор пошёл в привычное место — левая грань по центру.</summary>
    public bool HomeContains(ScreenInfo s, PointD p) =>
        p.X <= s.Bounds.Left + M.HotZone * s.Scale
        && Math.Abs(p.Y - s.Work.CenterY) <= M.HotBand * s.Scale / 2;

    private static bool Band(double v, double lo, double hi, double slack) => v >= lo - slack && v <= hi + slack;

    internal static double Clamp(double v, double lo, double hi) => lo > hi ? (lo + hi) / 2 : Math.Min(Math.Max(v, lo), hi);

    // MARK: лента расширенного режима

    /// <summary>
    /// Панель ленты прижата к той же грани, где стоит полка. У верхней и нижней —
    /// лента во всю ширину, у боковых — колонка в два ряда: она вырастает оттуда,
    /// где лежит полка, и ровно настолько, сколько нужно карточкам.
    /// Возвращает прямоугольник панели на экране и её размер в DIP.
    /// </summary>
    public (RectD panel, double wDip, double hDip) WidePanel(ScreenInfo s, int visibleCount)
    {
        var vf = s.Work;
        var sc = s.Scale;
        var gap = M.EdgeGap * sc;
        switch (Edge)
        {
            case ShelfEdge.Left:
            case ShelfEdge.Right:
            {
                var rows = Math.Max(1, (int)Math.Ceiling(visibleCount / 2.0));
                var full = W.BarTallH + W.Pad * 2 + rows * W.CardH + (rows - 1) * W.Gap;
                var hDip = Clamp(full, W.ColMinH, vf.H / sc - M.EdgeGap * 2);
                var wDip = W.ColW;
                double w = wDip * sc, h = hDip * sc;
                var x = Edge == ShelfEdge.Left ? vf.Left + gap : vf.Right - gap - w;
                var mid = Clamp(CardRect(s, 0).CenterY, vf.Top + h / 2, vf.Bottom - h / 2);
                return (new RectD(Math.Round(x), Math.Round(mid - h / 2), Math.Round(w), Math.Round(h)), wDip, hDip);
            }
            default:
            {
                var wDip = vf.W / sc - M.EdgeGap * 2;
                var hDip = W.StripH;
                double w = wDip * sc, h = hDip * sc;
                var y = Edge == ShelfEdge.Top ? vf.Top + gap : vf.Bottom - gap - h;
                return (new RectD(Math.Round(vf.Left + gap), Math.Round(y), Math.Round(w), Math.Round(h)), wDip, hDip);
            }
        }
    }
}
