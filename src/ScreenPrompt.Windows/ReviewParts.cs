using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Text in the video review that wraps inside its width and follows the review's own scale. Boxed text fills an empty list's place.</summary>
internal sealed class ReviewLabel : Label, IThemed
{
    private readonly TextStep step;
    private string? lead;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Boxed { get; init; }
    /// <summary>Stronger words first on the line, such as the file name. Only for text that stays on one line.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Lead { get => lead; set { if (lead == value) return; lead = value; Invalidate(); } }

    public ReviewLabel(string text, TextStep step, UiRole role = UiRole.Default)
    {
        this.step = step;
        AutoSize = false; UseMnemonic = false; Margin = Padding.Empty; Text = text;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Ui.Role(this, role);
    }

    private Font TextFont => Ui.FontFor(this, step);
    private int Inset => Boxed ? Ui.Scale(this, 12) : 0;
    public int HeightFor(int width) => Ui.Measure(Text.Length == 0 ? " " : Text, TextFont, Math.Max(1, width - Inset * 2)).Height + Ui.Drop(TextFont) + (Boxed ? Ui.Scale(this, 20) : 0);
    public int NaturalWidth => Ui.Measure(Text, TextFont).Width + 1 + Inset * 2;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // The panel's shape changes with the window's width, so the text reads its surface when it draws.
        Ui.Fill(g, ClientRectangle, Parent is ReviewPanel { Edges: ReviewPanel.Shape.Card } ? Colors.Surface : BackColor);
        if (Boxed) Ui.DrawBox(g, ClientRectangle, Ui.Scale(this, 6), Colors.Surface, Colors.ControlBorder, Ui.Scale(this, 1));
        var area = new Rectangle(Inset, Boxed ? Ui.Scale(this, 10) + Ui.Drop(TextFont) : Ui.Drop(TextFont), Math.Max(1, Width - Inset * 2), Height);
        if (lead is { Length: > 0 })
        {
            var strong = Ui.FontFor(this, TextStep.Bold14);
            var width = Math.Min(Ui.Measure(lead, strong).Width, area.Width / 3);
            var line = new Rectangle(0, 0, width, Height);
            Ui.DrawText(g, lead, strong, line, Colors.Foreground);
            Ui.DrawText(g, " · " + Text, TextFont, new(width, 0, Math.Max(1, Width - width), Height), ForeColor);
            return;
        }
        Ui.DrawParagraph(g, Text, TextFont, area, ForeColor);
    }
}

/// <summary>Surface behind a group of controls in the video review.</summary>
internal sealed class ReviewPanel : Panel, IThemed
{
    /// <summary>Tabs has no top edge of its own because the tabs' line is there. Footer only has a line at the top.</summary>
    internal enum Shape { Plain, Tabs, Card, Footer }
    private Shape edges;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Shape Edges { get => edges; set { edges = value; Ui.Role(this, value == Shape.Plain ? UiRole.Default : UiRole.Surface); Invalidate(); } }

    public ReviewPanel(Shape edges)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Margin = Padding.Empty; Edges = edges;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; int line = Ui.Scale(this, 1), radius = Ui.Scale(this, 6);
        Ui.Fill(g, ClientRectangle, edges is Shape.Tabs or Shape.Card ? Colors.Background : BackColor);
        if (edges == Shape.Footer) Ui.Fill(g, new(0, 0, Width, line), Colors.Border);
        if (edges == Shape.Card) Ui.DrawBox(g, ClientRectangle, radius, Colors.Surface, Colors.Border, line);
        // The upper corners lie above the panel, so the sides meet the tabs' line.
        if (edges == Shape.Tabs) Ui.DrawBox(g, new(0, -radius * 2, Width, Height + radius * 2), radius, Colors.Surface, Colors.Border, line);
    }
}
