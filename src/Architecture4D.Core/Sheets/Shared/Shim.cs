using System.Text.Json.Serialization;

namespace Architecture4D.Core.Sheets.Shared;

// Civil Survey 4D's sheet model is written against WPF's Point, Rect and Color. These are the few members
// it uses, so the model files stay the same as Civil's and its files read alike in both programs. Sheet
// inches here run right and DOWN from the top-left corner, as in Civil; SheetRenderer turns them over.

public readonly record struct Point(double X, double Y);

public readonly record struct Size(double Width, double Height);

public readonly record struct Color(byte R, byte G, byte B)
{
    public static Color FromRgb(byte r, byte g, byte b) => new(r, g, b);
}

public readonly struct Rect
{
    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }

    public Rect(double x, double y, double width, double height)
    {
        X = x; Y = y; Width = Math.Max(0, width); Height = Math.Max(0, height); _empty = false;
    }

    public Rect(Point a, Point b) : this(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) { }

    private readonly bool _empty;
    private Rect(bool empty) { X = Y = Width = Height = 0; _empty = empty; }
    public static Rect Empty { get; } = new(true);
    [JsonIgnore] public bool IsEmpty => _empty;

    [JsonIgnore] public double Left => X;
    [JsonIgnore] public double Top => Y;
    [JsonIgnore] public double Right => X + Width;
    [JsonIgnore] public double Bottom => Y + Height;
    [JsonIgnore] public Point TopLeft => new(X, Y);
    [JsonIgnore] public Point TopRight => new(Right, Y);
    [JsonIgnore] public Point BottomLeft => new(X, Bottom);
    [JsonIgnore] public Point BottomRight => new(Right, Bottom);
    [JsonIgnore] public Size Size => new(Width, Height);

    public bool Contains(Point p) => !_empty && p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
    public bool Contains(Rect r) => !_empty && !r._empty && r.X >= X && r.Right <= Right && r.Y >= Y && r.Bottom <= Bottom;
    public bool IntersectsWith(Rect r) => !_empty && !r._empty && r.X <= Right && r.Right >= X && r.Y <= Bottom && r.Bottom >= Y;
}

public readonly record struct TemplateStroke(Point A, Point B, double Weight = 1);

public readonly record struct TemplateWords(string Text, Point At, double Height = 0.1);
