using System.ComponentModel;
using System.Windows.Forms.Layout;

namespace ScreenPrompt;

/// <summary>Down places the controls below each other, Row beside each other and Equal beside each other in equal widths.</summary>
internal enum StackFlow { Down, Row, Equal }
internal enum StackOutline { None, Line, Control }

/// <summary>Places its controls with a fixed gap and lets texts wrap in the width there is. All measures are given at 100 % and follow
/// the monitor. Hide a control with Reveal, so that the others move up.</summary>
internal sealed class UiStack : Panel, IThemed
{
    private sealed record Slot(int Above, int Left, int Width, bool Fill, bool Push) { public bool Hidden { get; set; } }
    private readonly Dictionary<Control, Slot> slots = [];
    private readonly StackFlow flow;
    private readonly int gap;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Padding Edges { get; set; }
    /// <summary>Widest content. Zero uses the whole width.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MaximumContent { get; set; }
    /// <summary>Draws the stack as a rounded box.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public StackOutline Outline { get; set; }
    /// <summary>Dividing line along the top edge.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LineAbove { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }

    public UiStack(StackFlow flow = StackFlow.Down, int gap = 0)
    {
        this.flow = flow; this.gap = gap;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true; Margin = Padding.Empty;
    }

    public static UiStack Row(int gap, params Control[] controls)
    {
        var row = new UiStack(StackFlow.Row, gap);
        foreach (var control in controls) row.Add(control);
        return row;
    }
    public static Control Line() => Ui.Role(new Panel { Height = 1 }, UiRole.Frame);

    /// <summary>In a column everything except buttons and lists takes the full width. Push moves a control in a row to the right edge.</summary>
    public UiStack Add(Control control, int above = 0, int left = 0, int width = 0, bool? fill = null, bool push = false)
    {
        // Remembered here, since a narrow window shrinks the list and it would not grow back.
        if (control is ComboBox && width == 0 && fill != true) width = control.Width;
        slots[control] = new(above, left, width, fill ?? (flow == StackFlow.Down && width == 0 && control is not (UiButton or ComboBox)), push);
        Controls.Add(control);
        return this;
    }

    public void Reveal(Control control, bool visible)
    {
        if (slots[control].Hidden == !visible) return;
        slots[control].Hidden = !visible; control.Visible = visible;
        PerformLayout(); Parent?.PerformLayout(this, nameof(PreferredSize));
    }
    public bool IsRevealed(Control control) => !slots[control].Hidden;

    private int S(int value) => Ui.Scale(this, value);
    private IEnumerable<(Control Control, Slot Slot)> Shown => Controls.Cast<Control>().Where(c => slots.TryGetValue(c, out var slot) && !slot.Hidden).Select(c => (c, slots[c]));

    // A label draws its text a little inside its edge. The label is moved out as far, so that texts and boxes share one left edge.
    private static int Inset(Control control) => control is Label { Padding.All: 0 } label ? (int)Math.Ceiling(label.Font.Height / 6f) : 0;

    /// <summary>Size without the inset, which the caller adds when the control is placed.</summary>
    private Size Natural(Control control, Slot slot, int room)
    {
        if (Inset(control) is var inset && inset > 0)
        {
            var text = control.GetPreferredSize(new(slot.Width > 0 ? S(slot.Width) + inset : room > 0 ? room + inset : 0, 0));
            return new(slot.Width > 0 ? S(slot.Width) : text.Width - inset, text.Height);
        }
        if (control is ComboBox) return new(slot.Width > 0 ? S(slot.Width) : control.Width, control.Height);
        if (control.GetType() == typeof(Panel) || control is UiProgress) return control.Size;
        var size = control.GetPreferredSize(new(slot.Width > 0 ? S(slot.Width) : room, 0));
        return slot.Width > 0 ? size with { Width = S(slot.Width) } : size;
    }

    /// <summary>Returns every control's place in the given width and the size of the whole.</summary>
    private (List<(Control Control, Rectangle Bounds)> Places, Size Size) Plan(int width)
    {
        int left = S(Edges.Left), top = S(Edges.Top), space = S(gap);
        var bounded = width > 0;
        var room = bounded ? Math.Max(1, width - left - S(Edges.Right)) : 0;
        if (bounded && MaximumContent > 0) room = Math.Min(room, S(MaximumContent));
        var places = new List<(Control, Rectangle)>();
        var shown = Shown.ToArray();
        int bottom = top, right = left;
        if (flow == StackFlow.Down)
        {
            foreach (var (control, slot) in shown)
            {
                var y = (bottom == top ? bottom : bottom + space) + S(slot.Above);
                var available = bounded ? Math.Max(1, room - S(slot.Left)) : 0;
                var size = Natural(control, slot, available);
                if (bounded) size.Width = slot.Fill ? available : Math.Min(size.Width, available);
                places.Add((control, new(left + S(slot.Left), y, size.Width, size.Height)));
                bottom = y + size.Height; right = Math.Max(right, left + S(slot.Left) + size.Width);
            }
            return (places, new(right + S(Edges.Right), bottom + S(Edges.Bottom)));
        }
        var sizes = shown.Select(item => Natural(item.Control, item.Slot, 0)).ToArray();
        var gaps = space * Math.Max(0, shown.Length - 1) + shown.Sum(item => S(item.Slot.Left));
        var rest = bounded ? room - gaps - sizes.Where((_, i) => !shown[i].Slot.Fill).Sum(size => size.Width) : 0;
        for (var i = 0; bounded && i < shown.Length; i++)
        {
            if (flow == StackFlow.Equal) sizes[i].Width = (room - gaps) * (i + 1) / shown.Length - (room - gaps) * i / shown.Length;
            else if (shown[i].Slot.Fill) sizes[i].Width = Math.Max(1, rest);
            else continue;
            sizes[i].Height = Natural(shown[i].Control, shown[i].Slot, sizes[i].Width).Height;
        }
        var height = sizes.Select(size => size.Height).DefaultIfEmpty().Max();
        var x = left;
        for (var i = 0; i < shown.Length; i++)
        {
            x += S(shown[i].Slot.Left) + (i > 0 ? space : 0);
            if (shown[i].Slot.Push && bounded && !shown.Any(item => item.Slot.Fill)) x += Math.Max(0, rest);
            places.Add((shown[i].Control, new(x, top + (height - sizes[i].Height) / 2, sizes[i].Width, sizes[i].Height)));
            x += sizes[i].Width;
        }
        return (places, new(x + S(Edges.Right), top + height + S(Edges.Bottom)));
    }

    public override Size GetPreferredSize(Size proposedSize) => Plan(proposedSize.Width is > 1 and < short.MaxValue ? proposedSize.Width : 0).Size;

    private void Arrange()
    {
        foreach (var (control, place) in Plan(ClientSize.Width).Places)
        {
            var inset = Inset(control);
            var bounds = new Rectangle(place.X - inset, place.Y, place.Width + inset, place.Height);
            if (control.Bounds != bounds) control.Bounds = bounds;
        }
    }

    public override LayoutEngine LayoutEngine => Engine.Shared;
    private sealed class Engine : LayoutEngine
    {
        public static readonly Engine Shared = new();
        public override bool Layout(object container, LayoutEventArgs args) { ((UiStack)container).Arrange(); return true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (LineAbove) Ui.Fill(e.Graphics, new(0, 0, Width, 1), Colors.Border);
        if (Outline == StackOutline.None) return;
        Ui.Fill(e.Graphics, ClientRectangle, Parent?.BackColor ?? BackColor);
        Ui.DrawBox(e.Graphics, ClientRectangle, S(6), BackColor, Outline == StackOutline.Line ? Colors.Border : Colors.ControlBorder, Math.Max(1, S(1)));
    }
}

/// <summary>Scrolls one stack when the window is lower than its content.</summary>
internal sealed class UiScroll : Panel
{
    private readonly UiStack content;
    private bool arranging;

    public UiScroll(UiStack content)
    {
        this.content = content;
        content.AutoSize = false;
        Dock = DockStyle.Fill; AutoScroll = true; Controls.Add(content);
    }

    /// <summary>Height that shows everything in the given width.</summary>
    public int HeightFor(int width) => content.GetPreferredSize(new(width, 0)).Height;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (arranging) return;
        arranging = true;
        try
        {
            // The bar's width is reserved before the content is placed. Otherwise the content is wider than the view and gets a second bar.
            var height = HeightFor(Width);
            var width = height <= Height ? Width : Width - SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
            if (width != Width) height = HeightFor(width);
            AutoScrollMinSize = new(0, height);
            content.SetBounds(0, AutoScrollPosition.Y, width, height);
            base.OnLayout(levent);
        }
        finally { arranging = false; }
    }
}
