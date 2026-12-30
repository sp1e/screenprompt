using System.Drawing.Drawing2D;
using System.Globalization;

namespace ScreenPrompt;

/// <summary>Draws the interface icons from their outlines, in any color and size.</summary>
public static partial class UiIcons
{
    private sealed record Shape(GraphicsPath Path, bool Fill, bool Stroke, float Width);
    private static readonly Dictionary<UiIcon, Shape[]> parsed = [];

    /// <summary>Draws the icon inside the box. A disabled look is only another color.</summary>
    public static void Draw(Graphics g, UiIcon icon, RectangleF box, Color color)
    {
        if (icon == UiIcon.None || box.Width <= 0) return;
        if (!parsed.TryGetValue(icon, out var shapes)) parsed[icon] = shapes = Shapes[icon].Split('|').Select(Parse).ToArray();
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        using var brush = new SolidBrush(color);
        foreach (var shape in shapes)
        {
            if (shape.Fill) g.FillPath(brush, shape.Path);
            if (!shape.Stroke) continue;
            using var pen = new Pen(color, shape.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawPath(pen, shape.Path);
        }
        g.Restore(state);
    }

    private static Shape Parse(string text)
    {
        var split = text.IndexOf(' ');
        var width = split > 1 ? float.Parse(text.AsSpan(1, split - 1), CultureInfo.InvariantCulture) : 1.7f;
        return new(Outline(text[(split + 1)..]), text[0] is 'f' or 'b', text[0] is 's' or 'b', width);
    }

    /// <summary>Reads the path commands M, L, H, V, A, C, S and Z, absolute and relative.</summary>
    internal static GraphicsPath Outline(string data)
    {
        var path = new GraphicsPath(FillMode.Winding);
        var reader = new PathReader(data);
        PointF at = default, start = default, control = default;
        while (reader.Next() is { } command)
        {
            var relative = char.IsLower(command);
            var from = relative ? at : PointF.Empty;
            PointF Point() { var x = reader.Number(); return new(from.X + x, from.Y + reader.Number()); }
            var next = at;
            switch (char.ToUpperInvariant(command))
            {
                case 'M': path.StartFigure(); at = start = control = Point(); continue;
                case 'Z': path.CloseFigure(); at = control = start; continue;
                case 'H': next = new(from.X + reader.Number(), at.Y); break;
                case 'V': next = new(at.X, from.Y + reader.Number()); break;
                case 'L': next = Point(); break;
                case 'C' or 'S':
                    var first = char.ToUpperInvariant(command) == 'S' ? new PointF(2 * at.X - control.X, 2 * at.Y - control.Y) : Point();
                    var second = Point(); next = Point();
                    path.AddBezier(at, first, second, next);
                    at = next; control = second; continue;
                case 'A':
                    var radius = new SizeF(reader.Number(), reader.Number()); reader.Number();
                    var large = reader.Flag(); var clockwise = reader.Flag(); next = Point();
                    AddArc(path, at, next, radius, large, clockwise);
                    at = control = next; continue;
                default: throw new FormatException("Okänt ritkommando: " + command);
            }
            path.AddLine(at, next); at = control = next;
        }
        return path;
    }

    private static void AddArc(GraphicsPath path, PointF from, PointF to, SizeF radius, bool large, bool clockwise)
    {
        // Center form of an unrotated elliptical arc, from the SVG specification's conversion.
        double rx = radius.Width, ry = radius.Height, x = (from.X - to.X) / 2d, y = (from.Y - to.Y) / 2d;
        var grow = x * x / (rx * rx) + y * y / (ry * ry);
        if (grow > 1) { rx *= Math.Sqrt(grow); ry *= Math.Sqrt(grow); }
        var part = rx * rx * y * y + ry * ry * x * x;
        var factor = part == 0 ? 0 : Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - part) / part)) * (large == clockwise ? -1 : 1);
        double cx = factor * rx * y / ry, cy = -factor * ry * x / rx;
        double begin = Math.Atan2((y - cy) / ry, (x - cx) / rx), end = Math.Atan2((-y - cy) / ry, (-x - cx) / rx), sweep = end - begin;
        if (clockwise && sweep < 0) sweep += Math.PI * 2;
        if (!clockwise && sweep > 0) sweep -= Math.PI * 2;
        double middleX = cx + (from.X + to.X) / 2d, middleY = cy + (from.Y + to.Y) / 2d;
        path.AddArc((float)(middleX - rx), (float)(middleY - ry), (float)(rx * 2), (float)(ry * 2), (float)(begin * 180 / Math.PI), (float)(sweep * 180 / Math.PI));
    }

    private sealed class PathReader(string data)
    {
        private int position;
        private char command;

        public char? Next()
        {
            Skip();
            if (position >= data.Length) return null;
            if (char.IsAsciiLetter(data[position])) return command = data[position++];
            // Numbers without a letter repeat the command; after a move they are lines.
            return command = command switch { 'M' => 'L', 'm' => 'l', _ => command };
        }
        public bool Flag() { Skip(); return data[position++] == '1'; }
        public float Number()
        {
            Skip();
            var begin = position;
            if (position < data.Length && data[position] is '-' or '+') position++;
            var dot = false;
            while (position < data.Length && (char.IsAsciiDigit(data[position]) || data[position] == '.' && !dot)) dot |= data[position++] == '.';
            return float.Parse(data.AsSpan(begin, position - begin), CultureInfo.InvariantCulture);
        }
        private void Skip() { while (position < data.Length && data[position] is ' ' or ',') position++; }
    }
}
