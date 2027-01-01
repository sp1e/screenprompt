using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Heading that opens and closes the section below it. A closed section tells its choices in a few words.</summary>
internal sealed class SectionToggle : Button, IThemed
{
    private bool open, hover;
    private string summary = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    public event Action? Toggled;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Open { get => open; set { if (open == value) return; open = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); Toggled?.Invoke(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Summary { get => summary; set { summary = value; AccessibleDescription = value; Invalidate(); } }

    public SectionToggle(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseMnemonic = false; AutoSize = true; Margin = Padding.Empty;
        Text = AccessibleName = text;
    }

    private int S(int value) => Ui.Scale(this, value);
    public override Size GetPreferredSize(Size proposedSize) =>
        new(S(28) + Ui.Measure(Text, Ui.FontFor(this, TextStep.Heading18)).Width + S(8) + Ui.Measure(summary, Ui.FontFor(this, TextStep.Small14)).Width + S(8), S(44));
    protected override void OnClick(EventArgs e) { Open = !Open; base.OnClick(e); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        if (Focused && ShowFocusCues) Ui.FillRounded(g, Ui.FocusRing(g, this, Colors, ClientRectangle), S(5), hover ? Colors.Sunken : BackColor);
        else if (hover) Ui.FillRounded(g, ClientRectangle, S(6), Colors.Sunken);
        UiIcons.Draw(g, open ? UiIcon.ChevronDown : UiIcon.ChevronRight, new(0, (Height - S(20)) / 2, S(20), S(20)), Colors.Foreground);
        var title = Ui.FontFor(this, TextStep.Heading18);
        var width = Ui.Measure(Text, title).Width + 1;
        Ui.DrawText(g, Text, title, new(S(28), 0, width, Height), Colors.Foreground);
        var small = Ui.FontFor(this, TextStep.Small14);
        if (!open) Ui.DrawText(g, summary, small, Ui.OnLineOf(title, small, new(S(36) + width, 0, Math.Max(1, Width - S(36) - width), Height)), Colors.Muted);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ToggleAccessible(this);
    private sealed class ToggleAccessible(SectionToggle owner) : ButtonBaseAccessibleObject(owner)
    {
        public override AccessibleStates State => base.State | (owner.open ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
    }
}

/// <summary>The screen in small with the chosen area at its place.</summary>
internal sealed class ScreenSketch : Control, IThemed
{
    private Rectangle screen, area;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public ScreenSketch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; AutoSize = true; AccessibleRole = AccessibleRole.Graphic; AccessibleName = "Skärmen med valt område"; Margin = Padding.Empty;
    }
    public void Show(Rectangle screen, Rectangle area) { this.screen = screen; this.area = area; Invalidate(); }
    public override Size GetPreferredSize(Size proposedSize) => new(Ui.Scale(this, 176), Ui.Scale(this, 99));

    /// <summary>The area's place inside a sketch of the given size.</summary>
    internal static Rectangle Place(Rectangle screen, Rectangle area, Rectangle inside)
    {
        if (screen.Width < 1 || screen.Height < 1 || area.IsEmpty) return Rectangle.Empty;
        double across = inside.Width / (double)screen.Width, down = inside.Height / (double)screen.Height;
        return Rectangle.Intersect(inside, new(inside.X + (int)((area.X - screen.X) * across), inside.Y + (int)((area.Y - screen.Y) * down),
            Math.Max(6, (int)Math.Round(area.Width * across)), Math.Max(6, (int)Math.Round(area.Height * down))));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var line = Math.Max(1, Ui.Scale(this, 2));
        Ui.Fill(g, ClientRectangle, BackColor);
        var box = ClientRectangle;
        // An upright or very wide screen keeps its shape.
        if (screen is { Width: > 0, Height: > 0 })
        {
            var scale = Math.Min(box.Width / (double)screen.Width, box.Height / (double)screen.Height);
            var size = new Size((int)Math.Round(screen.Width * scale), (int)Math.Round(screen.Height * scale));
            box = new((Width - size.Width) / 2, (Height - size.Height) / 2, size.Width, size.Height);
        }
        Ui.DrawBox(g, box, Ui.Scale(this, 4), Colors.Sunken, Colors.ControlBorder, Math.Max(1, Ui.Scale(this, 1)));
        var place = Place(screen, area, Rectangle.Inflate(box, -line, -line));
        if (!place.IsEmpty) Ui.DrawBox(g, place, 0, Colors.Accent, Colors.AccentText, line);
    }
}
