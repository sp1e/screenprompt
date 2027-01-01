using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Tabs switch between panels, Segments is one of few alternatives in a shared frame, Tools is a row of tools with one active.</summary>
public enum StripStyle { Tabs, Segments, Tools }
public sealed record StripItem(string Text, UiIcon Icon = UiIcon.None, int? Count = null, bool Enabled = true)
{
    /// <summary>Shortcut, drawn as a key symbol after the text.</summary>
    public string? Hint { get; init; }
}

/// <summary>One choice out of several, in one row. Arrow keys change the choice, as in Windows' own tabs.
/// A row of tools without room drops its key symbols first and then its names, which are shown as tooltips instead.
/// A Compact row of tools shows only icons from the start.</summary>
public sealed class UiStrip : UiItemControl
{
    private readonly List<StripItem> items = [];
    private int selected;
    private ToolTip? tip;

    public event EventHandler? SelectedIndexChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public StripStyle Style { get; }
    /// <summary>Tools as icons only, 36 pixels each. The names and keys are tooltips and accessible names.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact { get; init; }

    public UiStrip(StripStyle style, params StripItem[] choices)
    {
        Style = style; items.AddRange(choices);
        Size = GetPreferredSize(Size.Empty);
    }

    public IReadOnlyList<StripItem> Items => items;
    /// <summary>Replaces one item, for example when its count changes.</summary>
    public void SetItem(int index, StripItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        items[index] = item;
        if (AutoSize) Parent?.PerformLayout(this, nameof(PreferredSize));
        Invalidate();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value < 0 || value >= items.Count || value == selected) return;
            selected = value; FocusedItem = value; Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.Selection, value);
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal override int ItemCount => items.Count;
    internal override string ItemName(int index) => items[index] is var item && item.Count is { } count ? $"{item.Text}, {count}" : item.Hint is { } hint ? $"{item.Text}, tangent {hint}" : item.Text;
    internal override AccessibleRole ItemRole => Style == StripStyle.Tabs ? AccessibleRole.PageTab : AccessibleRole.RadioButton;
    protected override AccessibleRole ContainerRole => Style == StripStyle.Tabs ? AccessibleRole.PageTabList : AccessibleRole.Grouping;
    internal override AccessibleStates ItemState(int index) => AccessibleStates.Focusable | AccessibleStates.Selectable
        | (index != selected ? 0 : Style == StripStyle.Tabs ? AccessibleStates.Selected : AccessibleStates.Selected | AccessibleStates.Checked);
    internal override bool ItemEnabled(int index) => Enabled && items[index].Enabled;
    internal override void Activate(int index) => SelectedIndex = index;

    private int RowHeight => Ui.Scale(this, Compact ? 36 : Style == StripStyle.Tabs ? 46 : 44);
    private int ItemPadding => Ui.Scale(this, Compact ? 8 : Style == StripStyle.Tools ? 14 : 16);
    private int BadgeWidth(StripItem item) => item.Count is { } count ? Math.Max(Ui.Scale(this, 20), Ui.Measure(count.ToString(), Ui.FontFor(this, TextStep.Strong13)).Width + Ui.Scale(this, 12)) + Ui.Scale(this, 9) : 0;
    private int IconWidth(StripItem item) => item.Icon == UiIcon.None ? 0 : Ui.Scale(this, 20 + 9);
    private int HintWidth(StripItem item) => item.Hint is { } hint ? KeyCap.Measure(this, hint).Width + Ui.Scale(this, 10) : 0;
    // Bold width for every item, so that nothing moves when the choice changes.
    private int TextWidth(StripItem item) => Ui.Measure(item.Text, Ui.FontFor(this, TextStep.Heading16)).Width + 1;
    private int NaturalWidth(StripItem item) => ItemPadding * 2 + IconWidth(item) + TextWidth(item) + BadgeWidth(item) + HintWidth(item);

    private enum Room { Full, NoHints, IconsOnly }
    private Room Fit => Compact ? Room.IconsOnly : Style != StripStyle.Tools || items.Sum(NaturalWidth) <= Width ? Room.Full
        : items.Sum(item => NaturalWidth(item) - HintWidth(item)) <= Width || items.Any(item => item.Icon == UiIcon.None) ? Room.NoHints : Room.IconsOnly;
    private int ItemWidth(StripItem item, Room fit) => fit switch { Room.Full => NaturalWidth(item), Room.NoHints => NaturalWidth(item) - HintWidth(item), _ => ItemPadding * 2 + Ui.Scale(this, 20) };
    /// <summary>False when the tools show only their icons.</summary>
    internal bool ShowsNames => Fit != Room.IconsOnly;
    /// <summary>Width when every tool shows only its icon.</summary>
    internal int NarrowWidth => items.Sum(item => ItemWidth(item, Room.IconsOnly));
    /// <summary>Width of the items as they are drawn now.</summary>
    internal int UsedWidth => items.Sum(item => ItemWidth(item, Fit));

    public override Size GetPreferredSize(Size proposedSize) => new(Compact ? NarrowWidth : items.Sum(NaturalWidth), RowHeight);

    internal override Rectangle ItemBounds(int index)
    {
        if (Style == StripStyle.Segments)
        {
            // Equal parts, except that a longer text gets the room it needs from the others.
            var share = Width / items.Count;
            var wide = items.Where(item => NaturalWidth(item) > share).ToArray();
            var rest = wide.Length == 0 || wide.Length == items.Count || items.Sum(NaturalWidth) > Width ? -1 : (Width - wide.Sum(NaturalWidth)) / (items.Count - wide.Length);
            int Edge(int count) => count == items.Count ? Width : rest < 0 ? Width * count / items.Count : items.Take(count).Sum(item => NaturalWidth(item) > share ? NaturalWidth(item) : rest);
            return new(Edge(index), 0, Edge(index + 1) - Edge(index), Height);
        }
        var fit = Fit; var x = 0;
        for (var i = 0; i < index; i++) x += ItemWidth(items[i], fit);
        return new(x, 0, ItemWidth(items[index], fit), Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors; var g = e.Graphics;
        Ui.Fill(g, ClientRectangle, BackColor);
        if (Style == StripStyle.Segments) Ui.DrawBox(g, ClientRectangle, Ui.Scale(this, 6), p.Surface, p.ControlBorder, Ui.Scale(this, 1));
        if (Style == StripStyle.Tabs) using (var line = new Pen(p.Border)) g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        for (var i = 0; i < items.Count; i++) PaintItem(g, p, i);
    }

    private void PaintItem(Graphics g, Palette p, int index)
    {
        var item = items[index]; var box = ItemBounds(index);
        bool chosen = index == selected, over = index == HotItem && ItemEnabled(index), tab = Style == StripStyle.Tabs;
        var fill = chosen ? tab ? p.Surface : p.Accent : over ? p.Sunken : Color.Empty;
        if (Style == StripStyle.Segments)
        {
            box.Inflate(-Ui.Scale(this, 1), -Ui.Scale(this, 1));
            if (index > 0) using (var line = new Pen(p.Border)) g.DrawLine(line, box.Left - 1, box.Top, box.Left - 1, box.Bottom - 1);
        }
        else if (tab) box.Height -= 1;
        var face = box;
        if (index == FocusedItem && ShowsFocus) { face = Ui.FocusRing(g, this, p, box); if (fill.IsEmpty) fill = tab ? BackColor : p.Surface; }
        if (!fill.IsEmpty) Ui.FillRounded(g, face, tab ? 0 : Ui.Scale(this, Style == StripStyle.Tools ? 6 : 5), fill);
        if (chosen && tab) using (var mark = new SolidBrush(p.Accent)) g.FillRectangle(mark, face.Left, box.Bottom - Ui.Scale(this, 4) + 1, face.Width, Ui.Scale(this, 4));
        var ink = !ItemEnabled(index) ? p.Disabled : chosen ? tab ? p.Foreground : p.AccentText : tab ? p.Muted : p.Foreground;
        PaintContent(g, p, item, box, ink, chosen);
    }

    private void PaintContent(Graphics g, Palette p, StripItem item, Rectangle box, Color ink, bool chosen)
    {
        var font = Ui.FontFor(this, chosen ? TextStep.Heading16 : TextStep.Strong16);
        var content = IconWidth(item) + TextWidth(item) + BadgeWidth(item);
        var x = Style == StripStyle.Segments ? box.Left + Math.Max(4, (box.Width - content) / 2) : box.Left + ItemPadding;
        var size = Ui.Scale(this, 20);
        if (item.Icon != UiIcon.None) UiIcons.Draw(g, item.Icon, new(x, box.Top + (box.Height - size) / 2f, size, size), ink);
        x += IconWidth(item);
        var fit = Fit;
        if (fit == Room.IconsOnly) return;
        Ui.DrawText(g, item.Text, font, new(x, box.Top, Math.Max(1, Math.Min(TextWidth(item), box.Right - x)), box.Height), ink);
        if (item.Hint is { } hint && fit == Room.Full)
        {
            var key = KeyCap.Measure(this, hint);
            KeyCap.Draw(g, this, hint, new(box.Right - ItemPadding - key.Width, box.Top + (box.Height - key.Height) / 2, key.Width, key.Height), ink);
        }
        if (item.Count is null) return;
        x += TextWidth(item) + Ui.Scale(this, 9);
        var badge = new Rectangle(x, box.Top + (box.Height - Ui.Scale(this, 20)) / 2, BadgeWidth(item) - Ui.Scale(this, 9), Ui.Scale(this, 20));
        Ui.FillRounded(g, badge, badge.Height / 2, p.Sunken);
        Ui.DrawText(g, item.Count.Value.ToString(), Ui.FontFor(this, TextStep.Strong13), badge, p.Foreground, HorizontalAlignment.Center);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var before = HotItem; base.OnMouseMove(e);
        if (HotItem == before) return;
        if (HotItem < 0 || ShowsNames) { tip?.SetToolTip(this, null); return; }
        (tip ??= new PromptToolTip()).SetToolTip(this, items[HotItem].Hint is { } hint ? $"{items[HotItem].Text} ({hint})" : items[HotItem].Text);
    }
    protected override void Dispose(bool disposing) { if (disposing) tip?.Dispose(); base.Dispose(disposing); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (ItemAt(e.Location) is var index && index >= 0 && ItemEnabled(index)) SelectedIndex = index;
    }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Modifiers != Keys.None) return;
        var (from, step) = e.KeyCode switch { Keys.Left => (selected - 1, -1), Keys.Right => (selected + 1, 1), Keys.Home => (0, 1), Keys.End => (items.Count - 1, -1), _ => (-1, 0) };
        if (step == 0) return;
        e.Handled = true;
        for (var i = from; i >= 0 && i < items.Count; i += step) if (ItemEnabled(i)) { SelectedIndex = i; return; }
    }
}
