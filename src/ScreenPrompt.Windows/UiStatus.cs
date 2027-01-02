using System.ComponentModel;
using System.Diagnostics;

namespace ScreenPrompt;

public enum StatusKind { Plain, Done, Busy, Error, Info }

/// <summary>Status line with an icon beside the text. The text wraps inside the width.</summary>
public sealed class UiStatus : Control, IThemed
{
    private StatusKind kind;
    private UiIcon icon;
    private int angle;
    private System.Windows.Forms.Timer? spinner;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiStatus()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; AutoSize = true; AccessibleRole = AccessibleRole.StatusBar; Font = Ui.Body; Margin = new(0, 0, 0, 6);
    }

    /// <summary>A plain text stands back, so that an outcome stands out when it comes.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Soft { get; init; }

    /// <summary>An icon of its own replaces the one that belongs to the kind.</summary>
    public void Show(string text, StatusKind kind = StatusKind.Plain, UiIcon icon = UiIcon.None)
    {
        this.kind = kind; Text = text; AccessibleName = text;
        this.icon = icon != UiIcon.None ? icon : kind switch { StatusKind.Done => UiIcon.Check, StatusKind.Error => UiIcon.Warning, StatusKind.Info => UiIcon.Info, _ => UiIcon.None };
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        UpdateSpinner();
        Parent?.PerformLayout(this, nameof(PreferredSize)); Invalidate();
    }

    /// <summary>True while the ring turns.</summary>
    internal bool Spinning => spinner is not null;
    // The same pace as the rings in UiButton and PromptStatus. The timer lives only while the work is shown.
    private void UpdateSpinner()
    {
        if (kind != StatusKind.Busy || !Visible || IsDisposed || !SystemInformation.UIEffectsEnabled) { spinner?.Dispose(); spinner = null; return; }
        if (spinner is not null) return;
        spinner = new() { Interval = 80 };
        spinner.Tick += (_, _) => { angle = (angle + 36) % 360; Invalidate(new Rectangle(0, 0, TextLeft, Height)); };
        spinner.Start();
    }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateSpinner(); }
    protected override void Dispose(bool disposing) { if (disposing) { spinner?.Dispose(); spinner = null; } base.Dispose(disposing); }

    private Font TextFont => Ui.FontFor(this, kind == StatusKind.Error ? TextStep.Strong14 : TextStep.Small14);
    private int TextLeft => kind != StatusKind.Busy && icon == UiIcon.None ? 0 : Ui.Scale(this, 28);
    // The icon and the first line share a row, as tall as the taller of them.
    private int IconSize => Ui.Scale(this, 20);
    private int LineHeight => Ui.Measure("M", TextFont).Height;
    public override Size GetPreferredSize(Size proposedSize)
    {
        var limit = MaximumSize.Width > 0 ? MaximumSize.Width : proposedSize.Width is > 1 and < short.MaxValue ? proposedSize.Width : 0;
        var text = Ui.Measure(Text.Length == 0 ? " " : Text, TextFont, limit > TextLeft ? limit - TextLeft : 0);
        return new(TextLeft + text.Width + 1, text.Height + Math.Max(0, IconSize - LineHeight) + Ui.Scale(this, 4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var ink = kind == StatusKind.Error ? p.Danger : Soft && kind == StatusKind.Plain ? p.Muted : ForeColor;
        int size = IconSize, line = LineHeight, row = Math.Max(size, line), top = Ui.Scale(this, 2);
        var mark = new RectangleF(0, top + (row - size) / 2f, size, size);
        if (kind == StatusKind.Busy) Ui.DrawSpinner(g, Rectangle.Inflate(Rectangle.Round(mark), -1, -1), ink, angle, Ui.Scale(this, 3));
        else UiIcons.Draw(g, icon, mark, ink);
        Ui.DrawParagraph(g, Text, TextFont, new(TextLeft, top + (row - line) / 2 + Ui.Drop(TextFont), Math.Max(1, Width - TextLeft), Height), ink);
    }
}

/// <summary>Progress bar. A null value shows that work goes on without a known share.</summary>
public sealed class UiProgress : Control, IThemed
{
    private const double SweepSeconds = 1.4;
    private double? value = 0;
    private readonly Stopwatch moving = new();
    private System.Windows.Forms.Timer? mover;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    /// <summary>Share from 0 to 1, or null.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double? Value { get => value; set { this.value = value is { } share ? Math.Clamp(share, 0, 1) : null; UpdateMover(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); } }

    public UiProgress()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; Height = Ui.Scale(this, 12);
    }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateMover(); }
    protected override void Dispose(bool disposing) { if (disposing) { mover?.Dispose(); mover = null; } base.Dispose(disposing); }

    // The timer lives only while the bar is visible and the share is unknown.
    private void UpdateMover()
    {
        if (value is not null || !Visible || IsDisposed || !SystemInformation.UIEffectsEnabled) { mover?.Dispose(); mover = null; moving.Reset(); return; }
        if (mover is not null) return;
        mover = new() { Interval = 15 };
        mover.Tick += (_, _) => Invalidate();
        moving.Restart(); mover.Start();
    }

    /// <summary>Where the moving part stands, from 0 at the left edge to 1 at the right. It slows down at each edge and turns there.</summary>
    internal static double Swing(double seconds) => (1 - Math.Cos(Math.PI * seconds / SweepSeconds)) / 2;
    /// <summary>The filled part. Without a known share it is a third of the bar and goes from edge to edge, or stands in the middle when nothing may move.</summary>
    internal Rectangle Part(Rectangle bar, double seconds)
    {
        if (value is { } share) return bar with { Width = (int)(bar.Width * share) };
        var width = bar.Width * 34 / 100;
        return bar with { X = bar.X + (int)Math.Round((bar.Width - width) * (mover is null ? 0.5 : Swing(seconds))), Width = width };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Ui.Fill(g, ClientRectangle, BackColor);
        var bar = new Rectangle(0, (Height - Ui.Scale(this, 12)) / 2, Width, Ui.Scale(this, 12));
        Ui.FillRounded(g, bar, bar.Height / 2, Colors.Contrast ? Colors.Track : Colors.SunkenDeep);
        var part = Part(bar, moving.Elapsed.TotalSeconds);
        if (part.Width >= bar.Height) Ui.FillRounded(g, part, part.Height / 2, Colors.Foreground);
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new ProgressAccessible(this);
    private sealed class ProgressAccessible(UiProgress owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.ProgressBar;
        public override string? Value { get => owner.value is { } share ? $"{share * 100:0} %" : "Pågår"; set { } }
    }
}
