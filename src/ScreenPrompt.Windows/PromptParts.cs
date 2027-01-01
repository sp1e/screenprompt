using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Window that places its controls itself, in the scale of the monitor it stands on.</summary>
public abstract class PromptScaledForm : Form
{
    private Size smallest;

    /// <summary>Verification shows the window without taking the focus from the user.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;

    protected PromptScaledForm() => AutoScaleMode = AutoScaleMode.None;

    protected int S(int value) => Ui.Scale(this, value);

    /// <summary>Client sizes in pixels at 100 %. The window never opens larger than the work area.</summary>
    protected void SetSizes(Size wanted, Size smallest)
    {
        this.smallest = smallest;
        ApplyMinimum();
        var frame = SizeFromClientSize(Size.Empty);
        var area = Screen.FromControl(this).WorkingArea;
        ClientSize = new(Math.Min(S(wanted.Width), area.Width - frame.Width), Math.Min(S(wanted.Height), area.Height - frame.Height));
    }

    private void ApplyMinimum()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var size = SizeFromClientSize(new Size(S(smallest.Width), S(smallest.Height)));
        MinimumSize = new(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height));
    }

    /// <summary>Places every control. Called when the size, the scale or the shown controls change.</summary>
    private protected abstract void Arrange();

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyMinimum();
        Arrange();
        // Windows tells the child windows about the new scale after this message.
        BeginInvoke(new Action(() => { if (!IsDisposed) Arrange(); }));
    }
}

/// <summary>Label that draws one step of the type scale in the monitor's scale. The text wraps inside the width.</summary>
public sealed class PromptLabel : Label, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TextStep Step { get; set { field = value; Invalidate(); } }
    /// <summary>Bold words before the text, on the same line.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Lead { get; set { field = value; Invalidate(); } } = "";

    /// <summary>Icon before the text, shown while there is a text.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiIcon Icon { get; set; }

    public PromptLabel(string text, TextStep step, UiRole role = UiRole.Default)
    {
        AutoSize = false; UseMnemonic = false; Text = text; Step = step; Margin = Padding.Empty;
        Ui.Role(this, role);
    }

    private Font TextFont => Ui.FontFor(this, Step);
    private int LeadWidth => Icon != UiIcon.None && Text.Length > 0 ? Ui.Scale(this, 30) : Lead.Length == 0 ? 0 : Ui.Measure(Lead, Ui.FontFor(this, TextStep.Bold14)).Width + Ui.Scale(this, 4);
    /// <summary>Size of the text on one line, or wrapped inside the width.</summary>
    public Size SizeFor(int width = 0)
    {
        var text = Ui.Measure(Text.Length == 0 ? " " : Text, TextFont, width > LeadWidth ? width - LeadWidth : 0);
        return new(LeadWidth + text.Width + 1, text.Height + Ui.Drop(TextFont));
    }
    public override Size GetPreferredSize(Size proposedSize) => SizeFor();
    /// <summary>Height of the row that a heading takes. The font's own line is higher and may reach into the space around it.</summary>
    internal int Row => Ui.Scale(this, Step switch { TextStep.Title28 => 34, TextStep.Section22 => 26, TextStep.Heading18 => 24, _ => 21 });

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Fill(e.Graphics, ClientRectangle, BackColor);
        var left = LeadWidth;
        if (Icon != UiIcon.None && left > 0) UiIcons.Draw(e.Graphics, Icon, new(0, 0, Ui.Scale(this, 20), Ui.Scale(this, 20)), ForeColor);
        else if (left > 0) Ui.DrawParagraph(e.Graphics, Lead, Ui.FontFor(this, TextStep.Bold14), new(0, Ui.Drop(TextFont), left, Height), ForeColor);
        Ui.DrawParagraph(e.Graphics, Text, TextFont, new(left, Ui.Drop(TextFont), Math.Max(1, Width - left), Height), ForeColor);
    }
}

/// <summary>Status line with an icon beside the text. The text wraps inside the width. The ring turns only while work goes on and the line is visible.</summary>
public sealed class PromptStatus : Control, IThemed
{
    private System.Windows.Forms.Timer? spinner;
    private int angle;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    public StatusKind Kind { get; private set; }
    /// <summary>Bold text, for the status that leads a wide footer.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Strong { get; set { if (field == value) return; field = value; Invalidate(); } }
    /// <summary>True while the ring turns.</summary>
    internal bool Turning => spinner is not null;

    public PromptStatus()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false; AccessibleRole = AccessibleRole.StatusBar; Font = Ui.Body; Margin = Padding.Empty;
    }

    public void Show(string text, StatusKind kind = StatusKind.Plain)
    {
        Kind = kind; Text = text; AccessibleName = text;
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        UpdateSpinner();
        Parent?.PerformLayout(this, nameof(PreferredSize)); Invalidate();
    }

    private void UpdateSpinner()
    {
        if (Kind != StatusKind.Busy || !Visible || IsDisposed || !SystemInformation.UIEffectsEnabled) { spinner?.Dispose(); spinner = null; return; }
        if (spinner is not null) return;
        spinner = new() { Interval = 80 };
        spinner.Tick += (_, _) => { angle = (angle + 36) % 360; Invalidate(new Rectangle(0, 0, TextLeft, Height)); };
        spinner.Start();
    }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateSpinner(); }
    protected override void Dispose(bool disposing) { if (disposing) { spinner?.Dispose(); spinner = null; } base.Dispose(disposing); }

    private Font TextFont => Ui.FontFor(this, Strong ? TextStep.Bold14 : Kind == StatusKind.Error ? TextStep.Strong14 : TextStep.Small14);
    private int TextLeft => Kind == StatusKind.Plain ? 0 : Ui.Scale(this, 28);
    public override Size GetPreferredSize(Size proposedSize)
    {
        var limit = proposedSize.Width is > 1 and < short.MaxValue ? proposedSize.Width : 0;
        var text = Ui.Measure(Text.Length == 0 ? " " : Text, TextFont, limit > TextLeft ? limit - TextLeft : 0);
        return new(TextLeft + text.Width + 1, Math.Max(Ui.Scale(this, 24), text.Height + Ui.Scale(this, 4)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var ink = Kind == StatusKind.Error ? Colors.Danger : ForeColor;
        int size = Ui.Scale(this, 20), top = Ui.Scale(this, 2);
        if (Kind == StatusKind.Busy) Ui.DrawSpinner(g, new(1, top + 1, size - 2, size - 2), ink, angle, Ui.Scale(this, 3));
        else if (Kind != StatusKind.Plain) UiIcons.Draw(g, Kind switch { StatusKind.Done => UiIcon.Check, StatusKind.Info => UiIcon.Info, _ => UiIcon.Warning }, new(0, top, size, size), ink);
        Ui.DrawParagraph(g, Text, TextFont, new(TextLeft, top + Ui.Drop(TextFont), Math.Max(1, Width - TextLeft), Height), ink);
    }
}

/// <summary>Bordered box on the raised surface.</summary>
public class PromptCard : Panel, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public PromptCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Ui.Role(this, UiRole.Surface);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Fill(e.Graphics, ClientRectangle, Parent?.BackColor ?? BackColor);
        Ui.DrawBox(e.Graphics, ClientRectangle, Ui.Scale(this, 6), BackColor, Colors.Border, Ui.Scale(this, 1));
    }
}

/// <summary>Bar across the window on the raised surface, with a line towards the content.</summary>
public class PromptBar : Panel, IThemed
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public PromptBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Ui.Role(this, UiRole.Surface);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Fill(e.Graphics, ClientRectangle, BackColor);
        using var line = new SolidBrush(Colors.Border);
        var thick = Ui.Scale(this, 1);
        e.Graphics.FillRectangle(line, 0, Dock == DockStyle.Bottom ? 0 : Height - thick, Width, thick);
    }
}

/// <summary>Bottom bar with the status to the left and the buttons to the right. Without room the status gets a line of its own
/// above the buttons, and then the key symbols give way.</summary>
public sealed class PromptFooter : PromptBar
{
    private readonly UiButton[] buttons;
    private readonly string?[] hints;
    private bool arranging;

    public PromptStatus Status { get; } = new();
    /// <summary>Second line under the status in a wide window.</summary>
    public PromptLabel Note { get; } = new("", TextStep.Small14, UiRole.Muted) { Visible = false };
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowNote { get; set { if (field == value) return; field = value; Note.Visible = value; PerformLayout(); } }

    public PromptFooter(params UiButton[] buttons)
    {
        this.buttons = buttons;
        hints = [.. buttons.Select(button => button.Hint)];
        Dock = DockStyle.Bottom; AutoSize = true;
        for (var i = 0; i < buttons.Length; i++) { buttons[i].AutoSize = false; buttons[i].TabIndex = i; }
        Controls.Add(Status); Controls.Add(Note); Controls.AddRange(buttons);
    }

    private int ButtonsWidth(bool withHints)
    {
        for (var i = 0; i < buttons.Length; i++) if (buttons[i].Hint != (withHints ? hints[i] : null)) buttons[i].Hint = withHints ? hints[i] : null;
        return buttons.Sum(button => button.GetPreferredSize(Size.Empty).Width) + Ui.Scale(this, 12) * (buttons.Length - 1);
    }

    private readonly record struct Shape(bool Beside, int Row, int Room, int Status, int Note, int Height);

    private Shape Measure(int width)
    {
        int gap = Ui.Scale(this, 16), inner = width - Ui.Scale(this, 40), space = Ui.Scale(this, 12), high = Ui.Scale(this, 44);
        var row = ButtonsWidth(true);
        var least = Status.Text.Length == 0 ? 0 : Ui.Scale(this, 230) + gap;
        if (row + least > inner) row = ButtonsWidth(false);
        var beside = row + least <= inner;
        var room = Math.Max(1, beside ? inner - row - gap : inner);
        var status = Status.Text.Length == 0 ? 0 : Status.GetPreferredSize(new(room, 0)).Height;
        var note = ShowNote ? Note.SizeFor(room).Height : 0;
        var height = beside ? Math.Max(Ui.Scale(this, 76), Math.Max(status + note, high) + space * 2) : status + note + Ui.Scale(this, 8) + high + space * 2;
        return new(beside, row, room, status, note, height);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (arranging || buttons is null) return Size;
        arranging = true;
        try { var width = proposedSize.Width > 1 ? proposedSize.Width : Width; return new(width, Measure(width).Height); }
        finally { arranging = false; }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (arranging || buttons is null || Width <= 0) return;
        arranging = true;
        var shape = Measure(Width);
        try { Arrange(shape); } finally { arranging = false; }
        // The window gives the bar its height, so a longer status has to ask for a new one.
        if (Height != shape.Height) Parent?.PerformLayout(this, nameof(PreferredSize));
    }

    private void Arrange(Shape shape)
    {
        int side = Ui.Scale(this, 20), space = Ui.Scale(this, 12), high = Ui.Scale(this, 44);
        var top = shape.Beside ? (shape.Height - shape.Status - shape.Note) / 2 : space;
        Status.Bounds = new(side, top, shape.Room, shape.Status);
        Note.Bounds = new(side, top + shape.Status, shape.Room, shape.Note);
        var x = Width - side - shape.Row; var y = shape.Beside ? (shape.Height - high) / 2 : shape.Height - space - high;
        foreach (var button in buttons)
        {
            var size = button.GetPreferredSize(Size.Empty);
            button.Bounds = new(x, y, size.Width, high);
            x += size.Width + space;
        }
    }
}

/// <summary>The appearance list with its label, for the right end of the band.</summary>
public sealed class PromptAppearance : Panel
{
    private readonly PromptLabel label = new("Utseende", TextStep.Strong14);
    public UiComboBox List { get; } = new() { Name = "theme", AccessibleName = "Utseende: följ systemet, ljust eller mörkt" };

    public PromptAppearance(ThemeChoice chosen)
    {
        List.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]);
        List.SelectedIndex = (int)chosen;
        Controls.Add(label); Controls.Add(List);
        Size = PreferredSize;
    }

    /// <summary>On the band the parts take the band's colors, elsewhere the window's.</summary>
    internal void OnBand(bool value)
    {
        foreach (Control control in new Control[] { this, label, List }) Ui.Role(control, value ? UiRole.Band : UiRole.Default);
        // Lighter than the names of the stops, so that the label does not read as a fourth stop.
        label.Step = value ? TextStep.Small14 : TextStep.Strong14;
        Size = PreferredSize;
    }

    /// <summary>A narrow band drops the label; the list keeps its name for screen readers.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowLabel { get; set { if (field == value) return; field = value; label.Visible = value; Size = PreferredSize; } } = true;
    private int LabelWidth => ShowLabel ? label.SizeFor().Width + Ui.Scale(this, 8) : 0;

    public override Size GetPreferredSize(Size proposedSize) => new(LabelWidth + Ui.Scale(this, 158), Ui.Scale(this, Ui.RoleOf(List) == UiRole.Band ? 40 : 44));
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Size = PreferredSize; }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (List is null || label is null) return;
        var text = label.SizeFor();
        label.Bounds = new(0, (Height - text.Height) / 2, text.Width, text.Height);
        List.Width = Ui.Scale(this, 158);
        List.Location = new(LabelWidth, (Height - List.Height) / 2);
    }
}
