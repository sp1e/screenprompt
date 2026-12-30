using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Base for self-drawn controls with several parts: one tab stop, arrow keys between the parts, and every part exposed to screen readers.</summary>
public abstract class UiItemControl : Control, IThemed
{
    private int hot = -1, focused;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    /// <summary>Component proofs show the keyboard focus without activating a window.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreviewFocus { get; set; }

    protected UiItemControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Font = Ui.Body;
    }

    internal abstract int ItemCount { get; }
    internal abstract Rectangle ItemBounds(int index);
    internal abstract string ItemName(int index);
    internal abstract AccessibleRole ItemRole { get; }
    internal virtual AccessibleStates ItemState(int index) => AccessibleStates.Focusable;
    internal virtual bool ItemEnabled(int index) => Enabled;
    /// <summary>The user chose the part, with the mouse, the keyboard or a screen reader.</summary>
    internal abstract void Activate(int index);

    protected int HotItem => hot;
    protected bool ShowsFocus => Focused && ShowFocusCues || PreviewFocus;
    /// <summary>The part that the keyboard acts on.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int FocusedItem
    {
        get => Math.Clamp(focused, 0, Math.Max(0, ItemCount - 1));
        set
        {
            if (value < 0 || value >= ItemCount) return;
            var changed = focused != value; focused = value; Invalidate();
            if (changed && Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, value);
        }
    }

    internal int ItemAt(Point point)
    {
        for (var i = ItemCount - 1; i >= 0; i--) if (ItemBounds(i).Contains(point)) return i;
        return -1;
    }

    protected void MoveFocus(int from, int step)
    {
        for (var i = from; i >= 0 && i < ItemCount; i += step) if (ItemEnabled(i)) { FocusedItem = i; return; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var over = ItemAt(e.Location);
        if (over == hot) return;
        hot = over; Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot >= 0) { hot = -1; Invalidate(); } }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); hot = -1; Invalidate(); }
    protected override AccessibleObject CreateAccessibilityInstance() => new ItemsAccessible(this);

    protected virtual AccessibleRole ContainerRole => AccessibleRole.Grouping;
    protected virtual string? ContainerValue => null;

    private sealed class ItemsAccessible(UiItemControl owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => owner.AccessibleRole == AccessibleRole.Default ? owner.ContainerRole : owner.AccessibleRole;
        public override string? Value { get => owner.ContainerValue; set { } }
        public override int GetChildCount() => owner.ItemCount;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner.ItemCount ? new ItemAccessible(owner, index, this) : null;
        public override AccessibleObject? GetFocused() => owner.Focused && owner.ItemCount > 0 ? GetChild(owner.FocusedItem) : null;
        public override AccessibleObject? HitTest(int x, int y) => owner.ItemAt(owner.PointToClient(new(x, y))) is var i && i >= 0 ? GetChild(i) : Bounds.Contains(x, y) ? this : null;
    }

    private sealed class ItemAccessible(UiItemControl owner, int index, AccessibleObject parent) : AccessibleObject
    {
        public override AccessibleObject Parent => parent;
        public override string? Name { get => index < owner.ItemCount ? owner.ItemName(index) : null; set { } }
        public override AccessibleRole Role => owner.ItemRole;
        public override Rectangle Bounds => index < owner.ItemCount ? owner.RectangleToScreen(owner.ItemBounds(index)) : Rectangle.Empty;
        public override AccessibleStates State => index >= owner.ItemCount ? AccessibleStates.Unavailable
            : owner.ItemState(index) | (owner.ItemEnabled(index) ? 0 : AccessibleStates.Unavailable) | (owner.Focused && owner.FocusedItem == index ? AccessibleStates.Focused : 0);
        public override string DefaultAction => "Välj";
        public override void DoDefaultAction() { if (index < owner.ItemCount && owner.ItemEnabled(index)) owner.Activate(index); }
        public override AccessibleObject? Navigate(AccessibleNavigation direction) => direction switch
        {
            AccessibleNavigation.Next or AccessibleNavigation.Right => parent.GetChild(index + 1),
            AccessibleNavigation.Previous or AccessibleNavigation.Left => parent.GetChild(index - 1),
            _ => null,
        };
    }
}
