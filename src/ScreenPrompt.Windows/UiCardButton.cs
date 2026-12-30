using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>An icon on its own, in the color of the text around it.</summary>
internal sealed class UiGlyph : Control, IThemed
{
    private readonly UiIcon icon;
    private readonly int size;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiGlyph(UiIcon icon, int size)
    {
        this.icon = icon; this.size = size;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; AutoSize = true; AccessibleRole = AccessibleRole.Graphic; Margin = Padding.Empty;
    }
    public override Size GetPreferredSize(Size proposedSize) => new(Ui.Scale(this, size), Ui.Scale(this, size));
    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Fill(e.Graphics, ClientRectangle, BackColor);
        UiIcons.Draw(e.Graphics, icon, ClientRectangle, Ui.RoleOf(this) == UiRole.Muted ? Colors.Muted : Colors.Foreground);
    }
}

/// <summary>A button as wide as the window with a large icon, a name, an explanation that wraps and a shortcut to the right.</summary>
internal sealed class UiCardButton : Button, IThemed
{
    private readonly string description;
    private readonly string? hint;
    private readonly UiIcon icon;
    private readonly bool primary;
    private bool hover, pressed;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiCardButton(string text, string description, UiIcon icon, Action action, bool primary = false, string? hint = null)
    {
        this.description = description; this.icon = icon; this.primary = primary; this.hint = hint;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseMnemonic = false; AutoSize = true; Margin = Padding.Empty;
        Text = AccessibleName = text;
        AccessibleDescription = hint is null ? description : $"{description} {hint}";
        Click += (_, _) => action();
    }

    private int S(int value) => Ui.Scale(this, value);
    private Font NameFont => Ui.FontFor(this, TextStep.Heading20);
    private Font DescriptionFont => Ui.FontFor(this, TextStep.Small14);
    private Size HintSize => hint is null ? Size.Empty : KeyCap.Measure(this, hint);
    private int TextLeft => S(20 + 36 + 18);
    private int TextWidth(int width) => Math.Max(1, width - TextLeft - S(20) - (hint is null ? 0 : HintSize.Width + S(18)));

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width is > 1 and < short.MaxValue ? proposedSize.Width : S(576);
        var text = Ui.Measure(Text, NameFont).Height + S(2) + Ui.Measure(description, DescriptionFont, TextWidth(width)).Height;
        return new(width, Math.Max(text, S(34)) + S(30));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var p = Colors;
        Ui.Fill(g, ClientRectangle, BackColor);
        var fill = primary ? pressed ? p.AccentPressed : hover ? p.AccentHover : p.Accent : pressed ? p.SunkenDeep : hover ? p.Sunken : p.Surface;
        var border = primary ? Color.Empty : hover || pressed ? p.Foreground : p.ControlBorder;
        var box = Focused && ShowFocusCues ? Ui.FocusRing(g, this, p, ClientRectangle) : ClientRectangle;
        Ui.DrawBox(g, box, S(6), fill, border, primary ? 0 : Math.Max(1, S(1)));
        var ink = primary ? p.AccentText : p.Foreground;
        UiIcons.Draw(g, icon, new(S(21), (Height - S(34)) / 2, S(34), S(34)), ink);
        int width = TextWidth(Width), name = Ui.Measure(Text, NameFont).Height, more = Ui.Measure(description, DescriptionFont, width).Height;
        var top = (Height - name - S(2) - more) / 2;
        Ui.DrawText(g, Text, NameFont, new(TextLeft, top, width, name), ink);
        Ui.DrawParagraph(g, description, DescriptionFont, new(TextLeft, top + name + S(2) + Ui.Drop(DescriptionFont), width, more), primary ? p.AccentText : p.Muted);
        if (hint is null) return;
        var key = HintSize;
        KeyCap.Draw(g, this, hint, new(Width - S(20) - key.Width, (Height - key.Height) / 2, key.Width, key.Height), ink);
    }
}
