using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Drawing shared by check boxes, radio buttons and switches: a mark, a text that wraps and a focus ring around the mark.</summary>
internal static class ChoicePainter
{
    public static int Ring(Control c) => Ui.Scale(c, 5);
    public static int TextLeft(Control c, int mark) => Ring(c) * 2 + Ui.Scale(c, mark) + Ui.Scale(c, 5);

    public static Size Preferred(Control c, int markWidth, int markHeight, Size proposed)
    {
        var left = TextLeft(c, markWidth);
        var limit = c.MaximumSize.Width > 0 ? c.MaximumSize.Width : proposed.Width is > 1 and < short.MaxValue ? proposed.Width : 0;
        var text = c.Text.Length == 0 ? Size.Empty : Ui.Measure(c.Text, Ui.FontFor(c, TextStep.Body16), limit > left ? limit - left : 0);
        return new(text.IsEmpty ? Ring(c) * 2 + Ui.Scale(c, markWidth) : left + text.Width + 1, Math.Max(Ui.Scale(c, markHeight) + Ring(c) * 2, text.Height + Ui.Scale(c, 6)));
    }

    /// <summary>Clears, draws the ring when wanted and the text, and returns the mark's box.</summary>
    public static Rectangle Begin(Graphics g, Control c, Palette p, int markWidth, int markHeight, bool focus, int radius, bool round = false)
    {
        Ui.Fill(g, c.ClientRectangle, c.BackColor);
        int ring = Ring(c), width = Ui.Scale(c, markWidth), height = Ui.Scale(c, markHeight), left = TextLeft(c, markWidth);
        var font = Ui.FontFor(c, TextStep.Body16);
        var room = Math.Max(1, c.Width - left);
        var ink = c.Enabled ? c.ForeColor : p.Disabled;
        var single = Ui.Measure(c.Text, font).Width <= room;
        // The mark sits beside the first line of a wrapped text.
        var mark = new Rectangle(ring, single ? (c.Height - height) / 2 : ring, width, height);
        if (single) Ui.DrawText(g, c.Text, font, new(left, 0, room, c.Height), ink);
        else Ui.DrawParagraph(g, c.Text, font, new(left, mark.Top + (height - Ui.Measure("M", font).Height) / 2 + Ui.Drop(font), room, c.Height), ink);
        if (!focus) return mark;
        var outer = Rectangle.Inflate(mark, ring, ring);
        if (!round) { Ui.FocusRing(g, c, p, outer, radius); return mark; }
        Ui.FillCircle(g, outer, p.FocusOuter);
        Ui.FillCircle(g, Rectangle.Inflate(mark, Ui.Scale(c, 2), Ui.Scale(c, 2)), p.FocusInner);
        return mark;
    }
}

/// <summary>Check box with a 22 pixel mark. The text wraps inside MaximumSize.</summary>
public sealed class UiCheckBox : CheckBox, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreviewFocus { get; set; }

    public UiCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true; UseMnemonic = false; Font = Ui.Body; Margin = new(0, 0, 8, 4);
    }
    public override Size GetPreferredSize(Size proposedSize) => ChoicePainter.Preferred(this, 22, 22, proposedSize);
    private bool hover;
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        var mark = ChoicePainter.Begin(g, this, p, 22, 22, Focused && ShowFocusCues || PreviewFocus, 6);
        PaintMark(g, this, p, mark, Checked, Enabled, over: hover);
    }

    internal static void PaintMark(Graphics g, Control c, Palette p, Rectangle mark, bool on, bool enabled, bool onAccent = false, bool over = false)
    {
        // On a yellow row the box turns dark, so that it still stands out.
        onAccent &= enabled;
        var fill = !enabled ? p.Sunken : !on ? over ? p.Sunken : p.Surface : onAccent ? p.AccentText : over ? p.AccentHover : p.Accent;
        var border = !enabled ? p.Border : onAccent ? p.AccentText : !on ? over ? p.Foreground : p.ControlBorder : p.AccentEdge;
        Ui.DrawBox(g, mark, Ui.Scale(c, 4), fill, border, Ui.Scale(c, 2));
        if (!on) return;
        // Heavier than the ordinary check icon, to read at this size.
        var state = g.Save();
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(!enabled ? p.Disabled : onAccent ? p.Accent : p.AccentText, Ui.Scale(c, 3));
        float x = mark.Left, y = mark.Top, u = mark.Width / 22f;
        g.DrawLines(pen, new PointF[] { new(x + 5.5f * u, y + 11.2f * u), new(x + 9.4f * u, y + 15 * u), new(x + 16.6f * u, y + 7 * u) });
        g.Restore(state);
    }
}

public sealed class UiRadioButton : RadioButton, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiRadioButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true; UseMnemonic = false; Font = Ui.Body; Margin = new(0, 0, 8, 4);
    }
    public override Size GetPreferredSize(Size proposedSize) => ChoicePainter.Preferred(this, 22, 22, proposedSize);
    private bool hover;
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        var mark = ChoicePainter.Begin(g, this, p, 22, 22, Focused && ShowFocusCues, 11, round: true);
        var edge = Ui.Scale(this, 2);
        Ui.FillCircle(g, mark, !Enabled ? p.Border : !Checked ? hover ? p.Foreground : p.ControlBorder : p.AccentEdge);
        Ui.FillCircle(g, Rectangle.Inflate(mark, -edge, -edge), !Enabled ? p.Sunken : Checked ? hover ? p.AccentHover : p.Accent : hover ? p.Sunken : p.Surface);
        if (!Checked) return;
        var dot = (mark.Width - Ui.Scale(this, 8)) / 2;
        Ui.FillCircle(g, Rectangle.Inflate(mark, -dot, -dot), Enabled ? p.AccentText : p.Disabled);
    }
}

/// <summary>On/off switch of 52 by 30 pixels. The text is optional; without it, set AccessibleName.</summary>
public sealed class UiSwitch : CheckBox, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true; UseMnemonic = false; Font = Ui.Body; Margin = new(0, 0, 8, 4);
    }
    public override Size GetPreferredSize(Size proposedSize) => ChoicePainter.Preferred(this, 52, 30, proposedSize);
    private bool hover;
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        var mark = ChoicePainter.Begin(g, this, p, 52, 30, Focused && ShowFocusCues, 17);
        var fill = !Enabled || !Checked ? p.Sunken : hover ? p.AccentHover : p.Accent;
        var border = !Enabled ? p.Border : !Checked ? hover ? p.Foreground : p.ControlBorder : p.AccentEdge;
        Ui.DrawBox(g, mark, mark.Height / 2, fill, border, Ui.Scale(this, 2));
        var knob = Ui.Scale(this, 20); var side = (mark.Height - knob) / 2;
        Ui.FillCircle(g, new(Checked ? mark.Right - side - knob : mark.Left + side, mark.Top + side, knob, knob), !Enabled ? p.Disabled : Checked ? p.AccentText : hover ? p.Foreground : p.Muted);
    }
}
