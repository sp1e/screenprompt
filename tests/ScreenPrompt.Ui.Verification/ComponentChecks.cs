using System.Runtime.InteropServices;
using ScreenPrompt;

internal static partial class Program
{
    /// <summary>Off-screen window for components. It never takes the focus from the person at the computer.</summary>
    private sealed class Stand : Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x00000080; return p; } }
        public Stand(params Control[] controls)
        {
            AutoScaleMode = AutoScaleMode.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new(-30000, -30000); Opacity = 0; ClientSize = new(1000, 400);
            foreach (var control in controls) control.Dock = DockStyle.None;
            Controls.AddRange(controls); Palette.Apply(this, ThemeChoice.Light);
            Show(); Application.DoEvents();
        }
    }

    private static void Press(Control control, Keys key)
    {
        var keys = new byte[256];
        if ((key & Keys.Shift) != 0) keys[0x10] = 0x80;
        if ((key & Keys.Control) != 0) keys[0x11] = 0x80;
        if ((key & Keys.Alt) != 0) keys[0x12] = 0x80;
        var before = new byte[256]; Native.GetKeyboardState(before); Native.SetKeyboardState(keys);
        try
        {
            var code = (nint)(key & Keys.KeyCode);
            // The same way as the message loop: first the window's own keys, then the control.
            var message = Message.Create(control.Handle, (key & Keys.Alt) != 0 ? 0x0104 : 0x0100, code, 0);
            if (!control.PreProcessMessage(ref message)) Native.SendMessage(control.Handle, message.Msg, code, 0);
        }
        finally { Native.SetKeyboardState(before); }
    }
    private static nint At(Point p) => (nint)((p.Y << 16) | (p.X & 0xffff));
    private static void MouseDown(Control c, Point p) => Native.SendMessage(c.Handle, 0x0201, 1, At(p));
    private static void MouseMove(Control c, Point p, bool held = true) => Native.SendMessage(c.Handle, 0x0200, held ? 1 : 0, At(p));
    private static void MouseUp(Control c, Point p) => Native.SendMessage(c.Handle, 0x0202, 0, At(p));
    private static void Click(Control c, Point p) { MouseMove(c, p, false); MouseDown(c, p); MouseUp(c, p); }
    private static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    private static void CheckComponents()
    {
        CheckFontsAndIcon();
        CheckContrast();
        CheckBand();
        CheckBandLayout();
        CheckBandMotion();
        CheckChoices();
        CheckTimeline();
        CheckTimelineRanges();
        CheckMessages();
        CheckMessageLayout();
        CheckDrawingHandles();
        Record("Component checks do not activate a verification window", !OwnForeground());
    }

    private static void CheckFontsAndIcon()
    {
        Record("Overpass is read from the program", UiFonts.Embedded && Ui.Body.FontFamily.Name == "Overpass" && Ui.Strong.FontFamily.Name == "Overpass SemiBold" && Ui.Title.Bold);
        // GDI replaces an unknown font without a word. Overpass and Segoe UI give the sample different widths.
        using var segoe = new Font("Segoe UI", 12f);
        const string sample = "Granska videon och lämna över prompten till din assistent";
        Record("GDI text uses Overpass too", TextRenderer.MeasureText(sample, Ui.Body).Width != TextRenderer.MeasureText(sample, segoe).Width);
        Record("The middle dot keeps its width in GDI", Ui.Measure("a·a", Ui.Body).Width > Ui.Measure("aa", Ui.Body).Width);
        Record("Text with a middle dot has equal space on both sides", MiddleDot.Spaced("6,00 s · 1280") == "6,00 s · 1280" && MiddleDot.Spaced("6,00 s · 1280", true) == "6,00 s ·  1280" && Ui.Measure("a · a", Ui.Body).Width >= Ui.Measure("a  a", Ui.Body).Width + 2);
        var missing = UiFonts.Load(_ => null);
        var damaged = UiFonts.Load(_ => new MemoryStream(new byte[400]));
        using var body = missing.Create(TextWeight.Regular, 12, GraphicsUnit.Point); using var bold = damaged.Create(TextWeight.Bold, 12, GraphicsUnit.Point); using var semi = missing.Create(TextWeight.SemiBold, 12, GraphicsUnit.Point);
        Record("Missing font files give Segoe UI", !missing.Embedded && body.FontFamily.Name == "Segoe UI" && semi.FontFamily.Name == "Segoe UI Semibold");
        Record("Damaged font files give Segoe UI", !damaged.Embedded && bold.FontFamily.Name == "Segoe UI" && bold.Bold);
        Record("The icon holds all five sizes", AppIcon.Sizes.SequenceEqual([16, 32, 48, 64, 256]) && AppIcon.Sizes.Take(4).All(size => { using var icon = AppIcon.Load(new(size, size)); return icon.Width == size; }));
        using (var icon = AppIcon.Load(new(32, 32))) using (var stored = icon.ToBitmap()) using (var drawn = AppIcon.Draw(32))
            Record("The icon file matches the drawing in the code", Enumerable.Range(0, 32 * 32).All(i => stored.GetPixel(i % 32, i / 32) == drawn.GetPixel(i % 32, i / 32)));
        using var home = new HomeForm(() => { }, true, true);
        Record("Windows show the app's icon", ReferenceEquals(home.Icon, AppIcon.Shared));
    }

    private static double Contrast(Color a, Color b)
    {
        static double Part(byte value) { var s = value / 255d; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Light(Color c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        double one = Light(a), two = Light(b);
        return (Math.Max(one, two) + 0.05) / (Math.Min(one, two) + 0.05);
    }

    /// <summary>Colors like those of Windows' black and white contrast themes.</summary>
    internal static Palette ContrastTheme(bool dark) => dark
        ? Palette.FromContrast(Color.Black, Color.White, Color.FromArgb(0x1a, 0xeb, 0xff), Color.Black, Color.FromArgb(0x3f, 0xf2, 0x3f))
        : Palette.FromContrast(Color.White, Color.Black, Color.FromArgb(0x37, 0, 0x6e), Color.White, Color.FromArgb(0x60, 0, 0));

    private static void CheckContrast()
    {
        var palettes = new (string Choice, Palette Colors)[] { ("Light", Palette.For(ThemeChoice.Light)), ("Dark", Palette.For(ThemeChoice.Dark)), ("a black contrast theme", ContrastTheme(true)), ("a white contrast theme", ContrastTheme(false)) };
        foreach (var (choice, p) in palettes)
        {
            var pairs = new (string Name, Color Ink, Color Ground)[]
            {
                ("text", p.Foreground, p.Background), ("text on surface", p.Foreground, p.Surface), ("text on sunken", p.Foreground, p.Sunken), ("muted", p.Muted, p.Background), ("muted on surface", p.Muted, p.Surface),
                ("yellow", p.AccentText, p.Accent), ("yellow hover", p.AccentText, p.AccentHover), ("yellow pressed", p.AccentText, p.AccentPressed), ("danger button", p.DangerText, p.Danger), ("danger text", p.Danger, p.Surface),
                ("danger text on background", p.Danger, p.Background), ("band", p.BandText, p.Band), ("here", p.HereText, p.Here), ("stage", p.StageText, p.Stage),
            };
            var low = pairs.Where(pair => Contrast(pair.Ink, pair.Ground) < 4.5).Select(pair => $"{pair.Name} {Contrast(pair.Ink, pair.Ground):0.00}").ToArray();
            Record($"Text has at least 4.5:1 contrast in {choice}{(low.Length > 0 ? ": " + string.Join(", ", low) : "")}", low.Length == 0);
            Record($"Control outlines and focus have at least 3:1 contrast in {choice}", Contrast(p.ControlBorder, p.Surface) >= 3 && Contrast(p.FocusOuter, p.Background) >= 3 && Contrast(p.FocusOuter, p.Surface) >= 3);
            Record($"A chosen box has an outline of at least 3:1 in {choice}", Contrast(p.AccentEdge, p.Surface) >= 3);
        }
        try
        {
            Palette.Forced = ContrastTheme(true);
            using var button = new UiButton { Text = "Spara" }; using var stand = new Stand(button);
            Record("A contrast theme in Windows goes before the choice in the app", ((IThemed)button).Colors.Contrast && stand.BackColor.ToArgb() == Color.Black.ToArgb() && Palette.For(ThemeChoice.Light) == Palette.For(ThemeChoice.Dark));
        }
        finally { Palette.Forced = null; }
        Record("Without a contrast theme the choice in the app decides", SystemInformation.HighContrast || !Palette.For(ThemeChoice.Light).Dark && Palette.For(ThemeChoice.Dark).Dark);
    }

    private static void CheckBand()
    {
        using var band = new WayBand { Width = 900, Current = WayStop.Review };
        using var stand = new Stand(band);
        var chosen = new List<WayStop>(); band.StopSelected += (_, e) => chosen.Add(e.Stop);
        Point Stop(WayStop stop) => Center(band.ItemBounds((int)stop));

        Record("Band shows passed, here and remaining from the order", band.StateOf(WayStop.Record) == WayState.Passed && band.StateOf(WayStop.Review) == WayState.Here && band.StateOf(WayStop.HandOver) == WayState.Remaining);
        band.SetPassed(WayStop.HandOver, true);
        Record("Band can keep a later stop as passed", band.StateOf(WayStop.HandOver) == WayState.Passed);
        band.SetPassed(WayStop.HandOver, null);
        Click(band, Stop(WayStop.Record));
        Record("Click on a stop asks the owner once and does not move by itself", chosen.SequenceEqual([WayStop.Record]) && band.Current == WayStop.Review);
        chosen.Clear(); Click(band, Stop(WayStop.Review));
        Record("Click on the current stop does nothing", chosen.Count == 0);
        MouseDown(band, Stop(WayStop.Record)); MouseUp(band, Stop(WayStop.HandOver));
        Record("Releasing over another stop does nothing", chosen.Count == 0);
        band.SetStopEnabled(WayStop.HandOver, false); Click(band, Stop(WayStop.HandOver));
        Record("Click on a disabled stop does nothing", chosen.Count == 0);

        band.FocusedItem = (int)WayStop.Review; Press(band, Keys.Right);
        Record("Arrow keys skip a disabled stop", band.FocusedItem == (int)WayStop.Review);
        band.SetStopEnabled(WayStop.HandOver, true);
        Press(band, Keys.Right); Press(band, Keys.Enter);
        Record("Right and Enter choose the next stop", chosen.SequenceEqual([WayStop.HandOver]));
        chosen.Clear(); Press(band, Keys.Home); Press(band, Keys.Space);
        Record("Home and Space choose the first stop", chosen.SequenceEqual([WayStop.Record]));
        chosen.Clear(); Press(band, Keys.End);
        Record("Arrow keys and End move the focus without choosing", band.FocusedItem == 2 && chosen.Count == 0);
        band.Current = WayStop.HandOver;
        Record("The focus follows when the owner moves the band", band.FocusedItem == 2 && band.StateOf(WayStop.Review) == WayState.Passed);

        band.SetStatus(WayStop.HandOver, "Text klar"); band.SetStopEnabled(WayStop.Record, false);
        var item = band.AccessibilityObject.GetChild(2)!; var first = band.AccessibilityObject.GetChild(0)!;
        Record("Screen readers hear name, state and status word", band.AccessibilityObject.Name == "Stopp på vägen" && item.Name == "Lämna över, du är här, Text klar" && band.AccessibilityObject.GetChild(1)!.Name == "Granska, klart" && item.Role == AccessibleRole.PushButton);
        Record("Screen readers hear a disabled stop", (first.State & AccessibleStates.Unavailable) != 0 && (item.State & AccessibleStates.Selected) != 0);
        chosen.Clear(); first.DoDefaultAction(); band.AccessibilityObject.GetChild(1)!.DoDefaultAction();
        Record("A screen reader can choose an enabled stop", chosen.SequenceEqual([WayStop.Review]));
        band.Enabled = false; chosen.Clear(); band.AccessibilityObject.GetChild(1)!.DoDefaultAction();
        Record("A disabled band chooses nothing", chosen.Count == 0 && !band.IsStopEnabled(WayStop.Review));
    }

    private static void CheckBandLayout()
    {
        var wrong = new List<string>(); var hidden = false; var shown = true;
        foreach (var scale in new[] { 100, 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                foreach (var compact in new[] { false, true })
                {
                    using var band = new WayBand { Compact = compact };
                    using var stand = new Stand(band);
                    foreach (var stop in Enum.GetValues<WayStop>()) band.SetStatus(stop, "42 s inspelat");
                    if (band.Height != (int)Math.Round((compact ? 44 : 64) * scale / 100d)) wrong.Add($"höjd {band.Height} vid {scale} %");
                    foreach (var current in Enum.GetValues<WayStop>())
                        for (var width = compact ? 280 : 420; width <= 1400; width += 70)
                        {
                            band.Width = width * scale / 100; band.Current = current;
                            Rectangle a = band.ItemBounds(0), b = band.ItemBounds(1), c = band.ItemBounds(2);
                            if (a.Left < 0 || a.Right > b.Left || b.Right > c.Left || c.Right > band.Width) wrong.Add($"{scale} % {width} {current} {compact}");
                            if (width == 280) hidden |= !band.ShowsAllNames;
                            if (width == 1400) shown &= band.ShowsAllNames;
                        }
                }
            }
            finally { Ui.DpiOverride = null; }
        }
        Record("The stops stay apart and inside the band at 100 to 200 %" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong.Take(4)) : ""), wrong.Count == 0);
        Record("A narrow band drops the other stops' names, a wide one shows them", hidden && shown);

        using var with = new WayBand { Width = 900, Current = WayStop.HandOver };
        var choice = new UiComboBox { Width = 158 }; choice.Items.Add("Följ systemet"); with.Trailing = choice;
        using var second = new Stand(with);
        Record("The control at the right edge stands inside the band beside the last stop", choice.Left >= with.ItemBounds(2).Right && choice.Right <= with.Width && choice.Top >= 0 && choice.Bottom <= with.Height);
    }

    private static void CheckChoices()
    {
        using var strip = new UiStrip(StripStyle.Tabs, new("Bild"), new("Klipp", Count: 1), new("Beskär", Enabled: false), new("Exportera"));
        using var button = new UiButton { Text = "Ritläge", Toggled = true };
        using var list = new UiCheckList { Thumbnails = true, Size = new(300, 200) };
        list.Items.Add(new UiListRow("Bild 1", "4,20 s"), true);
        using var field = new UiField(new SwedishNumericUpDown { DecimalPlaces = 2, Maximum = 10, Value = 1 }) { Size = new(200, 44) };
        using var stand = new Stand(strip, button, list, field);
        var changes = 0; strip.SelectedIndexChanged += (_, _) => changes++;
        Press(strip, Keys.Right); Press(strip, Keys.Right);
        Record("Arrow keys change tab and skip a disabled one", strip.SelectedIndex == 3 && changes == 2);
        Click(strip, Center(strip.ItemBounds(2))); Click(strip, Center(strip.ItemBounds(0)));
        Record("Click changes tab but not to a disabled one", strip.SelectedIndex == 0 && changes == 3);
        Record("Screen readers hear tabs with their count", strip.AccessibilityObject.GetChild(1)!.Name == "Klipp, 1" && strip.AccessibilityObject.GetChild(1)!.Role == AccessibleRole.PageTab);
        Record("A toggle button tells its state", (button.AccessibilityObject.State & AccessibleStates.Checked) != 0);
        Record("Buttons, fields and lists have the height of the design", button.GetPreferredSize(Size.Empty).Height == 44 && field.GetPreferredSize(Size.Empty).Height == 44 && list.GetItemHeight(0) == 70 && new UiComboBox().Height == 44);
        Press(list, Keys.Down); Press(list, Keys.Space);
        Record("List rows read out title and detail", list.GetItemText(list.Items[0]) == "Bild 1, 4,20 s");
        var busy = 0; button.Click += (_, _) => busy++; button.Busy = true; button.PerformClick(); button.Busy = false; button.PerformClick();
        Record("A busy button ignores clicks", busy == 1);
    }

    private static void CheckDrawingHandles()
    {
        using var band = new WayBand { Width = 900 }; using var line = Sample(); using var button = new UiButton { Text = "Ta bild", Icon = UiIcon.Camera, Hint = "K", Size = new(200, 44) };
        using var stand = new Stand(band, line, button);
        using var bitmap = new Bitmap(1000, 200);
        void Paint(int times) { for (var i = 0; i < times; i++) foreach (Control control in stand.Controls) control.DrawToBitmap(bitmap, new(Point.Empty, control.Size)); }
        Paint(5); var before = Native.GetGuiResources(Native.GetCurrentProcess(), 0);
        Paint(200); var after = Native.GetGuiResources(Native.GetCurrentProcess(), 0);
        Record($"Repainting 200 times keeps the number of GDI objects ({before} to {after})", after <= before + 5);
    }
}
