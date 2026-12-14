namespace Ledge.Core;

/// <summary>Точка на экране в физических пикселях (ось y — вниз, как у Windows).</summary>
public readonly record struct PointD(double X, double Y);

/// <summary>Прямоугольник в физических пикселях экрана.</summary>
public readonly record struct RectD(double X, double Y, double W, double H)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + W;
    public double Bottom => Y + H;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public bool IsEmpty => W <= 0 || H <= 0;

    public bool Contains(PointD p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;

    public RectD Inflate(double dx, double dy) => new(X - dx, Y - dy, W + dx * 2, H + dy * 2);

    public bool Intersects(RectD o) => o.Left < Right && Left < o.Right && o.Top < Bottom && Top < o.Bottom;

    public static RectD FromLTRB(double l, double t, double r, double b) => new(l, t, r - l, b - t);
}

/// <summary>Монитор: весь прямоугольник, рабочая область (без панели задач) и масштаб.</summary>
public readonly record struct ScreenInfo(RectD Bounds, RectD Work, double Scale);

public enum ShelfEdge { Left, Right, Top, Bottom }

public static class EdgeExt
{
    public static bool IsVertical(this ShelfEdge e) => e is ShelfEdge.Left or ShelfEdge.Right;
}
