using System.ComponentModel;

namespace ScreenPrompt;

public enum WayStop { Record, Review, HandOver }
public enum WayState { Passed, Here, Remaining }
public sealed class WayStopEventArgs(WayStop stop) : EventArgs { public WayStop Stop { get; } = stop; }

/// <summary>The band with the three stops on the way: Spela in, Granska and Lämna över. 64 pixels high, or 44 when Compact.
/// The band never moves by itself: StopSelected asks the owner, who sets Current when the window has changed.</summary>
public sealed class WayBand : UiItemControl
{
    private static readonly string[] Names = ["Spela in", "Granska", "Lämna över"];
    private readonly string?[] status = new string?[3];
    private readonly bool[] enabled = [true, true, true];
    private readonly bool?[] passed = new bool?[3];
    private WayStop current;
    private bool compact, recording;
    private Control? trailing;
    private ToolTip? tip;
    private int down = -1;

    /// <summary>The user chose another stop than the current one, by mouse, keyboard or screen reader.</summary>
    public event EventHandler<WayStopEventArgs>? StopSelected;

    public WayBand()
    {
        AccessibleName = "Stopp på vägen";
        Dock = DockStyle.Top;
        SetHeight();
    }

    /// <summary>The low band for the quick panel, the recording bar and the preparation window.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact { get => compact; set { compact = value; SetHeight(); Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WayStop Current
    {
        get => current;
        set
        {
            if (current == value) return;
            current = value; FocusedItem = (int)value; Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.Selection, (int)value);
        }
    }
    /// <summary>Red node at the current stop while a recording runs.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Recording { get => recording; set { if (recording == value) return; recording = value; Invalidate(); } }
    /// <summary>Control at the right edge, for example the appearance list. It is placed by the band and takes the band's colors.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? Trailing
    {
        get => trailing;
        set
        {
            if (trailing is not null) { trailing.SizeChanged -= TrailingResized; Controls.Remove(trailing); }
            trailing = value;
            if (value is not null) { UseBandColors(value); Controls.Add(value); value.SizeChanged += TrailingResized; }
            PerformLayout(); Invalidate();
        }
    }

    /// <summary>Short word under the name, such as "42 s inspelat". Null shows only the name.</summary>
    public void SetStatus(WayStop stop, string? text) { if (status[(int)stop] == text) return; status[(int)stop] = text; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.NameChange, (int)stop); }
    public string? StatusOf(WayStop stop) => status[(int)stop];
    /// <summary>A disabled stop is dimmed and cannot be chosen, for example while a job runs.</summary>
    public void SetStopEnabled(WayStop stop, bool value) { if (enabled[(int)stop] == value) return; enabled[(int)stop] = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, (int)stop); }
    public bool IsStopEnabled(WayStop stop) => Enabled && enabled[(int)stop];
    /// <summary>Overrides the state that follows from the order, for example when the user has gone back. Null follows the order again.</summary>
    public void SetPassed(WayStop stop, bool? value) { passed[(int)stop] = value; Invalidate(); }
    public WayState StateOf(WayStop stop) => stop == current ? WayState.Here : passed[(int)stop] ?? stop < current ? WayState.Passed : WayState.Remaining;

    private void TrailingResized(object? sender, EventArgs e) => PerformLayout();
    private static void UseBandColors(Control control)
    {
        Ui.Role(control, UiRole.Band);
        if (control is Label label) label.Font = Ui.SmallStrong;
        foreach (Control child in control.Controls) UseBandColors(child);
    }
    private void SetHeight() => Height = Ui.Scale(this, compact ? 44 : 64);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetHeight(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetHeight(); }
    protected override void Dispose(bool disposing) { if (disposing) tip?.Dispose(); base.Dispose(disposing); }

    internal override int ItemCount => 3;
    internal override AccessibleRole ItemRole => AccessibleRole.PushButton;
    internal override string ItemName(int index)
    {
        var state = StateOf((WayStop)index) switch { WayState.Passed => "klart", WayState.Here => recording ? "spelar in" : "du är här", _ => "kvar" };
        return status[index] is { Length: > 0 } text ? $"{Names[index]}, {state}, {text}" : $"{Names[index]}, {state}";
    }
    internal override AccessibleStates ItemState(int index) => AccessibleStates.Focusable | (index == (int)current ? AccessibleStates.Selected : 0);
    internal override bool ItemEnabled(int index) => IsStopEnabled((WayStop)index);
    internal override void Activate(int index)
    {
        FocusedItem = index;
        if (index != (int)current && ItemEnabled(index)) StopSelected?.Invoke(this, new((WayStop)index));
    }

    // ---- Layout ------------------------------------------------------------------------------------------------

    private int S(int value) => Ui.Scale(this, value);
    private Font NameFont(bool here) => Ui.FontFor(this, compact ? here ? TextStep.Bold14 : TextStep.Strong14 : here ? TextStep.Heading18 : TextStep.Strong16);
    private Font StatusFont(bool here) => Ui.FontFor(this, compact ? TextStep.Small14 : here ? TextStep.Strong13 : TextStep.Small13);
    private int Node => S(compact ? 14 : 24);
    private int NodeGap => S(compact ? 7 : 12);
    private int LineMargin => S(compact ? 8 : 14);

    private readonly record struct Place(Rectangle Block, bool Named, bool WithStatus);

    private int TextWidth(int index, bool withStatus)
    {
        var here = index == (int)current;
        var name = Ui.Measure(Names[index], NameFont(here)).Width;
        if (status[index] is not { Length: > 0 } text || !withStatus || compact && !here) return name + 1;
        var second = Ui.Measure(text, StatusFont(here)).Width;
        return (compact ? name + S(8) + second : Math.Max(name, second)) + 1;
    }
    private int ContentWidth(int index, bool named, bool withStatus = true)
    {
        var width = Node + (named ? NodeGap + TextWidth(index, withStatus) : 0);
        if (index == (int)current) return width + S(compact ? 26 : 44);
        return Math.Max(width + S(compact ? 0 : 8), named ? 0 : S(28));
    }

    /// <summary>The first stop keeps its own width, the other two share the rest with their lines. Without room the names of the other stops give way first, then the status words.</summary>
    private Place[] Places()
    {
        var here = (int)current;
        var left = here == 0 && compact ? 0 : S(compact ? 12 : 16);
        var right = trailing is not null ? trailing.PreferredSize.Width + S(compact ? 24 : 44) : here == 2 ? 0 : S(compact ? 12 : 16);
        var minimum = LineMargin * 2 + S(compact ? 8 : 14);
        var room = Math.Max(0, Width - left - right);
        var named = Enumerable.Range(0, 3).Sum(i => ContentWidth(i, true)) + minimum * 2 <= room;
        var widths = Enumerable.Range(0, 3).Select(i => ContentWidth(i, named || i == here)).ToArray();
        var words = widths.Sum() + minimum * 2 <= room;
        if (!words) widths[here] = ContentWidth(here, true, false);
        var shared = Math.Max(0, room - widths[0]);
        var second = Math.Max(widths[1] + minimum, Math.Min(shared / 2, shared - widths[2] - minimum));
        var places = new Place[3];
        places[0] = new(new(left, 0, widths[0], Height), named || here == 0, words);
        places[1] = new(new(left + widths[0] + second - widths[1], 0, widths[1], Height), named || here == 1, words);
        places[2] = new(new(Math.Max(places[1].Block.Right + minimum, left + room - widths[2]), 0, widths[2], Height), named || here == 2, words);
        return places;
    }
    internal override Rectangle ItemBounds(int index) => Places()[index].Block;
    /// <summary>False when the band is too narrow for the names of all three stops.</summary>
    internal bool ShowsAllNames => Places().All(place => place.Named);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (trailing is null) return;
        // The preferred size is right before the control's own layout has run.
        var size = trailing.PreferredSize;
        trailing.Location = new(Width - S(compact ? 12 : 20) - size.Width, (Height - size.Height) / 2);
    }

    // ---- Painting ----------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, p.Band);
        var places = Places();
        for (var i = 1; i < 3; i++) PaintLine(g, p, places[i - 1].Block.Right, places[i].Block.Left, StateOf((WayStop)i) == WayState.Remaining);
        for (var i = 0; i < 3; i++) PaintStop(g, p, i, places[i]);
    }

    private void PaintLine(Graphics g, Palette p, int from, int to, bool dashed)
    {
        int left = from + LineMargin, right = to - LineMargin, height = S(compact ? 3 : 4), top = (Height - height) / 2;
        using var brush = new SolidBrush(p.BandText);
        if (!dashed) { if (right > left) g.FillRectangle(brush, left, top, right - left, height); return; }
        for (var x = left; x < right; x += S(16)) g.FillRectangle(brush, x, top, Math.Min(S(8), right - x), height);
    }

    private void PaintStop(Graphics g, Palette p, int index, Place place)
    {
        var state = StateOf((WayStop)index); var here = state == WayState.Here;
        var block = place.Block;
        var ink = here ? p.HereText : ItemEnabled(index) ? p.BandText : Palette.Mix(p.BandText, p.Band, 0.35);
        if (here) using (var fill = new SolidBrush(p.Here)) g.FillRectangle(fill, block);
        if (index == FocusedItem && ShowsFocus) PaintFocus(g, p, block, here);
        var x = block.Left + S(here ? compact ? 12 : 20 : compact ? 0 : 4);
        if (!place.Named) x = block.Left + (block.Width - Node) / 2;
        PaintNode(g, p, new(x, (Height - Node) / 2, Node, Node), state, ink);
        if (place.Named) PaintNames(g, index, x + Node + NodeGap, here, ink, place.WithStatus);
    }

    private void PaintFocus(Graphics g, Palette p, Rectangle block, bool here)
    {
        var box = here ? block : Rectangle.Inflate(block, S(4), 0);
        box = Rectangle.Intersect(box, ClientRectangle);
        if (!here) box.Inflate(0, -S(compact ? 4 : 6));
        var inside = Ui.FocusRing(g, this, p, box, 4);
        Ui.FillRounded(g, inside, S(2), here ? p.Here : p.Band);
    }

    private void PaintNode(Graphics g, Palette p, Rectangle node, WayState state, Color ink)
    {
        if (state == WayState.Here) { Ui.FillCircle(g, node, recording ? p.Recording : ink); return; }
        Ui.FillCircle(g, node, ink);
        if (state == WayState.Remaining) { var edge = S(compact ? 2 : 3); Ui.FillCircle(g, Rectangle.Inflate(node, -edge, -edge), p.Band); return; }
        if (compact) return;
        var size = S(14);
        UiIcons.Draw(g, UiIcon.Check, new(node.Left + (node.Width - size) / 2f, node.Top + (node.Height - size) / 2f, size, size), p.Band);
    }

    private void PaintNames(Graphics g, int index, int x, bool here, Color ink, bool withStatus)
    {
        Font name = NameFont(here), second = StatusFont(here);
        var width = TextWidth(index, withStatus); var nameWidth = Ui.Measure(Names[index], name).Width + 1;
        var text = withStatus ? status[index] : null; var both = text is { Length: > 0 } && !compact;
        // Two lines stand 21 and 17 pixels high around the middle of the band.
        var row = both ? new Rectangle(x, Height / 2 - S(20), width, S(22)) : new Rectangle(x, 0, nameWidth, Height);
        Ui.DrawText(g, Names[index], name, row, ink);
        if (index == HotItem && !here && ItemEnabled(index))
        {
            var middle = row.Top + row.Height / 2 + (int)(name.Size * 0.62f);
            using var line = new SolidBrush(ink); g.FillRectangle(line, x, middle, nameWidth - 1, S(2));
        }
        if (both) Ui.DrawText(g, text!, second, new(x, Height / 2 + S(2), width, S(18)), ink);
        else if (compact && here && text is { Length: > 0 }) Ui.DrawText(g, text, second, new(x + nameWidth - 1 + S(8), 0, width - nameWidth - S(8) + 2, Height), ink);
    }

    // ---- Mouse and keyboard ------------------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var before = HotItem; base.OnMouseMove(e);
        if (HotItem == before) return;
        Cursor = HotItem >= 0 && HotItem != (int)current && ItemEnabled(HotItem) ? Cursors.Hand : Cursors.Default;
        if (HotItem < 0 || ShowsAllNames) { tip?.Hide(this); return; }
        tip ??= new ToolTip();
        tip.SetToolTip(this, ItemName(HotItem));
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) down = ItemAt(e.Location); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var index = down; down = -1;
        if (e.Button == MouseButtons.Left && index >= 0 && index == ItemAt(e.Location) && ItemEnabled(index)) Activate(index);
    }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Enter || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Modifiers != Keys.None) return;
        switch (e.KeyCode)
        {
            case Keys.Left: MoveFocus(FocusedItem - 1, -1); break;
            case Keys.Right: MoveFocus(FocusedItem + 1, 1); break;
            case Keys.Home: MoveFocus(0, 1); break;
            case Keys.End: MoveFocus(2, -1); break;
            case Keys.Enter or Keys.Space: if (ItemEnabled(FocusedItem)) Activate(FocusedItem); break;
            default: return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }
}
