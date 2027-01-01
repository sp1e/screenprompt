using System.Globalization;

namespace ScreenPrompt;

/// <summary>What the area selection draws above the frozen screen: the shade, the chosen area and the instruction.
/// The colors are the same in both themes, since the picture below can be anything.</summary>
internal static class CaptureShade
{
    private static readonly Color Ink = Color.FromArgb(27, 26, 23), Paper = Color.FromArgb(242, 242, 239);
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    /// <summary>Draws everything at once above a picture of the screen.</summary>
    public static void Paint(Graphics g, Control owner, Rectangle all, Rectangle selected, Rectangle screen)
    {
        using (var around = g.Clip)
        {
            if (Chosen(selected)) g.ExcludeClip(selected);
            Dim(g, all);
            g.Clip = around;
        }
        Mark(g, owner, all, selected, screen);
    }

    public static bool Chosen(Rectangle selected) => selected is { Width: > 0, Height: > 0 };
    public static void Dim(Graphics g, Rectangle all)
    {
        using var shade = new SolidBrush(Color.FromArgb(153, 10, 11, 12));
        g.FillRectangle(shade, all);
    }

    /// <summary>The frame, the size of the area and the instruction, which stands on the given screen.</summary>
    public static void Mark(Graphics g, Control owner, Rectangle all, Rectangle selected, Rectangle screen)
    {
        if (Chosen(selected)) { Outline(g, owner, selected); Measure(g, owner, all, selected); }
        var hint = HintBox(owner, screen);
        // The instruction must not hide what the user is about to capture.
        if (!hint.IntersectsWith(selected) && g.IsVisible(hint)) Hint(g, owner, hint);
    }

    /// <summary>Everything that Mark draws for one area. The instruction only counts when the area makes it disappear.</summary>
    public static Region Marked(Control owner, Rectangle all, Rectangle selected, Rectangle screen)
    {
        var hint = HintBox(owner, screen);
        var marked = new Region(hint.IntersectsWith(selected) ? hint : Rectangle.Empty);
        if (!Chosen(selected)) return marked;
        using var frame = new Region(Rectangle.Inflate(selected, FrameWidth(owner), FrameWidth(owner)));
        frame.Exclude(selected);
        marked.Union(frame); marked.Union(SizeBox(owner, all, selected));
        return marked;
    }

    private static int FrameWidth(Control owner) => Ui.Scale(owner, 3) + Math.Max(1, Ui.Scale(owner, 1));
    // Both lines lie outside the area, so that they never cover what is captured.
    private static void Outline(Graphics g, Control owner, Rectangle selected)
    {
        int line = Ui.Scale(owner, 3), edge = Math.Max(1, Ui.Scale(owner, 1));
        Frame(g, Rectangle.Inflate(selected, line + edge, line + edge), edge, Ink);
        Frame(g, Rectangle.Inflate(selected, line, line), line, Palette.For(ThemeChoice.Light).Accent);
    }
    private static void Frame(Graphics g, Rectangle box, int width, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, box.Left, box.Top, box.Width, width);
        g.FillRectangle(brush, box.Left, box.Bottom - width, box.Width, width);
        g.FillRectangle(brush, box.Left, box.Top + width, width, box.Height - width * 2);
        g.FillRectangle(brush, box.Right - width, box.Top + width, width, box.Height - width * 2);
    }

    private static string SizeText(Rectangle selected) => $"{selected.Width.ToString("N0", Swedish)} × {selected.Height.ToString("N0", Swedish)}";
    private static Rectangle SizeBox(Control owner, Rectangle all, Rectangle selected)
    {
        var text = Ui.Measure(SizeText(selected), Ui.FontFor(owner, TextStep.Strong14));
        var box = new Rectangle(selected.Left, 0, text.Width + Ui.Scale(owner, 8) * 2 + 1, text.Height + Ui.Scale(owner, 4) * 2);
        int away = FrameWidth(owner) + Ui.Scale(owner, 4);
        box.Y = selected.Top - away - box.Height;
        if (box.Top < all.Top) box.Y = selected.Bottom + away;
        if (box.Bottom > all.Bottom) box.Y = selected.Top + Ui.Scale(owner, 4); // No room outside an area as tall as the screen.
        box.X = Math.Max(all.Left, Math.Min(box.X, all.Right - box.Width));
        return box;
    }
    private static void Measure(Graphics g, Control owner, Rectangle all, Rectangle selected)
    {
        var box = SizeBox(owner, all, selected);
        int corner = Ui.Scale(owner, 4), side = Ui.Scale(owner, 8);
        Ui.DrawBox(g, box, corner, Ink, Ink, 1);
        Patch(g, Rectangle.Inflate(box, -corner, 0), (text, inner) =>
            Ui.DrawText(text, SizeText(selected), Ui.FontFor(owner, TextStep.Strong14), new(side - corner, 0, inner.Width - side + corner, inner.Height), Paper));
    }
    /// <summary>Draws text through a small picture. Windows copies the whole target for every text, and the target is the whole screen.</summary>
    private static void Patch(Graphics g, Rectangle place, Action<Graphics, Size> draw)
    {
        using var patch = new Bitmap(place.Width, place.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var inner = Graphics.FromImage(patch)) { inner.Clear(Ink); draw(inner, place.Size); }
        g.DrawImage(patch, place, new(Point.Empty, place.Size), GraphicsUnit.Pixel);
    }

    private const string Drag = "Dra för att välja område", Cancel = "avbryter", Key = "Esc";
    private static Rectangle HintBox(Control owner, Rectangle screen)
    {
        Size first = Ui.Measure(Drag, Ui.FontFor(owner, TextStep.Heading16)), last = Ui.Measure(Cancel, Ui.FontFor(owner, TextStep.Body16)), cap = KeyCap.Measure(owner, Key);
        return new(screen.Left + Ui.Scale(owner, 24), screen.Top + Ui.Scale(owner, 24),
            Ui.Scale(owner, 20) * 2 + first.Width + Ui.Scale(owner, 18) + cap.Width + Ui.Scale(owner, 8) + last.Width + 2, Ui.Scale(owner, 28) + Math.Max(first.Height, cap.Height));
    }
    private static void Hint(Graphics g, Control owner, Rectangle box)
    {
        Font strong = Ui.FontFor(owner, TextStep.Heading16), plain = Ui.FontFor(owner, TextStep.Body16);
        Size first = Ui.Measure(Drag, strong), last = Ui.Measure(Cancel, plain), cap = KeyCap.Measure(owner, Key);
        int corner = Ui.Scale(owner, 6), side = Ui.Scale(owner, 20);
        Ui.DrawBox(g, box, corner, Ink, Paper, Math.Max(1, Ui.Scale(owner, 1)));
        Patch(g, Rectangle.Inflate(box, -corner, -corner), (text, inner) =>
        {
            var x = side - corner;
            Ui.DrawText(text, Drag, strong, new(x, 0, first.Width + 1, inner.Height), Paper);
            x += first.Width + Ui.Scale(owner, 18);
            KeyCap.Draw(text, owner, Key, new(x, (inner.Height - cap.Height) / 2, cap.Width, cap.Height), Paper);
            Ui.DrawText(text, Cancel, plain, new(x + cap.Width + Ui.Scale(owner, 8), 0, last.Width + 1, inner.Height), Paper);
        });
    }
}
