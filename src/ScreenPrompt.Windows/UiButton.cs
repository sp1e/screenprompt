using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Owner-drawn button: 44 pixels high, 36 when compact and 56 when large. Role, icon, key symbol, toggle and busy state.</summary>
public sealed class UiButton : Button, IThemed
{
    private bool hover, pressed, compact, large, sign, busy;
    private bool? toggled;
    private string? hint;
    private UiIcon icon;
    private Color? swatch;
    private System.Windows.Forms.Timer? spinner;
    private int angle;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonRole Role { get; set; }
    /// <summary>Shortcut, drawn as a key symbol beside the text.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Hint { get => hint; set { hint = value; Resized(); } }
    /// <summary>Shorter button for dense side panels and toolbars.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact { get => compact; set { compact = value; Padding = value ? new(12, 3, 12, 3) : new(16, 4, 16, 4); Font = value ? Ui.SmallStrong : Ui.Strong; } }
    /// <summary>The text in the sign typeface, as the names of the stops, for the few actions that end a window.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Sign { get => sign; set { sign = value; Resized(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Large { get => large; set { large = value; Padding = value ? new(26, 4, 26, 4) : new(16, 4, 16, 4); Resized(); } }
    /// <summary>A button with an icon and no text is square and needs an AccessibleName.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiIcon Icon { get => icon; set { icon = value; Resized(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IconAfterText { get; set; }
    /// <summary>A square in this color in place of the icon, for a button that chooses a color.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Swatch { get => swatch; set { swatch = value; Resized(); } }
    /// <summary>Null is an ordinary button. True or false makes it a toggle whose owner sets the value on Click.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool? Toggled { get => toggled; set { if (toggled == value) return; toggled = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } }
    /// <summary>Shows a spinner in place of the icon and ignores clicks. The timer lives only while the button is busy and visible.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Busy { get => busy; set { if (busy == value) return; busy = value; UpdateSpinner(); Resized(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    /// <summary>Component proofs draw a state without a mouse or focus.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal PreviewState Preview { get; set; }
    internal enum PreviewState { None, Hover, Pressed, Focus }

    public UiButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        AutoSize = true;
        Font = Ui.Strong;
        Padding = new(16, 4, 16, 4);
        Margin = new(0, 0, 8, 8);
    }

    private Font TextFont => Ui.FontFor(this, sign ? (Heavy ? TextStep.Heading18 : TextStep.Stop16) : large ? (Heavy ? TextStep.Bold18 : TextStep.Strong18)
        : compact ? (Heavy ? TextStep.Bold14 : TextStep.Strong14) : Heavy ? TextStep.Bold16 : TextStep.Strong16);
    private bool Heavy => Role is ButtonRole.Primary or ButtonRole.Strong or ButtonRole.Danger;
    private int Gap => Ui.Scale(this, compact ? 7 : 9);
    private int IconSize => Icon == UiIcon.None && swatch is null && !busy ? 0 : Ui.Scale(this, busy || compact ? 18 : large ? 24 : 20);
    private Size HintSize => Hint is null ? Size.Empty : KeyCap.Measure(this, Hint);

    public override Size GetPreferredSize(Size proposedSize)
    {
        var height = Ui.Scale(this, compact ? 36 : large ? 56 : 44);
        var text = Text.Length == 0 ? Size.Empty : Ui.Measure(Text, TextFont);
        if (text.IsEmpty && Hint is null) return new(Math.Max(MinimumSize.Width, height), Math.Max(MinimumSize.Height, height));
        var width = text.Width + (IconSize > 0 ? IconSize + Gap : 0) + (Hint is null ? 0 : HintSize.Width + Gap + Ui.Scale(this, 2)) + Ui.Scale(this, Padding.Horizontal) + 2;
        return new(Math.Max(MinimumSize.Width, width), Math.Max(Math.Max(MinimumSize.Height, height), text.Height + Ui.Scale(this, Padding.Vertical)));
    }

    private void Resized() { if (AutoSize) Parent?.PerformLayout(this, nameof(PreferredSize)); Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { hover = pressed = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnClick(EventArgs e) { if (!busy) base.OnClick(e); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateSpinner(); }
    protected override void Dispose(bool disposing) { if (disposing) { spinner?.Dispose(); spinner = null; } base.Dispose(disposing); }

    private void UpdateSpinner()
    {
        if (!busy || !Visible || !SystemInformation.UIEffectsEnabled) { spinner?.Dispose(); spinner = null; return; }
        if (spinner is not null) return;
        spinner = new() { Interval = 80 };
        spinner.Tick += (_, _) => { angle = (angle + 36) % 360; Invalidate(); };
        spinner.Start();
    }

    private (Color Fill, Color Border, Color Text, int Width) Look()
    {
        var p = Colors;
        if (!Enabled) return Role is ButtonRole.Quiet or ButtonRole.QuietDanger ? (BackColor, BackColor, p.Disabled, 0) : (p.Sunken, p.Border, p.Disabled, Role == ButtonRole.Strong ? 2 : 1);
        var down = (pressed || Preview == PreviewState.Pressed) && !busy;
        var over = (hover || Preview == PreviewState.Hover) && !busy;
        if (toggled == true) return (down ? p.AccentPressed : over ? p.AccentHover : p.Accent, p.Foreground, p.AccentText, 1);
        switch (Role)
        {
            case ButtonRole.Primary: return (down ? p.AccentPressed : over ? p.AccentHover : p.Accent, Color.Empty, p.AccentText, 0);
            case ButtonRole.Danger: return (down ? p.DangerPressed : over ? p.DangerHover : p.Danger, Color.Empty, p.DangerText, 0);
            case ButtonRole.Quiet: return (down ? p.SunkenDeep : over ? p.Sunken : BackColor, Color.Empty, p.Foreground, 0);
            case ButtonRole.QuietDanger: return (down || over ? p.DangerSurface : BackColor, Color.Empty, p.Danger, 0);
            case ButtonRole.DangerText: return (down || over ? p.DangerSurface : p.Surface, down || over ? p.Danger : p.ControlBorder, p.Danger, 1);
            default:
                var strong = Role == ButtonRole.Strong;
                return (down ? p.SunkenDeep : over ? p.Sunken : p.Surface, strong || down || over ? p.Foreground : p.ControlBorder, p.Foreground, strong ? 2 : 1);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var look = Look();
        var box = ClientRectangle;
        if (Focused && ShowFocusCues || Preview == PreviewState.Focus) box = Ui.FocusRing(g, this, Colors, box);
        Ui.DrawBox(g, box, Ui.Scale(this, 6), look.Fill, look.Border, look.Width == 0 ? 0 : Math.Max(1, Ui.Scale(this, look.Width)));
        PaintContent(g, look.Text);
    }

    private void PaintContent(Graphics g, Color ink)
    {
        var text = TextFont;
        var side = Math.Min(Ui.Scale(this, Padding.Left), Math.Max(0, (Width - IconSize) / 2));
        var room = Math.Max(0, Width - side * 2);
        var iconRoom = IconSize == 0 ? 0 : IconSize + (Text.Length > 0 ? Gap : 0);
        var hintRoom = Hint is null ? 0 : HintSize.Width + Gap + Ui.Scale(this, 2);
        var textWidth = Text.Length == 0 ? 0 : Math.Min(Ui.Measure(Text, text).Width, Math.Max(0, room - iconRoom - hintRoom));
        var left = TextAlign == ContentAlignment.MiddleLeft;
        var x = left ? side : (Width - iconRoom - textWidth - hintRoom) / 2;
        if (IconSize > 0)
        {
            var place = new Rectangle(IconAfterText ? x + textWidth + iconRoom - IconSize : x, (Height - IconSize) / 2, IconSize, IconSize);
            if (busy) PaintSpinner(g, place, ink);
            else if (swatch is { } color) Ui.DrawBox(g, place, Ui.Scale(this, 4), color, ink, Math.Max(1, Ui.Scale(this, 1)));
            else UiIcons.Draw(g, Icon, place, ink);
        }
        Ui.DrawText(g, Text, text, new(IconAfterText ? x : x + iconRoom, 0, textWidth, Height), ink);
        if (Hint is null) return;
        var key = HintSize;
        KeyCap.Draw(g, this, Hint, new(left ? Width - side - key.Width : x + iconRoom + textWidth + hintRoom - key.Width, (Height - key.Height) / 2, key.Width, key.Height), ink);
    }

    private void PaintSpinner(Graphics g, Rectangle box, Color ink) => Ui.DrawSpinner(g, box, ink, angle, Ui.Scale(this, 3));

    protected override AccessibleObject CreateAccessibilityInstance() => new ButtonAccessible(this);

    private sealed class ButtonAccessible(UiButton owner) : ButtonBaseAccessibleObject(owner)
    {
        public override AccessibleRole Role => owner.AccessibleRole != AccessibleRole.Default ? owner.AccessibleRole : owner.toggled is null ? AccessibleRole.PushButton : AccessibleRole.CheckButton;
        public override AccessibleStates State => base.State | (owner.toggled == true ? AccessibleStates.Checked : 0) | (owner.busy ? AccessibleStates.Busy : 0);
        public override string? KeyboardShortcut => owner.Hint ?? base.KeyboardShortcut;
    }
}
