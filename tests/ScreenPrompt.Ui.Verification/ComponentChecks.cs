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
        CheckTextPlace();
        CheckStatusRow();
        CheckWaiting();
        CheckKeyCapAndChoiceBox();
        CheckListRows();
        CheckFieldFrame();
        CheckDisabledField();
        CheckThemeRefresh();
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
        using var stop = UiFonts.Create(TextWeight.HeadingSemiBold, 16, GraphicsUnit.Pixel);
        Record("Barlow and Big Shoulders are read from the program", UiFonts.Embedded && Ui.Body.FontFamily.Name == "Barlow" && Ui.Strong.FontFamily.Name == "Barlow SemiBold" && Ui.Title is { Bold: true, FontFamily.Name: "Big Shoulders Text" } && stop.FontFamily.Name == "Big Shoulders Text SemiBold");
        Record("A heading is 1.25 times its step", Ui.Title.Size == 21 * 1.25f && stop.Size == 20 && UiFonts.Pixels(TextWeight.Heading, 28).Size == 35 && UiFonts.Pixels(TextWeight.Bold, 28).Size == 28);
        // GDI replaces an unknown font without a word. The bundled typefaces and Segoe UI give the sample different widths.
        using var segoe = new Font("Segoe UI", 12f);
        const string sample = "Granska videon och lämna över prompten till din assistent";
        Record("GDI text uses the bundled typefaces too", TextRenderer.MeasureText(sample, Ui.Body).Width != TextRenderer.MeasureText(sample, segoe).Width && HeadingFacesInGdi(sample));
        // The font file asks for a line of 1.67 times the size.
        Record("A heading takes a line of its own height and keeps the ring of the Å", LineAndRing(UiFonts.Pixels(TextWeight.Heading, 28)) && LineAndRing(UiFonts.Pixels(TextWeight.Heading, 56)) && LineAndRing(stop));
        Record("The middle dot keeps its width in GDI", Ui.Measure("a·a", Ui.Body).Width > Ui.Measure("aa", Ui.Body).Width);
        var apart = Enum.GetValues<TextWeight>().Select(w => (Weight: w, Share: GdiPlusAgainstGdi(w))).Where(c => Math.Abs(c.Share - 1) > 0.015).Select(c => $"{c.Weight} {c.Share:0.000}").ToArray();
        Record("Every cut is drawn from its own file in GDI+ as in GDI" + (apart.Length == 0 ? "" : ": " + string.Join(", ", apart)), apart.Length == 0);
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

    /// <summary>The width of a line in GDI+ as a share of its width in GDI. GDI+ thickens the regular cut when it has lost the bold one, and that line is 7 % wider.</summary>
    private static double GdiPlusAgainstGdi(TextWeight weight)
    {
        const string sample = "HHHHHHHHHHHH";
        using var font = UiFonts.Create(weight, 100, GraphicsUnit.Pixel); using var g = Graphics.FromHwnd(IntPtr.Zero);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        return g.MeasureString(sample, font, PointF.Empty, StringFormat.GenericTypographic).Width / TextRenderer.MeasureText(g, sample, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
    }

    /// <summary>Big Shoulders is much narrower than anything that Windows would take instead.</summary>
    private static bool HeadingFacesInGdi(string sample)
    {
        using var semiBold = UiFonts.Create(TextWeight.HeadingSemiBold, 28, GraphicsUnit.Pixel); using var other = new Font("Segoe UI", 35, FontStyle.Regular, GraphicsUnit.Pixel);
        var limit = Ui.Measure(sample, other).Width * 0.85;
        return Ui.Measure(sample, UiFonts.Pixels(TextWeight.Heading, 28)).Width < limit && Ui.Measure(sample, semiBold).Width < limit;
    }
    private static bool LineAndRing(Font font)
    {
        var line = Ui.Measure("Å", font);
        using var image = new Bitmap(line.Width + 20, line.Height * 3);
        using (var g = Graphics.FromImage(image)) { g.Clear(Color.White); Ui.DrawParagraph(g, "Å", font, new(10, line.Height, line.Width + 1, line.Height), Color.Black); }
        var inked = Enumerable.Range(0, image.Height).Count(y => Enumerable.Range(0, image.Width).Any(x => image.GetPixel(x, y).R < 250));
        // GDI cuts letters at the height that the font file states, so the whole letter is measured from its outline.
        using var outline = new System.Drawing.Drawing2D.GraphicsPath();
        outline.AddString("Å", font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericTypographic);
        return line.Height <= font.Size * 1.32 && inked >= outline.GetBounds().Height * 0.97;
    }

    /// <summary>The lowest inked row of each group of columns, from left to right. The ground is the color in the given point.</summary>
    private static int[] LowestInk(Bitmap picture, Point ground)
    {
        var plain = picture.GetPixel(ground.X, ground.Y); var found = new List<int>(); var inside = false;
        bool Inked(int x, int y) { var c = picture.GetPixel(x, y); return Math.Abs(c.R - plain.R) + Math.Abs(c.G - plain.G) + Math.Abs(c.B - plain.B) > 200; }
        for (var x = ground.X; x < picture.Width; x++)
        {
            var low = Enumerable.Range(0, picture.Height).LastOrDefault(y => Inked(x, y), -1);
            if (low >= 0 && inside) found[^1] = Math.Max(found[^1], low);
            else if (low >= 0) found.Add(low);
            inside = low >= 0;
        }
        return [.. found];
    }

    /// <summary>A small text beside a heading stands on the same line as the heading, also when their sizes differ a lot.</summary>
    private static void CheckSharedLine()
    {
        var faults = AtScales(scale =>
        {
            using var toggle = new SectionToggle("H") { Summary = "H" }; using var stand = new Stand(toggle); toggle.Size = toggle.GetPreferredSize(Size.Empty);
            using var picture = Picture(toggle); var low = LowestInk(picture, new(1, 1));
            return low.Length == 3 && low[1] == low[2] ? [] : [$"rader {string.Join(" ", low)}"];
        });
        Record("The summary of a closed section stands on the line of its heading" + Told(faults), faults.Length == 0);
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
                ("yellow", p.AccentText, p.Accent), ("yellow hover", p.AccentText, p.AccentHover), ("yellow pressed", p.AccentText, p.AccentPressed), ("danger button", p.DangerText, p.Danger), ("danger hover", p.DangerText, p.DangerHover), ("danger pressed", p.DangerText, p.DangerPressed), ("danger text", p.Danger, p.Surface),
                ("danger text on background", p.Danger, p.Background), ("band", p.BandText, p.Band), ("here", p.HereText, p.Here),
                ("quiet band", p.Quiet.BandText, p.Quiet.Band), ("quiet band hover", p.Quiet.BandText, Palette.Mix(p.Quiet.Band, p.Quiet.BandText, 0.1)), ("quiet here", p.Quiet.HereText, p.Quiet.Here), ("stage", p.StageText, p.Stage),
            };
            var low = pairs.Where(pair => Contrast(pair.Ink, pair.Ground) < 4.5).Select(pair => $"{pair.Name} {Contrast(pair.Ink, pair.Ground):0.00}").ToArray();
            Record($"Text has at least 4.5:1 contrast in {choice}{(low.Length > 0 ? ": " + string.Join(", ", low) : "")}", low.Length == 0);
            Record($"Control outlines and focus have at least 3:1 contrast in {choice}", Contrast(p.ControlBorder, p.Surface) >= 3 && Contrast(p.FocusOuter, p.Background) >= 3 && Contrast(p.FocusOuter, p.Surface) >= 3);
            Record($"A chosen box has an outline of at least 3:1 in {choice}", Contrast(p.AccentEdge, p.Surface) >= 3);
            Record($"A pressed danger button differs from one under the pointer in {choice}", p.Contrast || p.DangerPressed != p.DangerHover && p.DangerPressed != p.Danger);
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

    /// <summary>The middle of the ink in a part of a picture, as pixels below the middle of the picture. The first pixel tells the ground.</summary>
    private static double InkOffset(Bitmap picture, int left, int right)
    {
        var ground = picture.GetPixel(0, 0);
        var rows = Enumerable.Range(0, picture.Height).Where(y => Enumerable.Range(left, Math.Min(right, picture.Width) - left).Any(x => Contrast(picture.GetPixel(x, y), ground) > 2)).ToArray();
        return rows.Length == 0 ? double.NaN : (rows[0] + rows[^1] + 1 - picture.Height) / 2d;
    }
    private static Bitmap Picture(Control control) { var picture = new Bitmap(control.Width, control.Height); control.DrawToBitmap(picture, new(Point.Empty, control.Size)); return picture; }
    /// <summary>Runs the same check at the four scales and gives back what failed.</summary>
    private static string[] AtScales(Func<int, IEnumerable<string>> check) => [.. new[] { 100, 125, 150, 200 }.SelectMany(scale =>
    {
        Ui.DpiOverride = 96 * scale / 100;
        try { return check(scale).Select(fault => $"{scale} %: {fault}").ToArray(); }
        finally { Ui.DpiOverride = null; }
    })];
    private static string Told(string[] faults) => faults.Length > 0 ? ": " + string.Join("; ", faults.Take(6)) : "";

    private static void CheckTextPlace()
    {
        CheckSharedLine();
        static double Place(Font font, int height, bool shared)
        {
            using var picture = new Bitmap(120, height); using var g = Graphics.FromImage(picture); g.Clear(Color.White);
            if (shared) Ui.DrawText(g, "H", font, new(10, 0, 110, height), Color.Black);
            else TextRenderer.DrawText(g, "H", font, new Rectangle(10, UiFonts.DropOf(font), 110, height), Color.Black, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            return InkOffset(picture, 0, 120);
        }
        var low = AtScales(scale => from size in Enumerable.Range(9, 20) from weight in Enum.GetValues<TextWeight>() from height in new[] { 44, 45 }
            let place = Place(UiFonts.Pixels(weight, size * scale / 100), height * scale / 100, true) where !(Math.Abs(place) <= 0.5) select $"{size} px {weight} {place:+0.0;-0.0}");
        Record("The middle of the capitals meets the middle of the row from 9 to 28 px at 100 to 200 %" + Told(low), low.Length == 0);
        var others = new[] { "Segoe UI", "Georgia", "Verdana", "Consolas", "Times New Roman", "Calibri" }.SelectMany(name => Enumerable.Range(9, 48).Select(size =>
        {
            using var font = new Font(name, size, GraphicsUnit.Pixel); var place = Place(font, 120, false);
            return Math.Abs(place) <= 0.5 ? "" : $"{name} {size} px {place:+0.0;-0.0}";
        })).Where(fault => fault.Length > 0).ToArray();
        Record("The same holds for a typeface with other measures" + Told(others), others.Length == 0);
    }

    private static void CheckStatusRow()
    {
        var apart = AtScales(scale =>
        {
            using var status = new UiStatus(); status.Show("H", StatusKind.Info); using var stand = new Stand(status); status.Size = status.GetPreferredSize(Size.Empty);
            using var picture = Picture(status); var edge = 24 * scale / 100;
            double icon = InkOffset(picture, 0, edge), text = InkOffset(picture, edge, picture.Width);
            return Math.Abs(icon - text) <= 1 ? [] : [$"ikon {icon:0.0}, text {text:0.0}"];
        });
        Record("The icon of a message stands beside the capitals of its first line" + Told(apart), apart.Length == 0);
    }

    private static void CheckWaiting()
    {
        using var status = new UiStatus(); using var progress = new UiProgress { Value = null, Size = new(400, 12) }; using var stand = new Stand(status, progress);
        var may = SystemInformation.UIEffectsEnabled;
        status.Show("Kontrollerar inspelningen", StatusKind.Busy); var turning = status.Spinning;
        status.Visible = false; var hidden = status.Spinning; status.Visible = true; var back = status.Spinning;
        status.Show("Klar", StatusKind.Done);
        Record("The ring of a message turns only while work is shown", turning == may && !hidden && back == may && !status.Spinning);

        var bar = new Rectangle(0, 0, 400, 12);
        var parts = Enumerable.Range(0, 188).Select(i => progress.Part(bar, i * 0.015)).ToArray();
        Record("The moving part of a progress bar keeps its length and stays inside the bar", parts.All(part => part.Width == 136 && part.Left >= 0 && part.Right <= 400));
        Record("The moving part goes from edge to edge in steps of at most 5 px", parts.Zip(parts.Skip(1)).All(pair => Math.Abs(pair.Second.Left - pair.First.Left) <= 5) && (!may || parts.Min(part => part.Left) == 0 && parts.Max(part => part.Right) == 400));
        progress.Value = 0.25;
        Record("A known share fills the bar from the left", progress.Part(bar, 0.7) == new Rectangle(0, 0, 100, 12));
    }

    private static void CheckKeyCapAndChoiceBox()
    {
        static (Color Edge, Color Ground) Cap(Palette? forced, ThemeChoice theme)
        {
            Palette.Forced = forced;
            try
            {
                using var button = new UiButton(); using var stand = new Stand(button); Palette.Apply(stand, theme); var p = ((IThemed)button).Colors;
                using var picture = new Bitmap(60, 40); using var g = Graphics.FromImage(picture); g.Clear(p.Surface);
                KeyCap.Draw(g, button, "K", new(10, 8, 24, 24), p.Foreground);
                return (picture.GetPixel(10, 20), p.Surface);
            }
            finally { Palette.Forced = null; }
        }
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            var (edge, ground) = Cap(null, theme); var ratio = Contrast(edge, ground);
            Record($"The outline of a key is quieter than its text in {theme} and keeps 3:1", SystemInformation.HighContrast || ratio is >= 3 and < 8);
        }
        Record("The outline of a key has full color in a contrast theme", Cap(ContrastTheme(true), ThemeChoice.Light).Edge.ToArgb() == Color.White.ToArgb());

        var light = Palette.For(ThemeChoice.Light);
        using var box = new UiComboBox { Size = new(200, 44) }; using var onBand = Ui.Role(new UiComboBox { Size = new(200, 44) }, UiRole.Band);
        box.Items.Add("Följ systemet"); onBand.Items.Add("Följ systemet"); using var window = new Stand(box, onBand);
        (Color Fill, Color Edge) Look(UiComboBox of) { using var picture = Picture(of); return (picture.GetPixel(5, 22), picture.GetPixel(100, 0)); }
        bool Shows(UiComboBox of, Color fill, Color edge) => Look(of) == (Color.FromArgb(fill.ToArgb()), Color.FromArgb(edge.ToArgb()));
        var rest = Shows(box, light.Surface, light.ControlBorder) && Shows(onBand, light.Band, Palette.Mix(light.BandText, light.Band, 0.4));
        MouseMove(box, new(20, 20), false); var lit = Shows(box, light.Sunken, light.Foreground);
        MouseMove(onBand, new(20, 20), false); var litBand = Shows(onBand, Palette.Mix(light.Band, light.BandText, 0.1), light.BandText);
        Native.SendMessage(box.Handle, 0x02A3, 0, 0); Native.SendMessage(onBand.Handle, 0x02A3, 0, 0);
        Record("A choice box answers the pointer with its surface and outline, also on the band", SystemInformation.HighContrast || rest && lit && litBand && Shows(box, light.Surface, light.ControlBorder));
        Record("The outline of a choice box on the band keeps 3:1 at rest", Contrast(Palette.Mix(light.BandText, light.Band, 0.4), light.Band) >= 3 && Contrast(Palette.Mix(Palette.For(ThemeChoice.Dark).BandText, Palette.For(ThemeChoice.Dark).Band, 0.4), Palette.For(ThemeChoice.Dark).Band) >= 3);
    }

    private static void CheckListRows()
    {
        using var still = new Bitmap(1920, 1080); using (var g = Graphics.FromImage(still)) g.Clear(Color.White);
        using var list = new UiList { Size = new(300, 200) }; using var pictures = new UiCheckList { Thumbnails = true, Size = new(300, 200) }; using var stand = new Stand(list, pictures);
        list.Items.AddRange([new UiListRow("Bild 1", "4,20 s"), new UiListRow("Bild 2", "12,80 s"), new UiListRow("Bild 3", "31,50 s")]); pictures.Items.Add(new UiListRow("Bild 1", "4,20 s", still)); list.SelectedIndex = 1;
        var p = list.Colors;
        Color Pixel(int x, int y) { using var picture = Picture(list); return picture.GetPixel(x, y); }
        bool Is(int y, Color color) => Pixel(290, y).ToArgb() == color.ToArgb();
        Record("Lines divide the rows of a list and none follows the last row", Is(39, p.Border) && Is(119, p.Surface));
        MouseMove(list, new(50, 10), false); var first = list.HotRow == 0 && Is(10, p.Sunken) && Is(50, p.Accent);
        MouseMove(list, new(50, 50), false); var chosen = list.HotRow == 1 && Is(50, p.AccentHover) && Is(10, p.Surface);
        Record("The row under the pointer is marked, also when it is the chosen one", first && chosen);
        MouseMove(list, new(50, 160), false); var below = list.HotRow;
        MouseMove(list, new(50, 90), false); var third = list.HotRow; list.Items.Clear();
        Record("The space below the last row marks nothing and a list that is emptied forgets the row", below == -1 && third == 2 && list.HotRow == -1);
        MouseMove(pictures, new(50, 10), false); var marked = pictures.HotRow == 0; pictures.Enabled = false;
        Record("A list with check boxes marks its row too and stops when it is disabled", marked && pictures.HotRow == -1);

        var dark = AtScales(scale =>
        {
            using var scaled = new UiCheckList { Thumbnails = true, Size = new(300 * scale / 100, 200 * scale / 100) }; using var window = new Stand(scaled);
            scaled.Items.Add(new UiListRow("Bild 1", "4,20 s", still)); using var drawn = Picture(scaled);
            // The picture is white, and so is the row around it. Only the outline of its place is darker, and the ground of the place is black.
            int width = Ui.Scale(scaled, 96), right = scaled.ClientSize.Width - Ui.Scale(scaled, 12);
            var count = (from y in Enumerable.Range(0, Ui.Scale(scaled, 70)) from x in Enumerable.Range(right - width, width) where drawn.GetPixel(x, y).GetBrightness() < p.Border.GetBrightness() - 0.02 select (x, y)).Count();
            return count == 0 ? [] : [$"{count} px"];
        });
        Record("A 16:9 picture fills its place in the row without a dark line" + Told(dark), dark.Length == 0);
    }

    private static void CheckFieldFrame()
    {
        var faults = AtScales(scale =>
        {
            int S(int value) => value * scale / 100;
            using var list = new UiList(); using var rows = new UiField(list, 0) { Size = new(S(200), S(122)) };
            using var words = new TextBox { Text = "18", Font = UiFonts.Pixels(TextWeight.Regular, S(16)) }; using var text = new UiField(words) { Size = new(S(200), S(44)) };
            using var number = new SwedishNumericUpDown { DecimalPlaces = 0, Maximum = 100, Value = 18, Font = UiFonts.Pixels(TextWeight.Regular, S(16)) }; using var digits = new UiField(number) { Size = new(S(200), S(44)) };
            using var stand = new Stand(rows, text, digits); var wrong = new List<string>();
            using var a = Picture(rows); using var b = Picture(text); using var c = Picture(digits); using var g = list.CreateGraphics();
            if (Enumerable.Range(0, S(8)).Any(x => a.GetPixel(x, 0) != b.GetPixel(x, 0))) wrong.Add("hörnen har olika radie");
            if (list.Region is not { } part || part.IsVisible(0, 0, g) || part.IsVisible(list.Width - 1, list.Height - 1, g) || !part.IsVisible(list.Width / 2, 0, g)) wrong.Add("listan sticker ut över hörnet");
            foreach (var (name, picture) in new[] { ("text", b), ("siffror", c) })
                // The middle of the field decides; the frame itself lies outside the columns that are read.
                if (InsideOffset(picture, S(12), S(60), S(4)) is var place && !(Math.Abs(place) <= 1)) wrong.Add($"{name} {place:+0.0;-0.0}");
            return wrong;
        });
        Record("Every field has the same corners, and a list keeps inside them" + Told([.. faults.Where(f => f.Contains("hörn"))]), !faults.Any(f => f.Contains("hörn")));
        Record("Windows' own text stands in the middle of its field, at most 1 px away" + Told([.. faults.Where(f => !f.Contains("hörn"))]), faults.All(f => f.Contains("hörn")));
    }
    /// <summary>As InkOffset, for a picture with a frame around it.</summary>
    private static double InsideOffset(Bitmap picture, int left, int right, int edge)
    {
        using var inside = picture.Clone(new(left, edge, right - left, picture.Height - edge * 2), picture.PixelFormat);
        return InkOffset(inside, 0, inside.Width);
    }

    private static void CheckDisabledField()
    {
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            using var number = new SwedishNumericUpDown { DecimalPlaces = 2, Maximum = 100, Value = 18 }; using var field = new UiField(number) { Size = new(260, 44) }; field.Attach("Nu", () => { }, "Hämta tiden från bildrutan");
            using var code = new TextBox { UseSystemPasswordChar = true, Text = "test", Enabled = false }; using var hidden = new UiField(code) { Size = new(260, 44) };
            using var stand = new Stand(field, hidden); Palette.Apply(stand, theme); var p = field.Colors; using var g = number.CreateGraphics();
            var divider = field.Controls.OfType<UiButton>().First().Left - 1;
            Color Line() { using var picture = Picture(field); return picture.GetPixel(divider, 22); }
            var open = number.Region is null && Line().ToArgb() == p.ControlBorder.ToArgb();
            field.Enabled = false; var away = number.Region?.IsEmpty(g) == true; var quiet = Line().ToArgb() == p.Border.ToArgb();
            // Without the native control only what the field draws itself is left.
            number.Visible = false; using var own = Picture(field); number.Visible = true;
            var strongest = (from y in Enumerable.Range(8, 28) from x in Enumerable.Range(12, 50) select Contrast(own.GetPixel(x, y), p.Sunken)).Max();
            field.Enabled = true;
            Record($"A disabled field draws its value in the color for disabled text in {theme} ({strongest:0.0}:1)", SystemInformation.HighContrast || open && away && number.Region is null && Math.Abs(strongest - Contrast(p.Disabled, p.Sunken)) < 0.6);
            Record($"The line before a button in a field fades with the field in {theme}", SystemInformation.HighContrast || quiet && Line().ToArgb() == p.ControlBorder.ToArgb());
            Record($"A disabled field for a hidden value leaves the drawing to Windows in {theme}", code.Region is null);
        }
    }

    private static void CheckThemeRefresh()
    {
        using var form = new Stand(); var mark = Color.FromArgb(1, 2, 3);
        form.BackColor = mark; Palette.Refresh(form, ThemeChoice.Light); var kept = form.BackColor == mark;
        Palette.Refresh(form, ThemeChoice.Dark); var changed = SystemInformation.HighContrast || form.BackColor == Palette.For(ThemeChoice.Dark).Background;
        form.BackColor = mark;
        try { Palette.Forced = ContrastTheme(true); Palette.Refresh(form, ThemeChoice.Dark); Record("An active window takes its colors again only when they have changed", kept && changed && form.BackColor.ToArgb() == Color.Black.ToArgb()); }
        finally { Palette.Forced = null; }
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
        CheckPointer();
    }

    /// <summary>What can be clicked answers the pointer, and goes back when the pointer leaves.</summary>
    private static void CheckPointer()
    {
        const int leave = 0x02A3;
        Control[] choices = [new UiCheckBox { Text = "Mikrofon" }, new UiCheckBox { Text = "Datorljud", Checked = true }, new UiRadioButton { Text = "Hela skärmen" }, new UiRadioButton { Text = "Område", Checked = true }, new UiSwitch { Text = "Ljud" }, new UiSwitch { Text = "Video", Checked = true }];
        using var danger = new UiButton { Text = "Kasta inspelningen", Role = ButtonRole.Danger, Size = new(220, 44) };
        using var stand = new Stand([.. choices, danger]);
        var deaf = new List<string>();
        foreach (var choice in choices)
        {
            choice.Size = choice.GetPreferredSize(Size.Empty);
            using var rest = Picture(choice); // Windows tells a control that the pointer has left as soon as messages are handled, since the real pointer is elsewhere.
            MouseMove(choice, Center(choice.ClientRectangle), false);
            using var over = Picture(choice); Native.SendMessage(choice.Handle, leave, 0, 0);
            using var left = Picture(choice);
            if (Same(rest, over) || !Same(rest, left)) deaf.Add(choice.Text);
        }
        Record("Boxes, radio buttons and switches answer the pointer" + (deaf.Count > 0 ? ": " + string.Join(", ", deaf) : ""), deaf.Count == 0);
        Color Ground() { using var picture = Picture(danger); return picture.GetPixel(danger.Width / 2, 6); }
        var colors = Palette.For(ThemeChoice.Light); var middle = Center(danger.ClientRectangle);
        var calm = Ground(); MouseMove(danger, middle, false); var hot = Ground(); MouseDown(danger, middle); var pressed = Ground();
        Native.SendMessage(danger.Handle, leave, 0, 0); Native.ReleaseCapture();
        Record("A red button darkens in two steps: under the pointer and pressed", calm.ToArgb() == colors.Danger.ToArgb() && hot.ToArgb() == colors.DangerHover.ToArgb() && pressed.ToArgb() == colors.DangerPressed.ToArgb());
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
