using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>Steps of the type scale in pixels at 100 %, with their weight. Title, Section, Heading and Stop are set in Big Shoulders, which UiFonts draws 1.25 times larger.</summary>
public enum TextStep { Title28, Section22, Heading20, Heading18, Stop18, Stop16, Stop14, StopHere14, Bold18, Bold16, Strong18, Strong16, Body18, Body16, Strong14, Bold14, Small14, Strong13, Small13, Strong12 }

public static class Ui
{
    private static readonly ConditionalWeakTable<Control, StrongBox<UiRole>> roles = new();
    private static readonly ConditionalWeakTable<Control, StrongBox<bool>> nativeDark = new();

    // Shared for the app lifetime: no per-window font handles to leak.
    // Points, so that Windows rescales them between monitors: 16, 14, 13, 16 and 14 pixels at 100 %, and the steps 18, 20, 22 and 28 for headings.
    public static readonly Font Body = UiFonts.Create(TextWeight.Regular, 12f);
    public static readonly Font Small = UiFonts.Create(TextWeight.Regular, 10.5f);
    public static readonly Font Smallest = UiFonts.Create(TextWeight.Regular, 9.75f);
    public static readonly Font Strong = UiFonts.Create(TextWeight.SemiBold, 12f);
    public static readonly Font SmallStrong = UiFonts.Create(TextWeight.SemiBold, 10.5f);
    public static readonly Font Heading = UiFonts.Create(TextWeight.Heading, 13.5f);
    public static readonly Font CardTitle = UiFonts.Create(TextWeight.Heading, 15f);
    public static readonly Font Section = UiFonts.Create(TextWeight.Heading, 16.5f);
    public static readonly Font Title = UiFonts.Create(TextWeight.Heading, 21f);

    public static T Role<T>(T control, UiRole role) where T : Control
    {
        roles.AddOrUpdate(control, new(role));
        if (role is UiRole.Heading) control.Font = Heading;
        else if (role is UiRole.Section) control.Font = Section;
        else if (role is UiRole.Title) control.Font = Title;
        else if (role is UiRole.Muted) control.Font = Small;
        return control;
    }
    public static UiRole RoleOf(Control control) => roles.TryGetValue(control, out var box) ? box.Value : UiRole.Default;

    public static Label Text(string text, UiRole role = UiRole.Default, int maxWidth = 0, Padding? margin = null) => Role(new Label
    {
        Text = text, AutoSize = true, MaximumSize = new(maxWidth, 0), UseMnemonic = false,
        Margin = margin ?? new Padding(0, 0, 0, 6),
    }, role);

    public static UiButton Button(string text, Action action, ButtonRole role = ButtonRole.Secondary, string? hint = null)
    {
        var button = new UiButton { Text = text, Role = role, Hint = hint, AccessibleName = text };
        if (hint is not null) button.AccessibleDescription = "Kortkommando " + hint;
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>Rounded themed frame around a borderless field, with inner padding and a focus ring.</summary>
    public static Panel Framed(Control inner, int padding = 6, UiRole fill = UiRole.Surface) =>
        Role(new UiField(inner, padding) { Dock = DockStyle.Fill, Margin = new(0, 2, 0, 6) }, fill);

    /// <summary>Verification draws the components in other scales than the monitor's.</summary>
    internal static int? DpiOverride { get; set; }
    public static int Dpi(Control control) => DpiOverride ?? control.DeviceDpi;
    public static int Scale(Control control, int value) => (int)Math.Round(value * Dpi(control) / 96d);

    /// <summary>Shared font for text that a control draws itself, in the control's own scale.</summary>
    public static Font FontFor(Control control, TextStep step)
    {
        var (weight, size) = step switch
        {
            TextStep.Title28 => (TextWeight.Heading, 28), TextStep.Section22 => (TextWeight.Heading, 22),
            TextStep.Heading20 => (TextWeight.Heading, 20), TextStep.Heading18 => (TextWeight.Heading, 18),
            TextStep.Stop18 => (TextWeight.Heading, 18), TextStep.Stop16 => (TextWeight.HeadingSemiBold, 16),
            TextStep.StopHere14 => (TextWeight.Heading, 14), TextStep.Stop14 => (TextWeight.HeadingSemiBold, 14),
            TextStep.Bold18 => (TextWeight.Bold, 18), TextStep.Bold16 => (TextWeight.Bold, 16),
            TextStep.Strong18 => (TextWeight.SemiBold, 18), TextStep.Strong16 => (TextWeight.SemiBold, 16),
            TextStep.Body18 => (TextWeight.Regular, 18), TextStep.Body16 => (TextWeight.Regular, 16),
            TextStep.Strong14 => (TextWeight.SemiBold, 14), TextStep.Bold14 => (TextWeight.Bold, 14), TextStep.Small14 => (TextWeight.Regular, 14),
            TextStep.Strong13 => (TextWeight.SemiBold, 13), TextStep.Small13 => (TextWeight.Regular, 13), _ => (TextWeight.SemiBold, 12),
        };
        return UiFonts.Pixels(weight, Scale(control, size));
    }

    private const TextFormatFlags Plain = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    // Buffered painting moves the origin, and GDI text only follows when asked to.
    private const TextFormatFlags Kept = TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;

    public static Size Measure(string text, Font font, int width = 0) => width > 0
        ? TextRenderer.MeasureText(text, font, new(width, int.MaxValue), Plain | TextFormatFlags.WordBreak)
        : TextRenderer.MeasureText(text, font, Size.Empty, Plain | TextFormatFlags.SingleLine);

    /// <summary>One line, optically centered in height and shortened with an ellipsis when the space is too narrow.</summary>
    public static void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var side = align switch { HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter, HorizontalAlignment.Right => TextFormatFlags.Right, _ => TextFormatFlags.Left };
        bounds.Offset(0, Drop(font));
        // GDI centers a line that is higher than its bounds half a pixel too low, and cuts off the ring of an Å.
        bounds.Inflate(0, Math.Max(0, UiFonts.LineOf(font) - bounds.Height + 1) / 2);
        TextRenderer.DrawText(g, text, font, bounds, color, Plain | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | Kept | side);
    }

    /// <summary>Several lines from the top of the bounds.</summary>
    public static void DrawParagraph(Graphics g, string text, Font font, Rectangle bounds, Color color) =>
        TextRenderer.DrawText(g, text, font, bounds, color, Plain | TextFormatFlags.WordBreak | Kept);

    internal static int Drop(Font font) => UiFonts.DropOf(font);

    /// <summary>The row moved so that DrawText puts the text on the same line as a neighbor in another font, drawn in the row itself.</summary>
    internal static Rectangle OnLineOf(Font neighbor, Font font, Rectangle row)
    {
        int Line(Font f) => Drop(f) + ((row.Height - UiFonts.LineOf(f)) >> 1) + UiFonts.AscentOf(f);
        row.Offset(0, Line(neighbor) - Line(font));
        return row;
    }

    /// <summary>Two-part focus ring along the inside of the bounds. Returns what is left for the control itself.</summary>
    public static Rectangle FocusRing(Graphics g, Control control, Palette p, Rectangle bounds, int radius = 6)
    {
        int outer = Scale(control, 3), inner = Scale(control, 2);
        FillRounded(g, bounds, Scale(control, radius + 2), p.FocusOuter);
        bounds.Inflate(-outer, -outer);
        FillRounded(g, bounds, Scale(control, radius), p.FocusInner);
        return Rectangle.Inflate(bounds, -inner, -inner);
    }

    /// <summary>Paints the background. Graphics.Clear would reach past the control when a window is drawn to an image.</summary>
    public static void Fill(Graphics g, Rectangle bounds, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, bounds);
    }

    public static void FillRounded(Graphics g, Rectangle bounds, int radius, Color color)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using var brush = new SolidBrush(color);
        using var path = Rounded(bounds, radius);
        g.FillPath(brush, path);
        g.Restore(state);
    }

    /// <summary>Filled box with an outline of the given width inside its edge.</summary>
    public static void DrawBox(Graphics g, Rectangle bounds, int radius, Color fill, Color border, int width)
    {
        if (border == fill || width <= 0) { FillRounded(g, bounds, radius, fill); return; }
        FillRounded(g, bounds, radius, border);
        FillRounded(g, Rectangle.Inflate(bounds, -width, -width), Math.Max(0, radius - width), fill);
    }

    /// <summary>Open ring for work in progress. The caller decides whether it turns.</summary>
    public static void DrawSpinner(Graphics g, Rectangle box, Color ink, int angle, int width)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(ink, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, RectangleF.Inflate(box, -width / 2f, -width / 2f), angle - 45, 270);
        g.Restore(state);
    }

    public static void FillCircle(Graphics g, RectangleF bounds, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, bounds);
        g.Restore(state);
    }

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0) { path.AddRectangle(bounds); return path; }
        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static readonly ConditionalWeakTable<UpDownBase, StrongBox<Palette>> spinners = new();

    /// <summary>Repaints the spin buttons, which WinForms otherwise draws in light system colors.</summary>
    internal static void ThemeSpinner(UpDownBase upDown, Palette p)
    {
        if (spinners.TryGetValue(upDown, out var known)) { known.Value = p; upDown.Controls[0].Invalidate(); return; }
        var state = new StrongBox<Palette>(p);
        spinners.Add(upDown, state);
        if (upDown.Controls.Count == 0) return;
        var buttons = upDown.Controls[0];
        buttons.Paint += (_, e) =>
        {
            var colors = state.Value;
            var g = e.Graphics;
            var bounds = buttons.ClientRectangle;
            using (var fill = new SolidBrush(colors.Surface)) g.FillRectangle(fill, bounds);
            using (var line = new Pen(colors.ControlBorder)) g.DrawLine(line, 0, 0, 0, bounds.Height);
            var half = bounds.Height / 2;
            var cursor = buttons.PointToClient(Cursor.Position);
            var pressed = (Control.MouseButtons & MouseButtons.Left) != 0 && bounds.Contains(cursor);
            if (pressed)
            {
                using var hot = new SolidBrush(colors.Sunken);
                g.FillRectangle(hot, 1, cursor.Y < half ? 0 : half, bounds.Width - 1, half);
            }
            var ink = upDown.Enabled ? colors.Muted : colors.Disabled;
            using var pen = new Pen(ink, Math.Max(1.4f, Scale(buttons, 2) * 0.7f));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var cx = bounds.Width / 2f + 0.5f;
            var s = Math.Max(3f, Scale(buttons, 3));
            var up = half / 2f + 0.5f;
            var down = half + half / 2f;
            g.DrawLines(pen, new PointF[] { new(cx - s, up + s / 2), new(cx, up - s / 2), new(cx + s, up + s / 2) });
            g.DrawLines(pen, new PointF[] { new(cx - s, down - s / 2), new(cx, down + s / 2), new(cx + s, down - s / 2) });
        };
    }

    internal static void ThemeNative(Control control, bool dark)
    {
        if (control is not (TextBoxBase or ListBox or ComboBox or ScrollableControl { AutoScroll: true })) return;
        if (nativeDark.TryGetValue(control, out var known))
        {
            if (known.Value == dark) return;
            known.Value = dark;
        }
        else
        {
            nativeDark.Add(control, new(dark));
            control.HandleCreated += (sender, _) =>
            {
                if (sender is Control created && nativeDark.TryGetValue(created, out var state)) SetTheme(created, state.Value);
            };
        }
        if (control.IsHandleCreated) SetTheme(control, dark);
    }

    private static void SetTheme(Control control, bool dark)
    {
        // Scrollbars and drop-down lists follow the app theme instead of the system theme.
        var name = control is ComboBox ? (dark ? "DarkMode_CFD" : "CFD") : (dark ? "DarkMode_Explorer" : "Explorer");
        _ = SetWindowTheme(control.Handle, name, null);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? subApp, string? idList);
}
