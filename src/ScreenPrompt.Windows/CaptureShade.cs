namespace ScreenPrompt;

/// <summary>What the area selection draws above the frozen screen: the shade, the chosen area and the instruction.
/// The colors are the same in both themes, since the picture below can be anything.</summary>
internal static class CaptureShade
{
    private static readonly Color Ink = Color.FromArgb(27, 26, 23), Paper = Color.FromArgb(242, 242, 239);

    public static void Paint(Graphics g, Control owner, Rectangle all, Rectangle selected, Rectangle primary)
    {
        using var shade = new SolidBrush(Color.FromArgb(153, 10, 11, 12));
        if (selected.Width > 0 && selected.Height > 0)
        {
            g.FillRectangle(shade, 0, 0, all.Width, selected.Top);
            g.FillRectangle(shade, 0, selected.Bottom, all.Width, all.Height - selected.Bottom);
            g.FillRectangle(shade, 0, selected.Top, selected.Left, selected.Height);
            g.FillRectangle(shade, selected.Right, selected.Top, all.Width - selected.Right, selected.Height);
            Outline(g, owner, selected);
        }
        else g.FillRectangle(shade, all);
        Hint(g, owner, primary);
    }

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

    private static void Hint(Graphics g, Control owner, Rectangle primary)
    {
        const string drag = "Dra för att välja område", cancel = "avbryter", key = "Esc";
        Font strong = Ui.FontFor(owner, TextStep.Heading16), plain = Ui.FontFor(owner, TextStep.Body16);
        int side = Ui.Scale(owner, 20), gap = Ui.Scale(owner, 18), space = Ui.Scale(owner, 8);
        Size first = Ui.Measure(drag, strong), last = Ui.Measure(cancel, plain), cap = KeyCap.Measure(owner, key);
        var box = new Rectangle(primary.Left + Ui.Scale(owner, 24), primary.Top + Ui.Scale(owner, 24),
            side * 2 + first.Width + gap + cap.Width + space + last.Width + 2, Ui.Scale(owner, 28) + Math.Max(first.Height, cap.Height));
        Ui.DrawBox(g, box, Ui.Scale(owner, 6), Ink, Paper, Math.Max(1, Ui.Scale(owner, 1)));
        var x = box.Left + side;
        Ui.DrawText(g, drag, strong, new(x, box.Top, first.Width + 1, box.Height), Paper);
        x += first.Width + gap;
        KeyCap.Draw(g, owner, key, new(x, box.Top + (box.Height - cap.Height) / 2, cap.Width, cap.Height), Paper);
        Ui.DrawText(g, cancel, plain, new(x + cap.Width + space, box.Top, last.Width + 1, box.Height), Paper);
    }
}
