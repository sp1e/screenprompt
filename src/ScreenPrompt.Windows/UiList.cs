using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Row in a UiList or UiCheckList. The list draws the thumbnail but never disposes it.</summary>
public sealed record UiListRow(string Title, string? Detail = null, Image? Thumbnail = null, object? Tag = null)
{
    public override string ToString() => Detail is null ? Title : $"{Title}, {Detail}";
}

/// <summary>List with 40 pixel rows, or 70 pixels when Thumbnails is set. Other objects than UiListRow show their text.</summary>
public sealed class UiList : ListBox, IThemed
{
    private bool thumbnails;
    private readonly RowHover hover;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Thumbnails { get => thumbnails; set { thumbnails = value; SetHeight(); } }

    public UiList()
    {
        hover = new(this);
        DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; IntegralHeight = false; Font = Ui.Body;
        SetHeight();
    }
    internal int HotRow => hover.Row;
    protected override void WndProc(ref Message m) { base.WndProc(ref m); hover?.After(m.Msg); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); hover.Follow(e.Location); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover.Clear(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); hover.Clear(); }
    private void SetHeight() => ItemHeight = Ui.Scale(this, thumbnails ? 70 : 40);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetHeight(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetHeight(); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index >= 0) ListRowPainter.Paint(e, this, Colors, Items[e.Index], thumbnails, null, e.Index == hover.Row);
    }
}

/// <summary>The same rows with a check box first. Space or a click on the row toggles it, as in CheckedListBox.</summary>
public sealed class UiCheckList : CheckedListBox, IThemed
{
    private bool thumbnails, inRow;
    private readonly RowHover hover;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    /// <summary>The items stand beside each other as check box, title and picture, and scroll sideways when they do not fit.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool InRow { get => inRow; set { if (inRow == value) return; inRow = value; MultiColumn = value; if (IsHandleCreated) RecreateHandle(); SetColumns(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Thumbnails { get => thumbnails; set { thumbnails = value; if (IsHandleCreated) RecreateHandle(); } }

    public UiCheckList() { hover = new(this); BorderStyle = BorderStyle.None; IntegralHeight = false; CheckOnClick = true; Font = Ui.Body; }
    internal int HotRow => hover.Row;
    protected override void WndProc(ref Message m) { base.WndProc(ref m); hover?.After(m.Msg); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); hover.Follow(e.Location); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover.Clear(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); hover.Clear(); }

    // CheckedListBox derives the height from its font and ignores the setter.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override int ItemHeight { get => Ui.Scale(this, inRow ? 52 : thumbnails ? 70 : 40); set { } }
    /// <summary>Height for the row, with room for a scroll bar when the pictures need one.</summary>
    internal int RowHeight(int width) => ItemHeight + (Items.Count * SmallestColumn > width ? SystemInformation.HorizontalScrollBarHeight : 0);
    private int SmallestColumn => Ui.Scale(this, 178);
    // Three pictures share the width; more keep a readable size and scroll.
    private void SetColumns() { if (inRow && Width > 0) { var width = Math.Max(SmallestColumn, ClientSize.Width / Math.Max(3, Items.Count)); if (ColumnWidth != width) ColumnWidth = width; } }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); SetColumns(); Invalidate(); }
    internal void ItemsChanged() => SetColumns();
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); if (IsHandleCreated) RecreateHandle(); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index >= 0 && e.Index < Items.Count) ListRowPainter.Paint(e, this, Colors, Items[e.Index], thumbnails, GetItemChecked(e.Index), e.Index == hover.Row, inRow);
    }
}

/// <summary>Follows the pointer over the rows of a list and repaints only the row it leaves and the row it reaches.</summary>
internal sealed class RowHover(ListBox list)
{
    private const int VerticalScroll = 0x0115, HorizontalScroll = 0x0114, MouseWheel = 0x020A, KeyDown = 0x0100;
    private int row = -1;
    /// <summary>The row under the pointer, or -1. The lists are emptied and filled again while the pointer stands still, so the row may be gone.</summary>
    public int Row => row < list.Items.Count ? row : -1;

    /// <summary>The space below the last row has no row and gives -1.</summary>
    public void Follow(Point point) => Set(list.IndexFromPoint(point));
    public void Clear() => Set(-1);
    /// <summary>Scrolling puts another row under a pointer that stands still.</summary>
    public void After(int message)
    {
        if (row >= 0 && message is VerticalScroll or HorizontalScroll or MouseWheel or KeyDown) Follow(list.PointToClient(Control.MousePosition));
    }
    private void Set(int value)
    {
        if (row == value) return;
        var before = row; row = value;
        foreach (var index in new[] { before, value })
            if (index >= 0 && index < list.Items.Count) list.Invalidate(list.GetItemRectangle(index));
    }
}

internal static class ListRowPainter
{
    public static void Paint(DrawItemEventArgs e, ListBox list, Palette p, object item, bool thumbnails, bool? isChecked, bool hot, bool inRow = false)
    {
        var bounds = e.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, bounds);
        var g = buffer.Graphics;
        var selected = (e.State & DrawItemState.Selected) != 0;
        var fill = !list.Enabled ? inRow ? p.Surface : p.Sunken : selected ? hot ? p.AccentHover : p.Accent : hot ? p.Sunken : p.Surface;
        using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, bounds);
        // The frame around the list closes the last row, so a line there would be a second one.
        if (!inRow && e.Index < list.Items.Count - 1) using (var line = new Pen(p.Border)) g.DrawLine(line, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        var ink = !list.Enabled ? p.Disabled : selected ? p.AccentText : p.Foreground;
        var x = bounds.Left + Ui.Scale(list, 12); var right = bounds.Right - Ui.Scale(list, 12);
        if (isChecked is { } on)
        {
            var size = Ui.Scale(list, 22);
            UiCheckBox.PaintMark(g, list, p, new(x, bounds.Top + (bounds.Height - size) / 2, size, size), on, list.Enabled, selected);
            x += size + Ui.Scale(list, 12);
        }
        var row = item as UiListRow ?? new UiListRow(list.GetItemText(item) ?? "");
        if (inRow)
        {
            var title = Ui.FontFor(list, TextStep.Strong16);
            var picture = new Size(Ui.Scale(list, 72), Ui.Scale(list, 40));
            var words = Math.Min(Ui.Measure(row.Title, title).Width + 1, Math.Max(1, right - x - picture.Width));
            Ui.DrawText(g, row.Title, title, new(x, bounds.Top, words, bounds.Height), ink);
            PaintThumbnail(g, row.Thumbnail, new(new(x + words + Ui.Scale(list, 8), bounds.Top + (bounds.Height - picture.Height) / 2), picture), p);
            PaintFocus(g, e, list, p, selected);
            buffer.Render(e.Graphics);
            return;
        }
        if (thumbnails)
        {
            // Beside a check box the picture stands last, otherwise first.
            int width = Ui.Scale(list, 96), height = Ui.Scale(list, 54);
            var box = new Rectangle(isChecked is null ? x : right - width, bounds.Top + (bounds.Height - height) / 2, width, height);
            PaintThumbnail(g, row.Thumbnail, box, p);
            if (isChecked is null) x = box.Right + Ui.Scale(list, 12); else right = box.Left - Ui.Scale(list, 12);
        }
        PaintText(g, list, row, new(x, bounds.Top, Math.Max(1, right - x), bounds.Height), ink, selected ? ink : list.Enabled ? p.Muted : p.Disabled, selected || isChecked is not null, thumbnails && isChecked is not null);
        PaintFocus(g, e, list, p, selected);
        buffer.Render(e.Graphics);
    }

    private static void PaintFocus(Graphics g, DrawItemEventArgs e, Control list, Palette p, bool selected)
    {
        if ((e.State & DrawItemState.Focus) == 0 || (e.State & DrawItemState.NoFocusRect) != 0) return;
        using var ring = new Pen(selected ? p.AccentText : p.FocusOuter, Ui.Scale(list, 2));
        g.DrawRectangle(ring, e.Bounds.Left + 2, e.Bounds.Top + 2, e.Bounds.Width - 5, e.Bounds.Height - 6);
    }

    private static void PaintText(Graphics g, Control list, UiListRow row, Rectangle area, Color ink, Color second, bool strong, bool stacked)
    {
        var title = Ui.FontFor(list, strong ? TextStep.Strong16 : TextStep.Body16);
        if (row.Detail is null) { Ui.DrawText(g, row.Title, title, area, ink); return; }
        if (stacked)
        {
            var middle = area.Top + area.Height / 2;
            Ui.DrawText(g, row.Title, title, new(area.Left, middle - Ui.Scale(list, 23), area.Width, Ui.Scale(list, 24)), ink);
            Ui.DrawText(g, row.Detail, Ui.FontFor(list, TextStep.Small14), new(area.Left, middle, area.Width, Ui.Scale(list, 20)), second);
            return;
        }
        title = Ui.FontFor(list, TextStep.Strong16);
        var width = Math.Min(Ui.Measure(row.Title, title).Width, area.Width);
        Ui.DrawText(g, row.Title, title, area with { Width = width }, ink);
        var gap = Ui.Scale(list, 12);
        if (area.Width - width - gap > 0) Ui.DrawText(g, row.Detail, Ui.FontFor(list, TextStep.Body16), new(area.Left + width + gap, area.Top, area.Width - width - gap, area.Height), second);
    }

    private static void PaintThumbnail(Graphics g, Image? image, Rectangle box, Palette p)
    {
        using (var back = new SolidBrush(p.Stage)) g.FillRectangle(back, box);
        if (image is not null)
        {
            var scale = Math.Min((double)box.Width / image.Width, (double)box.Height / image.Height);
            int width = Math.Max(1, (int)(image.Width * scale)), height = Math.Max(1, (int)(image.Height * scale));
            // A picture in the box's own shape fills it. The pixel that rounding leaves over would show as a dark line.
            if (box.Width - width == 1) width = box.Width;
            if (box.Height - height == 1) height = box.Height;
            var state = g.Save();
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; // Otherwise the outermost rows mix with the box.
            g.DrawImage(image, box.Left + (box.Width - width) / 2, box.Top + (box.Height - height) / 2, width, height);
            g.Restore(state);
        }
        using var edge = new Pen(p.Border); g.DrawRectangle(edge, box.Left, box.Top, box.Width - 1, box.Height - 1);
    }
}
