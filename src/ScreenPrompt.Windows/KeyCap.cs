using System.Drawing.Drawing2D;

namespace ScreenPrompt;

/// <summary>A shortcut drawn as a key: small text in an outlined box.</summary>
internal static class KeyCap
{
    public static Size Measure(Control control, string keys) =>
        Ui.Measure(keys, Ui.FontFor(control, TextStep.Strong13)) + new Size(Ui.Scale(control, 14), Ui.Scale(control, 6));

    public static void Draw(Graphics g, Control control, string keys, Rectangle box, Color ink)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(ink, Math.Max(1, Ui.Scale(control, 1))))
        using (var path = Ui.Rounded(new(box.X, box.Y, box.Width - 1, box.Height - 1), Ui.Scale(control, 4)))
            g.DrawPath(pen, path);
        g.Restore(state);
        Ui.DrawText(g, keys, Ui.FontFor(control, TextStep.Strong13), box, ink, HorizontalAlignment.Center);
    }
}
