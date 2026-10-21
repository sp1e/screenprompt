using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ScreenPrompt;

/// <summary>Semantic role of a control. Colors follow the role, so both themes swap the whole pair.</summary>
public enum UiRole { Default, Muted, Heading, Title, Surface, Sunken, Stage, Danger, Frame }
public enum ButtonRole { Secondary, Primary, Quiet }

// Same tokens as DESIGN.md (web): neutral work surfaces, one blue action color, a stage that stays dark.
public readonly record struct Palette(bool Dark, Color Background, Color Surface, Color Sunken, Color Foreground, Color Muted,
    Color Border, Color Accent, Color AccentText, Color Danger, Color Stage, Color StageText)
{
    private static readonly Palette LightPalette = new(false, Hex(0xf3f4f6), Hex(0xffffff), Hex(0xe9ecf0), Hex(0x20252e), Hex(0x586170),
        Hex(0xcbd1da), Hex(0x235bcc), Hex(0xffffff), Hex(0xaf263b), Hex(0x171c25), Hex(0xedf0f7));
    private static readonly Palette DarkPalette = new(true, Hex(0x171a20), Hex(0x20242d), Hex(0x292f3b), Hex(0xedf0f7), Hex(0xb1bacb),
        Hex(0x424b5b), Hex(0xa5bfff), Hex(0x102658), Hex(0xffacb9), Hex(0x101319), Hex(0xedf0f7));

    public static bool IsDark(ThemeChoice choice)
    {
        if (choice != ThemeChoice.System) return choice == ThemeChoice.Dark;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    public static Palette For(ThemeChoice choice) => IsDark(choice) ? DarkPalette : LightPalette;

    public static Color Mix(Color from, Color to, double amount) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * amount), (int)Math.Round(from.G + (to.G - from.G) * amount), (int)Math.Round(from.B + (to.B - from.B) * amount));

    private static Color Hex(int value) => Color.FromArgb(255, (value >> 16) & 255, (value >> 8) & 255, value & 255);

    public static void Apply(Control control, ThemeChoice choice)
    {
        var p = For(choice);
        if (control is Form form)
        {
            int dark = p.Dark ? 1 : 0;
            Native.DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
            // Windows 11 caption colors; older builds ignore the attributes.
            int caption = ColorRef(p.Background), text = ColorRef(p.Foreground);
            Native.DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            Native.DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));
        }
        ApplyControl(control, p, BackgroundFor(control, p, p.Background));
    }

    private static int ColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    private static Color BackgroundFor(Control control, Palette p, Color inherited) => Ui.RoleOf(control) switch
    {
        UiRole.Surface => p.Surface,
        UiRole.Sunken => p.Sunken,
        UiRole.Stage => p.Stage,
        UiRole.Frame => p.Border,
        _ => inherited,
    };

    private static void ApplyControl(Control control, Palette p, Color background)
    {
        var role = Ui.RoleOf(control);
        control.ForeColor = role switch
        {
            UiRole.Muted => p.Muted,
            UiRole.Danger => p.Danger,
            UiRole.Stage => p.StageText,
            _ => p.Foreground,
        };
        switch (control)
        {
            case UiSlider slider:
                slider.Colors = p;
                slider.BackColor = background;
                slider.Invalidate();
                break;
            case UiButton button:
                button.Colors = p;
                button.BackColor = background;
                button.Invalidate();
                break;
            case TextBoxBase text:
                text.BackColor = text.ReadOnly || role == UiRole.Sunken ? p.Sunken : p.Surface;
                break;
            case ComboBox combo:
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = p.Surface;
                if (combo is UiComboBox themed) { themed.Colors = p; themed.Invalidate(); }
                break;
            case UpDownBase upDown:
                upDown.BackColor = p.Surface;
                Ui.ThemeSpinner(upDown, p);
                break;
            case ListBox:
                control.BackColor = p.Surface;
                break;
            case CheckBox { Appearance: Appearance.Button } toggle:
                toggle.FlatStyle = FlatStyle.Flat;
                toggle.BackColor = p.Surface;
                toggle.FlatAppearance.BorderColor = p.Border;
                toggle.FlatAppearance.CheckedBackColor = Mix(p.Accent, p.Surface, 0.72);
                toggle.FlatAppearance.MouseOverBackColor = p.Sunken;
                break;
            case CheckBox or RadioButton:
                // Flat boxes take the theme colors; the system box stays white in dark mode.
                ((ButtonBase)control).FlatStyle = FlatStyle.Flat;
                ((ButtonBase)control).FlatAppearance.BorderColor = p.Muted;
                control.BackColor = background;
                break;
            case Button button:
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = p.Surface;
                button.FlatAppearance.BorderColor = p.Border;
                button.FlatAppearance.MouseOverBackColor = p.Sunken;
                break;
            case ToolStrip strip:
                strip.BackColor = background;
                strip.Renderer = new ThemeRenderer(p, background);
                foreach (ToolStripItem item in strip.Items)
                {
                    item.ForeColor = p.Foreground;
                    item.BackColor = background;
                    // Hosted controls are themed through the regular control walk.
                    if (item is ToolStripControlHost host) ApplyControl(host.Control, p, background);
                }
                break;
            default:
                control.BackColor = background;
                break;
        }
        Ui.ThemeNative(control, p.Dark);
        foreach (Control child in control.Controls) ApplyControl(child, p, BackgroundFor(child, p, background));
    }

    private sealed class ThemeRenderer(Palette p, Color background) : ToolStripProfessionalRenderer(new ThemeColorTable(p, background))
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(p.Border);
            if (e.ToolStrip is ToolStripDropDown) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            else e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item is not ToolStripButton button) { base.OnRenderButtonBackground(e); return; }
            Color? fill = button.Checked ? Mix(p.Accent, background, p.Dark ? 0.78 : 0.86)
                : button.Pressed ? p.Border : button.Selected ? p.Sunken : null;
            if (fill is null) return;
            var bounds = new Rectangle(1, 2, e.Item.Width - 3, e.Item.Height - 5);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(bounds, Ui.Scale(e.ToolStrip!, 5));
            using var brush = new SolidBrush(fill.Value);
            g.FillPath(brush, path);
            if (button.Checked) { using var pen = new Pen(p.Accent); g.DrawPath(pen, path); }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? p.Foreground : Mix(p.Foreground, background, 0.54);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(p.Border);
            if (e.Vertical) { var x = e.Item.Width / 2; e.Graphics.DrawLine(pen, x, 5, x, e.Item.Height - 5); }
            else { var y = e.Item.Height / 2; e.Graphics.DrawLine(pen, 4, y, e.Item.Width - 4, y); }
        }
    }

    private sealed class ThemeColorTable(Palette p, Color background) : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => background;
        public override Color ToolStripGradientMiddle => background;
        public override Color ToolStripGradientEnd => background;
        public override Color ToolStripDropDownBackground => p.Surface;
        public override Color MenuBorder => p.Border;
        public override Color MenuItemBorder => p.Sunken;
        public override Color MenuItemSelected => p.Sunken;
        public override Color MenuItemSelectedGradientBegin => p.Sunken;
        public override Color MenuItemSelectedGradientEnd => p.Sunken;
        public override Color MenuItemPressedGradientBegin => p.Sunken;
        public override Color MenuItemPressedGradientEnd => p.Sunken;
        public override Color CheckBackground => p.Sunken;
        public override Color CheckSelectedBackground => p.Border;
        public override Color CheckPressedBackground => p.Border;
        public override Color SeparatorDark => p.Border;
        public override Color SeparatorLight => p.Surface;
        public override Color ImageMarginGradientBegin => p.Surface;
        public override Color ImageMarginGradientMiddle => p.Surface;
        public override Color ImageMarginGradientEnd => p.Surface;
        public override Color ButtonSelectedBorder => p.Border;
        public override Color StatusStripGradientBegin => background;
        public override Color StatusStripGradientEnd => background;
    }
}

public static class Ui
{
    private static readonly ConditionalWeakTable<Control, StrongBox<UiRole>> roles = new();
    private static readonly ConditionalWeakTable<Control, StrongBox<bool>> nativeDark = new();

    // Shared for the app lifetime: no per-window font handles to leak.
    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Strong = new("Segoe UI Semibold", 10f);
    public static readonly Font Heading = new("Segoe UI Semibold", 11f);
    public static readonly Font Title = new("Segoe UI Semibold", 17f);

    public static T Role<T>(T control, UiRole role) where T : Control
    {
        roles.AddOrUpdate(control, new(role));
        if (role is UiRole.Heading) control.Font = Heading;
        else if (role is UiRole.Title) control.Font = Title;
        return control;
    }
    public static UiRole RoleOf(Control control) => roles.TryGetValue(control, out var box) ? box.Value : UiRole.Default;

    public static Label Text(string text, UiRole role = UiRole.Default, int maxWidth = 0, Padding? margin = null) => Role(new Label
    {
        Text = text, AutoSize = true, MaximumSize = new(maxWidth, 0), UseMnemonic = false,
        Margin = margin ?? new Padding(0, 0, 0, 6),
    }, role);

    public static UiButton Button(string text, Action action, ButtonRole role = ButtonRole.Secondary, string? hint = null)
    {
        var button = new UiButton { Text = text, Role = role, Hint = hint, AccessibleName = text };
        if (hint is not null) button.AccessibleDescription = "Kortkommando " + hint;
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>One-pixel themed border around a borderless field, with inner padding.</summary>
    public static Panel Framed(Control inner, int padding = 6, UiRole fill = UiRole.Surface)
    {
        var frame = Role(new Panel { Padding = new(1), Dock = DockStyle.Fill, Margin = new(0, 2, 0, 6) }, UiRole.Frame);
        var body = Role(new Panel { Dock = DockStyle.Fill, Padding = new(padding) }, fill);
        inner.Dock = DockStyle.Fill;
        switch (inner)
        {
            case TextBoxBase text: text.BorderStyle = BorderStyle.None; break;
            case ListBox list: list.BorderStyle = BorderStyle.None; break;
        }
        body.Controls.Add(inner);
        frame.Controls.Add(body);
        return frame;
    }

    public static int Scale(Control control, int value) => (int)Math.Round(value * control.DeviceDpi / 96d);

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static readonly ConditionalWeakTable<UpDownBase, StrongBox<Palette>> spinners = new();

    /// <summary>Repaints the spin buttons, which WinForms otherwise draws in light system colors.</summary>
    internal static void ThemeSpinner(UpDownBase upDown, Palette p)
    {
        if (spinners.TryGetValue(upDown, out var known)) { known.Value = p; upDown.Controls[0].Invalidate(); return; }
        var state = new StrongBox<Palette>(p);
        spinners.Add(upDown, state);
        if (upDown.Controls.Count == 0) return;
        var buttons = upDown.Controls[0];
        buttons.Paint += (_, e) =>
        {
            var colors = state.Value;
            var g = e.Graphics;
            var bounds = buttons.ClientRectangle;
            using (var fill = new SolidBrush(colors.Surface)) g.FillRectangle(fill, bounds);
            using (var line = new Pen(colors.Border)) g.DrawLine(line, 0, 0, 0, bounds.Height);
            var half = bounds.Height / 2;
            var cursor = buttons.PointToClient(Cursor.Position);
            var pressed = (Control.MouseButtons & MouseButtons.Left) != 0 && bounds.Contains(cursor);
            if (pressed)
            {
                using var hot = new SolidBrush(colors.Sunken);
                g.FillRectangle(hot, 1, cursor.Y < half ? 0 : half, bounds.Width - 1, half);
            }
            var ink = upDown.Enabled ? colors.Muted : Palette.Mix(colors.Muted, colors.Surface, 0.5);
            using var pen = new Pen(ink, Math.Max(1.4f, Scale(buttons, 2) * 0.7f));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var cx = bounds.Width / 2f + 0.5f;
            var s = Math.Max(3f, Scale(buttons, 3));
            var up = half / 2f + 0.5f;
            var down = half + half / 2f;
            g.DrawLines(pen, new PointF[] { new(cx - s, up + s / 2), new(cx, up - s / 2), new(cx + s, up + s / 2) });
            g.DrawLines(pen, new PointF[] { new(cx - s, down - s / 2), new(cx, down + s / 2), new(cx + s, down - s / 2) });
        };
    }

    internal static void ThemeNative(Control control, bool dark)
    {
        if (control is not (TextBoxBase or ListBox or ComboBox or ScrollableControl { AutoScroll: true })) return;
        if (nativeDark.TryGetValue(control, out var known))
        {
            if (known.Value == dark) return;
            known.Value = dark;
        }
        else
        {
            nativeDark.Add(control, new(dark));
            control.HandleCreated += (sender, _) =>
            {
                if (sender is Control created && nativeDark.TryGetValue(created, out var state)) SetTheme(created, state.Value);
            };
        }
        if (control.IsHandleCreated) SetTheme(control, dark);
    }

    private static void SetTheme(Control control, bool dark)
    {
        // Scrollbars and drop-down lists follow the app theme instead of the system theme.
        var name = control is ComboBox ? (dark ? "DarkMode_CFD" : "CFD") : (dark ? "DarkMode_Explorer" : "Explorer");
        _ = SetWindowTheme(control.Handle, name, null);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? subApp, string? idList);
}

/// <summary>Drop-down list whose flat frame and arrow follow the theme instead of system colors.</summary>
public sealed class UiComboBox : ComboBox
{
    private const int WmPaint = 0x000F, WmPrint = 0x0317;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);

    public UiComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (FlatStyle != FlatStyle.Flat) return;
        if (m.Msg == WmPaint) { using var g = CreateGraphics(); PaintChrome(g); }
        else if (m.Msg == WmPrint && m.WParam != IntPtr.Zero) { using var g = Graphics.FromHdc(m.WParam); PaintChrome(g); }
    }

    private void PaintChrome(Graphics g)
    {
        var p = Colors;
        var client = ClientRectangle;
        var width = SystemInformation.GetHorizontalScrollBarArrowWidthForDpi(DeviceDpi);
        var button = new Rectangle(client.Right - width - 1, 1, width, client.Height - 2);
        using (var fill = new SolidBrush(Enabled ? p.Surface : p.Background)) g.FillRectangle(fill, button);
        using (var frame = new Pen(Focused ? p.Accent : p.Border)) g.DrawRectangle(frame, 0, 0, client.Width - 1, client.Height - 1);
        var ink = Enabled ? p.Muted : Palette.Mix(p.Muted, p.Background, 0.5);
        using var pen = new Pen(ink, Math.Max(1.4f, Ui.Scale(this, 2) * 0.7f));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var cx = button.Left + button.Width / 2f;
        var cy = button.Top + button.Height / 2f;
        var s = Math.Max(3f, Ui.Scale(this, 4));
        g.DrawLines(pen, new PointF[] { new(cx - s, cy - s / 2), new(cx, cy + s / 2), new(cx + s, cy - s / 2) });
    }
}

/// <summary>Number field that shows and reads a decimal comma whatever the Windows region; a typed point also works.</summary>
public sealed class SwedishNumericUpDown : NumericUpDown
{
    private static readonly System.Globalization.CultureInfo Swedish = System.Globalization.CultureInfo.GetCultureInfo("sv-SE");

    protected override void UpdateEditText() => Text = Value.ToString("F" + DecimalPlaces, Swedish);

    protected override void ValidateEditText()
    {
        // The base parser uses the current culture, where en-GB reads "1,5" as 15.
        if (UserEdit && decimal.TryParse(Text.Trim().Replace('.', ','), System.Globalization.NumberStyles.Number, Swedish, out var typed))
            Value = Math.Clamp(typed, Minimum, Maximum);
        UserEdit = false;
        UpdateEditText();
    }

    public override void UpButton() { if (UserEdit) ValidateEditText(); base.UpButton(); }
    public override void DownButton() { if (UserEdit) ValidateEditText(); base.DownButton(); }
}

/// <summary>Owner-drawn button with a role, hover/pressed/disabled states and a visible focus ring.</summary>
public sealed class UiButton : Button
{
    private bool hover, pressed;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonRole Role { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Hint { get; set; }
    /// <summary>Shorter button for dense side panels and toolbars.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact { get => compact; set { compact = value; Padding = value ? new(10, 3, 10, 3) : new(14, 6, 14, 6); } }
    private bool compact;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);

    public UiButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        AutoSize = true;
        Font = Ui.Strong;
        Padding = new(14, 6, 14, 6);
        Margin = new(0, 0, 6, 6);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var hint = Hint is null ? 0 : TextRenderer.MeasureText(Hint, Ui.Small).Width + Ui.Scale(this, 8);
        var ring = Ui.Scale(this, 3) * 2;
        return new(Math.Max(MinimumSize.Width, text.Width + hint + Padding.Horizontal + ring),
            Math.Max(Math.Max(MinimumSize.Height, Ui.Scale(this, compact ? 32 : 40)), text.Height + Padding.Vertical + ring));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { hover = pressed = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Colors;
        var back = BackColor;
        var g = e.Graphics;
        g.Clear(back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var inset = Ui.Scale(this, 3);
        var bounds = new Rectangle(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
        var (fill, border, text) = Role switch
        {
            ButtonRole.Primary => (p.Accent, p.Accent, p.AccentText),
            ButtonRole.Quiet => (back, back, p.Foreground),
            _ => (p.Surface, p.Border, p.Foreground),
        };
        if (!Enabled)
        {
            fill = Palette.Mix(fill, back, 0.54); border = Palette.Mix(border, back, 0.54); text = Palette.Mix(text, back, 0.54);
        }
        else if (pressed)
        {
            fill = Role == ButtonRole.Primary ? Palette.Mix(p.Accent, p.Dark ? Color.White : Color.Black, 0.16) : p.Border;
        }
        else if (hover)
        {
            if (Role == ButtonRole.Primary) fill = Palette.Mix(p.Accent, p.Dark ? Color.White : Color.Black, 0.08);
            else { fill = p.Sunken; border = Role == ButtonRole.Quiet ? p.Sunken : p.Muted; }
        }
        using (var path = Ui.Rounded(bounds, Ui.Scale(this, 6)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            if (border != fill) g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues)
        {
            var ring = Rectangle.Inflate(bounds, inset - 1, inset - 1);
            using var path = Ui.Rounded(ring, Ui.Scale(this, 8));
            using var pen = new Pen(p.Accent, Math.Max(2, Ui.Scale(this, 2)));
            g.DrawPath(pen, path);
        }
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        var textSize = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags);
        var gap = Ui.Scale(this, 8);
        var hintSize = Hint is null ? Size.Empty : TextRenderer.MeasureText(g, Hint, Ui.Small, Size.Empty, flags);
        var total = textSize.Width + (Hint is null ? 0 : gap + hintSize.Width);
        var x = bounds.Left + Math.Max(0, (bounds.Width - total) / 2);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, bounds.Top, textSize.Width, bounds.Height), text, flags);
        if (Hint is not null)
            TextRenderer.DrawText(g, Hint, Ui.Small, new Rectangle(x + textSize.Width + gap, bounds.Top, hintSize.Width, bounds.Height),
                Palette.Mix(text, fill, 0.3), flags);
    }
}

/// <summary>Themed horizontal slider. The native trackbar keeps a white channel in dark mode.</summary>
public sealed class UiSlider : Control
{
    private int value, maximum = 100;
    private bool dragging;
    public event EventHandler? ValueChanged;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Palette Colors { get; set; } = Palette.For(ThemeChoice.Light);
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
        var inset = Ui.Scale(this, 10);
        return new(inset, Height / 2 - Ui.Scale(this, 2), Math.Max(1, Width - inset * 2), Ui.Scale(this, 4));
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
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = Track();
        var x = track.Left + (int)Math.Round((double)value / maximum * track.Width);
        var fill = Enabled ? p.Accent : Palette.Mix(p.Muted, BackColor, 0.5);
        using (var path = Ui.Rounded(track, track.Height / 2))
        using (var brush = new SolidBrush(p.Border))
            g.FillPath(brush, path);
        if (x > track.Left)
        {
            using var path = Ui.Rounded(track with { Width = x - track.Left }, track.Height / 2);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }
        var r = Ui.Scale(this, 8);
        var thumb = new Rectangle(x - r, Height / 2 - r, r * 2, r * 2);
        if (Focused && ShowFocusCues)
        {
            using var ring = new Pen(Palette.Mix(p.Accent, BackColor, 0.5), Ui.Scale(this, 3));
            g.DrawEllipse(ring, Rectangle.Inflate(thumb, Ui.Scale(this, 2), Ui.Scale(this, 2)));
        }
        using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, thumb);
        using (var edge = new Pen(p.Surface, Ui.Scale(this, 2))) g.DrawEllipse(edge, thumb);
    }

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
