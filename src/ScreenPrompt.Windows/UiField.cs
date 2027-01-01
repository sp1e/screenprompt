using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Rounded frame around a native field. A single-line text or number field becomes 44 pixels high; a larger control fills the frame.
/// The frame shows focus, error, read-only and disabled. Number fields get their own arrows in the design's width.</summary>
public sealed class UiField : Panel, IThemed
{
    private readonly int inset;
    private readonly bool line;
    private readonly SpinButtons? spin;
    private UiButton? attached;
    private bool error;

    public Control Inner { get; }
    /// <summary>Red outline. Say what is wrong in a text beside the field as well.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Error { get => error; set { if (error == value) return; error = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set { Colors = value; if (spin is not null) spin.Colors = value; ShowState(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreviewFocus { get; set; }

    public UiField(Control inner, int padding = 12)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner; inset = padding;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        line = inner is TextBox { Multiline: false } or UpDownBase;
        switch (inner)
        {
            case TextBoxBase text:
                text.BorderStyle = BorderStyle.None; text.ReadOnlyChanged += (_, _) => ShowState();
                // Its own height comes from another line height than the one the text is drawn with, and cuts the tail of a g.
                if (line) text.AutoSize = false;
                break;
            case ListBox list: list.BorderStyle = BorderStyle.None; break;
            case UpDownBase upDown:
                upDown.BorderStyle = BorderStyle.None; spin = new(upDown);
                // The field draws its own arrows; the native ones keep their place but stay hidden.
                if (upDown.Controls.Count > 0) upDown.Controls[0].Visible = false;
                break;
        }
        Margin = new(0, 0, 0, 8);
        Size = new(Math.Max(inner.Width, 120), Ui.Scale(this, 44));
        if (spin is not null) Controls.Add(spin);
        Controls.Add(inner);
        inner.Enter += (_, _) => Invalidate(); inner.Leave += (_, _) => Invalidate();
        inner.EnabledChanged += (_, _) => { ShowState(); PerformLayout(); };
        inner.FontChanged += (_, _) => PerformLayout();
        inner.TextChanged += (_, _) => { if (DrawsText) Invalidate(); };
    }

    /// <summary>The surface inside the frame. Read-only and disabled fields sit on the sunken surface.</summary>
    internal Color FillColor
    {
        get
        {
            var role = Ui.RoleOf(this);
            if (role == UiRole.Stage) return Colors.Stage;
            return role == UiRole.Sunken || !Inner.Enabled || Inner is TextBoxBase { ReadOnly: true } ? Colors.Sunken : Colors.Surface;
        }
    }

    /// <summary>Adds a button inside the right edge of the field, such as Nu beside a time.</summary>
    public UiButton Attach(string text, Action action, string accessibleName)
    {
        attached = Ui.Button(text, action, ButtonRole.Quiet);
        attached.AccessibleName = accessibleName;
        attached.Compact = true; attached.AutoSize = false;
        Controls.Add(attached);
        PerformLayout();
        return attached;
    }

    private void ShowState()
    {
        var fill = FillColor;
        if (Inner is TextBoxBase or UpDownBase) Inner.BackColor = fill;
        if (attached is not null) attached.BackColor = fill;
        spin?.Invalidate();
        Invalidate();
    }

    /// <summary>Windows draws disabled text in a gray of its own, too weak on the dark surface. The field then draws the text instead. Hidden characters stay with Windows.</summary>
    private bool DrawsText => line && !Inner.Enabled && !(Inner is TextBox text && (text.UseSystemPasswordChar || text.PasswordChar != '\0'));
    private bool ShowsFocus => Inner.ContainsFocus || PreviewFocus;
    private int AttachedWidth => attached is null ? 0 : Math.Max(Ui.Scale(this, 44), attached.GetPreferredSize(Size.Empty).Width);
    /// <summary>False hides the arrows of a number field that has a button instead. Up and down on the keyboard still step the value.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Arrows { get; set { if (field == value) return; field = value; if (spin is not null) spin.Visible = value; PerformLayout(); Invalidate(); } } = true;
    private int SpinWidth => spin is null || !Arrows ? 0 : Ui.Scale(this, 26);

    public override Size GetPreferredSize(Size proposedSize) => line ? new(Width, Ui.Scale(this, 44)) : base.GetPreferredSize(proposedSize);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Inner?.Parent != this) return;
        // The focus ring is five pixels wide and is drawn inside the edge.
        int edge = Ui.Scale(this, line ? 5 : 1), right = Width - edge;
        if (attached is not null) { right -= AttachedWidth; attached.Bounds = new(right + 1, edge, AttachedWidth - 1, Math.Max(1, Height - edge * 2)); }
        if (spin is not null && Arrows) { right -= SpinWidth; spin.Bounds = new(right, edge, SpinWidth, Math.Max(1, Height - edge * 2)); }
        var pad = Ui.Scale(this, inset) + (line ? 0 : Ui.Scale(this, 1));
        if (!line)
        {
            Inner.Bounds = new(pad, pad, Math.Max(1, right + edge - pad * 2), Math.Max(1, Height - pad * 2));
            // A list close to the frame follows the inside of its corners, so that a chosen row does not stick out over them.
            var corner = Corner - pad;
            ShowPart(corner > 0 ? new(Point.Empty, Inner.Size) : null, corner);
            return;
        }
        // The space for the native arrows lies under the field's own.
        var native = Inner is UpDownBase { Controls.Count: > 0 } upDown ? upDown.Controls[0].Width + 2 : 0;
        // Windows starts the text at the top of the control, so its place follows from the height of a line and not from that of the control.
        int text = Ui.Measure("M", Inner.Font).Height, height = Math.Min(Inner is TextBox ? text : Inner.PreferredSize.Height, Height - edge * 2);
        Inner.Bounds = new(pad, (Height - text) / 2 + Ui.Drop(Inner.Font), Math.Max(1, right - pad + native), height);
        // Without the field's own arrows nothing covers the native ones, so the control ends at the divider.
        ShowPart(DrawsText ? Rectangle.Empty : Arrows ? null : new(0, 0, Math.Max(1, right - pad), height));
    }

    /// <summary>A list that moves to another surface takes nothing of the frame with it.</summary>
    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        if (e.Control == Inner && !Inner.IsDisposed) ShowPart(null);
    }

    private int Corner => Ui.Scale(this, 6);
    private (Rectangle? Part, int Corner) shown;
    /// <summary>Limits what shows of the native control. Null shows all of it and an empty part hides it, while it keeps its place and its name for a screen reader.</summary>
    private void ShowPart(Rectangle? part, int corner = 0)
    {
        if (shown == (part, corner)) return;
        shown = (part, corner);
        var old = Inner.Region;
        if (part is { IsEmpty: false } box) { using var path = Ui.Rounded(box, corner); Inner.Region = new(path); }
        else Inner.Region = part is null ? null : new(Rectangle.Empty);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        var box = ClientRectangle;
        var focus = ShowsFocus && Inner is not PictureBox;
        var border = error ? p.Danger : focus ? p.FocusOuter : !Inner.Enabled || FillColor == p.Sunken ? p.Border : FillColor == p.Stage ? p.Stage : p.ControlBorder;
        if (focus && line) { box = Ui.FocusRing(g, this, p, box); border = FillColor; }
        Ui.DrawBox(g, box, Corner, FillColor, border, Ui.Scale(this, error || focus ? 2 : 1));
        using var divider = new Pen(Inner.Enabled ? p.ControlBorder : p.Border);
        if (attached is not null) g.DrawLine(divider, attached.Left - 1, box.Top + 1, attached.Left - 1, box.Bottom - 2);
        if (!DrawsText) return;
        var words = Inner.Text.Length > 0 ? Inner.Text : (Inner as TextBox)?.PlaceholderText ?? "";
        var end = spin is not null && Arrows ? spin.Left : attached is not null ? attached.Left - 1 : Inner.Right;
        Ui.DrawText(g, words, Inner.Font, new(Inner.Left, 0, Math.Max(1, end - Inner.Left), Height), p.Disabled);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (line && Inner.CanFocus) Inner.Focus(); }

    /// <summary>Two arrows for the mouse. The keyboard uses the field's own up and down keys.</summary>
    private sealed class SpinButtons : Control
    {
        private readonly UpDownBase owner;
        private readonly System.Windows.Forms.Timer repeat = new() { Interval = 400 };
        private int held;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);

        public SpinButtons(UpDownBase owner)
        {
            this.owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false; AccessibleRole = AccessibleRole.SpinButton; AccessibleName = "Öka eller minska";
            repeat.Tick += (_, _) => { repeat.Interval = 60; Step(); };
        }
        private void Step() { if (!owner.Enabled) { Release(); return; } if (held > 0) owner.UpButton(); else owner.DownButton(); }
        private void Release() { held = 0; repeat.Stop(); repeat.Interval = 400; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !owner.Enabled) return;
            owner.Focus(); held = e.Y < Height / 2 ? 1 : -1; Step(); repeat.Start(); Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Release(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Release(); }
        protected override void Dispose(bool disposing) { if (disposing) repeat.Dispose(); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var field = (UiField)Parent!;
            Ui.Fill(g, ClientRectangle, field.FillColor);
            var half = Height / 2;
            using (var divider = new Pen(owner.Enabled ? Colors.ControlBorder : Colors.Border)) g.DrawLine(divider, 0, 0, 0, Height);
            using (var hot = new SolidBrush(Colors.SunkenDeep)) if (held != 0) g.FillRectangle(hot, 1, held > 0 ? 0 : half, Width - 1, half);
            var size = Ui.Scale(this, 14); var ink = owner.Enabled ? Colors.Muted : Colors.Disabled;
            UiIcons.Draw(g, UiIcon.ChevronUp, new((Width - size) / 2f, (half - size) / 2f, size, size), ink);
            UiIcons.Draw(g, UiIcon.ChevronDown, new((Width - size) / 2f, half + (half - size) / 2f, size, size), ink);
        }
    }
}
