using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Themed horizontal slider. The native trackbar keeps a white channel in dark mode.</summary>
public sealed class UiSlider : Control, IThemed
{
    private int value, maximum = 100;
    private bool dragging;
    public event EventHandler? ValueChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get => maximum; set { maximum = Math.Max(1, value); Value = Math.Min(this.value, maximum); Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => value;
        set
        {
            var next = Math.Clamp(value, 0, maximum);
            if (next == this.value) return;
            this.value = next;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public UiSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Height = 32;
    }

    private Rectangle Track()
    {
        // Room for half the thumb and its focus ring.
        var inset = Ui.Scale(this, 16);
        return new(inset, Height / 2 - Ui.Scale(this, 3), Math.Max(1, Width - inset * 2), Ui.Scale(this, 6));
    }
    private int ValueAt(int x)
    {
        var track = Track();
        return (int)Math.Round((double)(x - track.Left) / track.Width * maximum);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors;
        var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var track = Track();
        var x = track.Left + (int)Math.Round((double)value / maximum * track.Width);
        Ui.FillRounded(g, track, track.Height / 2, p.Border);
        if (x > track.Left) Ui.FillRounded(g, track with { Width = x - track.Left }, track.Height / 2, Enabled ? p.Foreground : p.Disabled);
        var r = Ui.Scale(this, 11);
        var thumb = new Rectangle(x - r, Height / 2 - r, r * 2, r * 2);
        if (Focused && ShowFocusCues || PreviewFocus)
        {
            int outer = Ui.Scale(this, 5), inner = Ui.Scale(this, 2);
            Ui.FillCircle(g, Rectangle.Inflate(thumb, outer, outer), p.FocusOuter);
            Ui.FillCircle(g, Rectangle.Inflate(thumb, inner, inner), p.FocusInner);
        }
        Ui.FillCircle(g, thumb, Enabled ? p.AccentText : p.Disabled);
        var edge = Ui.Scale(this, 3);
        Ui.FillCircle(g, Rectangle.Inflate(thumb, -edge, -edge), Enabled ? p.Accent : p.Sunken);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreviewFocus { get; set; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus(); dragging = true; Capture = true; Value = ValueAt(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) Value = ValueAt(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = false; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var small = Math.Max(1, maximum / 100); var large = Math.Max(1, maximum / 10);
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.Down: Value -= small; break;
            case Keys.Right or Keys.Up: Value += small; break;
            case Keys.PageDown: Value -= large; break;
            case Keys.PageUp: Value += large; break;
            case Keys.Home: Value = 0; break;
            case Keys.End: Value = maximum; break;
            default: return;
        }
        e.Handled = true;
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new SliderAccessible(this);

    private sealed class SliderAccessible(UiSlider owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Slider;
        public override string? Value { get => $"{100.0 * owner.value / owner.maximum:0} %"; set { } }
    }
}
