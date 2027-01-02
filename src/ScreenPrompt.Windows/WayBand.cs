using System.ComponentModel;
using System.Text.RegularExpressions;

namespace ScreenPrompt;

public enum WayStop { Record, Review, HandOver }
public enum WayState { Passed, Here, Remaining }
public sealed class WayStopEventArgs(WayStop stop) : EventArgs { public WayStop Stop { get; } = stop; }

/// <summary>The band with the three stops on the way: Spela in, Granska and Lämna över. 44 pixels high when Compact or Quiet, otherwise 64.
/// The band never moves by itself: StopSelected asks the owner, who sets Current when the window has changed.
/// A change of state is drawn as a short transition, see WayBand.Paint.cs. Everything else reads the new state at once.</summary>
public sealed partial class WayBand : UiItemControl
{
    private static readonly string[] Names = ["Spela in", "Granska", "Lämna över"];
    private readonly string?[] status = new string?[3];
    private readonly bool[] enabled = [true, true, true];
    private readonly bool?[] passed = new bool?[3];
    private WayStop current;
    private bool compact, quiet, recording;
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
    /// <summary>The low band in the review windows and the image editor: Palette.Quiet, and the same arrival as the high band.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Quiet { get => quiet; init { quiet = value; Compact = value; } }
    /// <summary>Distance from the window's edge to the way in a compact band, the same as for the content below.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Inset { get; init; } = 12;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WayStop Current
    {
        get => current;
        set
        {
            if (current == value) return;
            BeginMove(); current = value; FocusedItem = (int)value; Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.Selection, (int)value);
        }
    }
    /// <summary>Red node at the current stop while a recording runs.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Recording { get => recording; set { if (recording == value) return; BeginMove(); recording = value; Invalidate(); } }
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
    public void SetStatus(WayStop stop, string? text)
    {
        if (status[(int)stop] == text) return;
        BeginWord(stop); status[(int)stop] = text; Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.NameChange, (int)stop);
    }
    public string? StatusOf(WayStop stop) => status[(int)stop];
    /// <summary>A disabled stop is dimmed and cannot be chosen, for example while a job runs.</summary>
    public void SetStopEnabled(WayStop stop, bool value) { if (enabled[(int)stop] == value) return; enabled[(int)stop] = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, (int)stop); }
    public bool IsStopEnabled(WayStop stop) => Enabled && enabled[(int)stop];
    /// <summary>Overrides the state that follows from the order, for example when the user has gone back. Null follows the order again.</summary>
    public void SetPassed(WayStop stop, bool? value) { if (passed[(int)stop] == value) return; BeginMove(); passed[(int)stop] = value; Invalidate(); }
    public WayState StateOf(WayStop stop) => StateOf((int)stop, (int)current);
    private WayState StateOf(int index, int here) => index == here ? WayState.Here : passed[index] ?? index < here ? WayState.Passed : WayState.Remaining;

    private void TrailingResized(object? sender, EventArgs e) => PerformLayout();
    private static void UseBandColors(Control control)
    {
        Ui.Role(control, UiRole.Band);
        if (control is Label label) label.Font = Ui.Small; // Lighter than the stops, so that it does not read as a fourth one.
        foreach (Control child in control.Controls) UseBandColors(child);
    }
    private void SetHeight() => Height = Ui.Scale(this, compact ? 44 : 64);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetHeight(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetHeight(); }
    protected override void Dispose(bool disposing) { if (disposing) { tip?.Dispose(); motion?.Dispose(); } base.Dispose(disposing); }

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
    private Font NameFont(bool here) => Ui.FontFor(this, compact ? here ? TextStep.StopHere14 : TextStep.Stop14 : here ? TextStep.Stop18 : TextStep.Stop16);
    private Font StatusFont(bool here) => Ui.FontFor(this, compact ? TextStep.Small14 : here ? TextStep.Strong13 : TextStep.Small13);
    private int Node => S(compact ? 14 : 24);
    private int NodeGap => S(compact ? 7 : 12);
    private int LineMargin => S(compact ? 8 : 14);

    private readonly record struct Place(Rectangle Block, bool Named, bool WithStatus);

    private int TextWidth(int index, bool withStatus, bool here)
    {
        var name = Ui.Measure(Names[index], NameFont(here)).Width;
        if (status[index] is not { Length: > 0 } text || !withStatus || compact && !here) return name + 1;
        var second = WordWidth(text, StatusFont(here), recording && here);
        return (compact ? name + S(8) + second : Math.Max(name, second)) + 1;
    }
    /// <summary>The clock of a recording gives each digit the room of the widest one, so that the text and the line after it stand still while it counts.</summary>
    private static int WordWidth(string text, Font font, bool clock) => clock ? Pieces(text, font).Sum(piece => piece.Width) : Ui.Measure(text, font).Width;
    private static IEnumerable<(string Text, int Width, bool Digit)> Pieces(string text, Font font)
    {
        var digit = Ui.Measure(UiFonts.WidestDigit(font).ToString(), font).Width;
        foreach (Match piece in DigitOrText().Matches(text)) yield return char.IsAsciiDigit(piece.Value[0]) ? (piece.Value, digit, true) : (piece.Value, Ui.Measure(piece.Value, font).Width, false);
    }
    [GeneratedRegex("[0-9]|[^0-9]+")] private static partial Regex DigitOrText();
    private int ContentWidth(int index, int here, bool named, bool withStatus = true)
    {
        var width = Node + (named ? NodeGap + TextWidth(index, withStatus, index == here) : 0);
        if (index == here) return width + S(compact ? 26 : 44);
        return Math.Max(width + S(compact ? 0 : 8), named ? 0 : S(28));
    }

    /// <summary>The first stop keeps its own width, the other two share the rest with their lines. Without room the names of the other stops give way first, then the status words.</summary>
    private Place[] Places() => Places((int)current);
    private Place[] Places(int here)
    {
        // The block of the first stop stands against the edge, so its node has the same place before and after.
        var left = here == 0 ? 0 : S(compact ? Inset : 16);
        var right = trailing is not null ? trailing.PreferredSize.Width + S(compact ? Inset + 12 : 52) : here == 2 && !quiet ? 0 : S(compact ? Inset : 16);
        var minimum = LineMargin * 2 + S(compact ? 8 : 14);
        var room = Math.Max(0, Width - left - right);
        var named = Enumerable.Range(0, 3).Sum(i => ContentWidth(i, here, true)) + minimum * 2 <= room;
        var widths = Enumerable.Range(0, 3).Select(i => ContentWidth(i, here, named || i == here)).ToArray();
        var words = widths.Sum() + minimum * 2 <= room;
        if (!words) widths[here] = ContentWidth(here, here, true, false);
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
        trailing.Location = new(Width - S(compact ? Inset : 20) - size.Width, (Height - size.Height) / 2);
    }

    // ---- Mouse and keyboard ------------------------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var before = HotItem; base.OnMouseMove(e);
        if (HotItem == before) return;
        Cursor = HotItem >= 0 && HotItem != (int)current && ItemEnabled(HotItem) ? Cursors.Hand : Cursors.Default;
        // A quiet band writes the status word of the current stop only, so the others answer the pointer with theirs.
        var silent = HotItem >= 0 && quiet && HotItem != (int)current && status[HotItem] is { Length: > 0 };
        if (HotItem < 0 || ShowsAllNames && !silent) { tip?.Hide(this); return; }
        tip ??= new ToolTip();
        tip.SetToolTip(this, ItemName(HotItem));
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = ItemAt(e.Location); Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var index = down; down = -1; Invalidate();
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
