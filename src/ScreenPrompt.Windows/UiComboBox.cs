using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ScreenPrompt;

/// <summary>Drop-down list, 44 pixels high. The chosen row is yellow with a check mark. With UiRole.Band it lies directly on the band.</summary>
public sealed class UiComboBox : ComboBox, IThemed
{
    private const int WmPaint = 0x000F, WmPrint = 0x0317, SetItemHeight = 0x0153;
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr first, IntPtr second);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
    Palette IThemed.Colors { get => Colors; set => Colors = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PreviewFocus { get; set; }

    public UiComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        Font = Ui.Body;
        SetHeights();
    }

    private bool OnBand => Ui.RoleOf(this) == UiRole.Band;

    // The closed field and the rows have separate heights in Windows; the native frame adds six pixels.
    private void SetHeights()
    {
        var closed = Ui.Scale(this, OnBand ? 40 : 44) - 6;
        if (ItemHeight != closed) ItemHeight = closed;
        if (IsHandleCreated) SendMessage(Handle, SetItemHeight, 0, Ui.Scale(this, 40));
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetHeights(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetHeights(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); SetHeights(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || (e.State & DrawItemState.ComboBoxEdit) != 0) return; // PaintClosed draws the field.
        var p = Colors; var g = e.Graphics;
        var chosen = e.Index == SelectedIndex;
        using (var fill = new SolidBrush(chosen ? p.Accent : (e.State & DrawItemState.Selected) != 0 ? p.Sunken : p.Surface)) g.FillRectangle(fill, e.Bounds);
        var ink = chosen ? p.AccentText : p.Foreground;
        var size = Ui.Scale(this, 18);
        if (chosen) UiIcons.Draw(g, UiIcon.Check, new(e.Bounds.Left + Ui.Scale(this, 10), e.Bounds.Top + (e.Bounds.Height - size) / 2f, size, size), ink);
        var left = Ui.Scale(this, 36);
        Ui.DrawText(g, GetItemText(Items[e.Index]) ?? "", Ui.FontFor(this, TextStep.Body16), new(e.Bounds.Left + left, e.Bounds.Top, e.Bounds.Width - left - 4, e.Bounds.Height), ink);
    }

    protected override void OnDropDown(EventArgs e)
    {
        // The rows also hold a check mark, so the list may need to be wider than the closed field.
        var font = Ui.FontFor(this, TextStep.Body16);
        var widest = Items.Cast<object>().Select(item => Ui.Measure(GetItemText(item) ?? "", font).Width).DefaultIfEmpty().Max();
        var limit = Screen.FromControl(this).WorkingArea.Width / 2;
        DropDownWidth = Math.Max(1, Math.Max(Width, Math.Min(widest + Ui.Scale(this, 64), limit)));
        base.OnDropDown(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (DropDownStyle != ComboBoxStyle.DropDownList) return;
        if (m.Msg == WmPaint) { using var g = CreateGraphics(); PaintBuffered(g); }
        else if (m.Msg == WmPrint && m.WParam != IntPtr.Zero) { using var g = Graphics.FromHdc(m.WParam); PaintClosed(g); }
    }

    private void PaintBuffered(Graphics target)
    {
        if (Width <= 0 || Height <= 0) return;
        using var buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle);
        PaintClosed(buffer.Graphics);
        buffer.Render(target);
    }

    private void PaintClosed(Graphics g)
    {
        var p = Colors;
        var outside = OnBand ? p.Band : Parent?.BackColor ?? BackColor;
        Ui.Fill(g, ClientRectangle, outside);
        var box = ClientRectangle;
        var focus = Focused || PreviewFocus;
        var ink = !Enabled ? p.Disabled : OnBand ? p.BandText : p.Foreground;
        var fill = !Enabled ? p.Sunken : OnBand ? p.Band : p.Surface;
        if (focus) box = Ui.FocusRing(g, this, p, box);
        Ui.DrawBox(g, box, Ui.Scale(this, 6), fill, !Enabled ? p.Border : OnBand ? p.BandText : p.ControlBorder, Ui.Scale(this, 1));
        int pad = Ui.Scale(this, 12), size = Ui.Scale(this, 18);
        UiIcons.Draw(g, UiIcon.ChevronDown, new(Width - pad - size, (Height - size) / 2f, size, size), !Enabled ? p.Disabled : OnBand ? p.BandText : p.Muted);
        var text = SelectedIndex < 0 ? "" : GetItemText(SelectedItem) ?? "";
        Ui.DrawText(g, text, Ui.FontFor(this, OnBand ? TextStep.Small14 : TextStep.Body16), new(pad, 0, Math.Max(1, Width - pad * 2 - size - Ui.Scale(this, 4)), Height), ink);
    }
}
