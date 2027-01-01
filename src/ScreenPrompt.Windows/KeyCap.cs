using System.Drawing.Drawing2D;

namespace ScreenPrompt;

/// <summary>A shortcut drawn as a key: small text in an outlined box. The outline is as quiet as that of a button, so that the name of the action stands out.</summary>
internal static class KeyCap
{
    public static Size Measure(Control control, string keys) =>
        Ui.Measure(keys, Ui.FontFor(control, TextStep.Strong13)) + new Size(Ui.Scale(control, 14), Ui.Scale(control, 6));

    public static void Draw(Graphics g, Control control, string keys, Rectangle box, Color ink)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // The paint mixes with what lies under, so the outline keeps at least 3:1 on white, on yellow and in the dark theme. A contrast theme has only whole colors.
        var contrast = (control as IThemed)?.Colors.Contrast ?? SystemInformation.HighContrast;
        using (var pen = new Pen(contrast ? ink : Color.FromArgb(140, ink), Math.Max(1, Ui.Scale(control, 1))))
        using (var path = Ui.Rounded(new(box.X, box.Y, box.Width - 1, box.Height - 1), Ui.Scale(control, 4)))
            g.DrawPath(pen, path);
        g.Restore(state);
        Ui.DrawText(g, keys, Ui.FontFor(control, TextStep.Strong13), box, ink, HorizontalAlignment.Center);
    }
}
