using System.ComponentModel;

namespace ScreenPrompt;

public enum StatusKind { Plain, Done, Busy, Error, Info }

/// <summary>Status line with an icon beside the text. The text wraps inside the width.</summary>
public sealed class UiStatus : Control, IThemed
{
    private StatusKind kind;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiStatus()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; AutoSize = true; AccessibleRole = AccessibleRole.StatusBar; Font = Ui.Body; Margin = new(0, 0, 0, 6);
    }

    public void Show(string text, StatusKind kind = StatusKind.Plain)
    {
        this.kind = kind; Text = text; AccessibleName = text;
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        Parent?.PerformLayout(this, nameof(PreferredSize)); Invalidate();
    }

    private Font TextFont => Ui.FontFor(this, kind == StatusKind.Error ? TextStep.Strong14 : TextStep.Small14);
    private int TextLeft => kind == StatusKind.Plain ? 0 : Ui.Scale(this, 28);
    public override Size GetPreferredSize(Size proposedSize)
    {
        var limit = MaximumSize.Width > 0 ? MaximumSize.Width : proposedSize.Width is > 1 and < short.MaxValue ? proposedSize.Width : 0;
        var text = Ui.Measure(Text.Length == 0 ? " " : Text, TextFont, limit > TextLeft ? limit - TextLeft : 0);
        return new(TextLeft + text.Width + 1, Math.Max(Ui.Scale(this, 24), text.Height + Ui.Scale(this, 4)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var ink = kind == StatusKind.Error ? p.Danger : ForeColor;
        var size = Ui.Scale(this, 20);
        var top = Ui.Scale(this, 2);
        if (kind == StatusKind.Busy) Ui.DrawSpinner(g, new(1, top + 1, size - 2, size - 2), ink, 0, Ui.Scale(this, 3));
        else if (kind != StatusKind.Plain) UiIcons.Draw(g, kind switch { StatusKind.Done => UiIcon.Check, StatusKind.Info => UiIcon.Info, _ => UiIcon.Warning }, new(0, top, size, size), ink);
        Ui.DrawParagraph(g, Text, TextFont, new(TextLeft, top + Ui.Drop(TextFont), Math.Max(1, Width - TextLeft), Height), ink);
    }
}

/// <summary>Progress bar. A null value shows that work goes on without a known share.</summary>
public sealed class UiProgress : Control, IThemed
{
    private double? value = 0;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    /// <summary>Share from 0 to 1, or null.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double? Value { get => value; set { this.value = value is { } share ? Math.Clamp(share, 0, 1) : null; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); } }

    public UiProgress()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; Height = Ui.Scale(this, 12);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Ui.Fill(g, ClientRectangle, BackColor);
        var bar = new Rectangle(0, (Height - Ui.Scale(this, 12)) / 2, Width, Ui.Scale(this, 12));
        Ui.FillRounded(g, bar, bar.Height / 2, Colors.SunkenDeep);
        var part = value is { } share ? bar with { Width = (int)(bar.Width * share) } : new Rectangle(bar.Width * 28 / 100, bar.Top, bar.Width * 34 / 100, bar.Height);
        if (part.Width >= bar.Height) Ui.FillRounded(g, part, part.Height / 2, Colors.Foreground);
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new ProgressAccessible(this);
    private sealed class ProgressAccessible(UiProgress owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.ProgressBar;
        public override string? Value { get => owner.value is { } share ? $"{share * 100:0} %" : "Pågår"; set { } }
    }
}
