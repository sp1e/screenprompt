using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace ScreenPrompt;

/// <summary>Semantic role of a control. Colors follow the role, so both themes swap the whole pair.
/// Heading, Section and Title are the 18, 22 and 28 pixel headings; Muted is 14 pixel secondary text.</summary>
public enum UiRole { Default, Muted, Heading, Title, Surface, Sunken, Stage, Danger, Frame, Section, Band }
/// <summary>Strong is the one action that belongs to the current step. Danger is filled, DangerText is a quieter destructive action
/// and QuietDanger has no outline.</summary>
public enum ButtonRole { Secondary, Primary, Quiet, Strong, Danger, DangerText, QuietDanger }

/// <summary>Controls that paint themselves read their colors from here; Palette.Apply sets them.</summary>
internal interface IThemed { Palette Colors { get; set; } }

/// <summary>Spacing around the middle dot in shown text such as "6,00 s · 1280". Windows gives the dot no width when it reads Overpass
/// as it is; UiFonts corrects that in memory. Should a Windows version still leave the dot without width, the text gets a second space.</summary>
public static class MiddleDot
{
    private static readonly Lazy<bool> narrow = new(() => Width("a·a") <= Width("aa"));
    private static int Width(string text) => TextRenderer.MeasureText(text, Ui.Body, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;

    public static string Spaced(string text) => text.Contains('·') && narrow.Value ? Spaced(text, true) : text;
    internal static string Spaced(string text, bool narrow) => narrow ? text.Replace("· ", "·  ") : text;
}

// Neutral work surfaces and one signal yellow. Yellow always carries dark text.
public readonly record struct Palette
{
    public bool Dark { get; private init; }
    /// <summary>The colors come from the contrast theme that is on in Windows.</summary>
    public bool Contrast { get; private init; }
    public Color Background { get; private init; }
    public Color Surface { get; private init; }
    public Color Sunken { get; private init; }
    public Color SunkenDeep { get; private init; }
    public Color Foreground { get; private init; }
    public Color Muted { get; private init; }
    public Color Disabled { get; private init; }
    /// <summary>Dividing lines and panels.</summary>
    public Color Border { get; private init; }
    /// <summary>Outline of buttons, fields and boxes, with at least 3:1 against the surface.</summary>
    public Color ControlBorder { get; private init; }
    public Color WindowBorder { get; private init; }
    public Color Accent { get; private init; }
    public Color AccentHover { get; private init; }
    public Color AccentPressed { get; private init; }
    public Color AccentText { get; private init; }
    /// <summary>Outline of a chosen box on the surface: the accent where the accent stands out by itself, otherwise its dark text.</summary>
    public Color AccentEdge => Dark || Contrast ? Accent : AccentText;
    public Color Danger { get; private init; }
    public Color DangerHover { get; private init; }
    public Color DangerPressed { get; private init; }
    public Color DangerSurface { get; private init; }
    public Color DangerText { get; private init; }
    public Color Band { get; private init; }
    public Color BandText { get; private init; }
    /// <summary>The block that marks the current stop in the band.</summary>
    public Color Here { get; private init; }
    public Color HereText { get; private init; }
    public Color Recording { get; private init; }
    public Color Track { get; private init; }
    /// <summary>The rest of a slider or progress bar. In a contrast theme the lines have the same ink as the filled part.</summary>
    public Color Groove => Contrast ? Track : Border;
    public Color Stage { get; private init; }
    public Color StageText { get; private init; }
    public Color FocusInner { get; private init; }
    public Color FocusOuter { get; private init; }

    private static readonly Palette LightPalette = new()
    {
        Background = Hex(0xf3f4f4), Surface = Hex(0xffffff), Sunken = Hex(0xe9ebec), SunkenDeep = Hex(0xdde0e2),
        Foreground = Hex(0x1b1a17), Muted = Hex(0x555b61), Disabled = Hex(0x666d73),
        Border = Hex(0xd3d7da), ControlBorder = Hex(0x858c92), WindowBorder = Hex(0x8d959b),
        Accent = Hex(0xffc61a), AccentHover = Hex(0xf4b900), AccentPressed = Hex(0xdfa700), AccentText = Hex(0x1b1a17),
        Danger = Hex(0xb3261e), DangerHover = Hex(0x971d16), DangerPressed = Hex(0x7d1b15), DangerSurface = Hex(0xfbecea), DangerText = Hex(0xffffff),
        Band = Hex(0xffc61a), BandText = Hex(0x1b1a17), Here = Hex(0x1b1a17), HereText = Hex(0xffc61a), Recording = Hex(0xff5a4f),
        Track = Hex(0xb9c0c5), Stage = Hex(0x26282a), StageText = Hex(0xf2f2ef), FocusInner = Hex(0xffc61a), FocusOuter = Hex(0x1b1a17),
    };
    private static readonly Palette DarkPalette = new()
    {
        Dark = true,
        Background = Hex(0x16181a), Surface = Hex(0x1f2225), Sunken = Hex(0x2b2f33), SunkenDeep = Hex(0x393e43),
        Foreground = Hex(0xf2f2ef), Muted = Hex(0xb3b8bd), Disabled = Hex(0x8e959b),
        Border = Hex(0x363b40), ControlBorder = Hex(0x7b838a), WindowBorder = Hex(0x4b5258),
        Accent = Hex(0xffc61a), AccentHover = Hex(0xffd24d), AccentPressed = Hex(0xe8b000), AccentText = Hex(0x1b1a17),
        Danger = Hex(0xff9c93), DangerHover = Hex(0xffb5ae), DangerPressed = Hex(0xe68c84), DangerSurface = Hex(0x3a2422), DangerText = Hex(0x2a0f0c),
        Band = Hex(0x0a0b0c), BandText = Hex(0xffc61a), Here = Hex(0xffc61a), HereText = Hex(0x1b1a17), Recording = Hex(0xb3261e),
        Track = Hex(0x5a6269), Stage = Hex(0x0a0b0c), StageText = Hex(0xf2f2ef), FocusInner = Hex(0x16181a), FocusOuter = Hex(0xffc61a),
    };

    public static bool IsDark(ThemeChoice choice)
    {
        if (choice != ThemeChoice.System) return choice == ThemeChoice.Dark;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    /// <summary>A contrast theme in Windows goes before the choice in the app.</summary>
    public static Palette For(ThemeChoice choice) => Forced ?? (SystemInformation.HighContrast
        ? FromContrast(SystemColors.Window, SystemColors.WindowText, SystemColors.Highlight, SystemColors.HighlightText, SystemColors.GrayText)
        : IsDark(choice) ? DarkPalette : LightPalette);
    /// <summary>Lets the proofs draw a contrast theme without changing Windows.</summary>
    internal static Palette? Forced { get; set; }

    /// <summary>One surface, one ink and one pair for what is chosen, all from Windows. Meaning rests on text, icons and outlines.</summary>
    internal static Palette FromContrast(Color window, Color ink, Color highlight, Color highlightText, Color gray) => new()
    {
        Contrast = true, Dark = window.GetBrightness() < 0.5f,
        Background = window, Surface = window, Sunken = window, SunkenDeep = window,
        Foreground = ink, Muted = ink, Disabled = gray,
        Border = ink, ControlBorder = ink, WindowBorder = ink,
        Accent = highlight, AccentHover = highlight, AccentPressed = highlight, AccentText = highlightText,
        Danger = ink, DangerHover = ink, DangerPressed = ink, DangerSurface = window, DangerText = window,
        Band = window, BandText = ink, Here = highlight, HereText = highlightText, Recording = highlightText,
        Track = Mix(window, ink, 0.5), Stage = window, StageText = ink, FocusInner = window, FocusOuter = ink,
    };

    public static Color Mix(Color from, Color to, double amount) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * amount), (int)Math.Round(from.G + (to.G - from.G) * amount), (int)Math.Round(from.B + (to.B - from.B) * amount));

    private static Color Hex(int value) => Color.FromArgb(255, (value >> 16) & 255, (value >> 8) & 255, value & 255);

    // The palette each window shows. A new window handle has lost the title bar's colors, so the handle is kept as well.
    private static readonly ConditionalWeakTable<Form, StrongBox<(Palette Colors, IntPtr Window)>> shown = new();

    /// <summary>For a window that becomes active: applies the theme only when the choice, Windows' theme or a contrast theme has changed since the last time.
    /// Use Apply when new controls need their colors.</summary>
    public static void Refresh(Form form, ThemeChoice choice)
    {
        if (!shown.TryGetValue(form, out var last) || last.Value != (For(choice), form.Handle)) Apply(form, choice);
    }

    public static void Apply(Control control, ThemeChoice choice)
    {
        var p = For(choice);
        if (control is Form form)
        {
            shown.GetOrCreateValue(form).Value = (p, form.Handle);
            int dark = p.Dark ? 1 : 0;
            Native.DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
            // Windows 11 caption colors; older builds ignore the attributes.
            int caption = ColorRef(p.Background), text = ColorRef(p.Foreground);
            Native.DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            Native.DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));
            int border = ColorRef(p.WindowBorder);
            Native.DwmSetWindowAttribute(form.Handle, 34, ref border, sizeof(int));
            // Windows' own default font would otherwise reach every label without a role.
            if (!ReferenceEquals(form.Font, Ui.Body)) form.Font = Ui.Body;
            if (!ReferenceEquals(form.Icon, AppIcon.Shared)) form.Icon = AppIcon.Shared;
        }
        ApplyControl(control, p, BackgroundFor(control, p, p.Background), p.Background);
    }

    private static int ColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    private static Color BackgroundFor(Control control, Palette p, Color inherited) => Ui.RoleOf(control) switch
    {
        UiRole.Surface => p.Surface,
        UiRole.Sunken => p.Sunken,
        UiRole.Stage => p.Stage,
        UiRole.Frame => p.Border,
        UiRole.Band => p.Band,
        _ => inherited,
    };

    // A text box, or the text box inside a number field, takes the surface of the UiField around it.
    private static Color? FieldFill(Control control) => (control.Parent as UiField ?? control.Parent?.Parent as UiField)?.FillColor;

    private static void ApplyControl(Control control, Palette p, Color background, Color inherited)
    {
        var role = Ui.RoleOf(control);
        control.ForeColor = role switch
        {
            UiRole.Muted => p.Muted,
            UiRole.Danger => p.Danger,
            UiRole.Stage => p.StageText,
            UiRole.Band => p.BandText,
            _ => p.Foreground,
        };
        if (control is IThemed themed) themed.Colors = p;
        var inside = background;
        switch (control)
        {
            case UiComboBox:
                control.BackColor = role == UiRole.Band ? p.Band : p.Surface;
                break;
            case UiField field:
                control.BackColor = inherited;
                inside = field.FillColor;
                break;
            case UiList or UiCheckList:
                control.BackColor = p.Surface;
                break;
            case IThemed:
                control.BackColor = background;
                inside = control is WayBand ? p.Band : background;
                break;
            case TextBoxBase text:
                text.BackColor = FieldFill(text) ?? (text.ReadOnly || role == UiRole.Sunken ? p.Sunken : p.Surface);
                break;
            case ComboBox combo:
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = p.Surface;
                break;
            case UpDownBase upDown:
                upDown.BackColor = FieldFill(upDown) ?? p.Surface;
                Ui.ThemeSpinner(upDown, p);
                break;
            case ListBox:
                control.BackColor = p.Surface;
                break;
            case CheckBox { Appearance: Appearance.Button } toggle:
                toggle.FlatStyle = FlatStyle.Flat;
                toggle.BackColor = p.Surface;
                toggle.FlatAppearance.BorderColor = p.ControlBorder;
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
                button.FlatAppearance.BorderColor = p.ControlBorder;
                button.FlatAppearance.MouseOverBackColor = p.Sunken;
                break;
            case ToolStrip strip:
                strip.BackColor = background;
                strip.Font = Ui.Body;
                strip.Renderer = new ThemeRenderer(p, background);
                foreach (ToolStripItem item in strip.Items)
                {
                    item.ForeColor = p.Foreground;
                    item.BackColor = background;
                    // Hosted controls are themed through the regular control walk.
                    if (item is ToolStripControlHost host) ApplyControl(host.Control, p, background, background);
                }
                break;
            default:
                control.BackColor = background;
                break;
        }
        Ui.ThemeNative(control, p.Dark && !p.Contrast);
        if (control is IThemed) control.Invalidate();
        foreach (Control child in control.Controls) ApplyControl(child, p, BackgroundFor(child, p, inside), inside);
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
            Color? fill = button.Checked ? p.Accent : button.Pressed ? p.SunkenDeep : button.Selected ? p.Sunken : null;
            if (fill is null) return;
            var bounds = new Rectangle(1, 2, e.Item.Width - 3, e.Item.Height - 5);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(bounds, Ui.Scale(e.ToolStrip!, 6));
            using var brush = new SolidBrush(fill.Value);
            g.FillPath(brush, path);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? p.Disabled : e.Item is ToolStripButton { Checked: true } ? p.AccentText : p.Foreground;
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
