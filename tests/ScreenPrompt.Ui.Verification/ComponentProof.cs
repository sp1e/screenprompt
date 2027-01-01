using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ScreenPrompt;

/// <summary>Draws every component in light and dark, in the draft's order, with --components and a directory. All content is made up.</summary>
internal static class ComponentProof
{
    private const int Wide = 1440, High = 1990;

    public static void Write(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            foreach (var scale in new[] { 100, 125, 150, 200 })
            {
                if (theme == ThemeChoice.Dark && scale != 100) continue;
                Ui.DpiOverride = scale == 100 ? null : 96 * scale / 100;
                try { Render(new Sheet(scale / 100f), theme, Path.Combine(directory, $"komponenter-{Name(theme)}{(scale == 100 ? "" : "-" + scale)}.png")); }
                finally { Ui.DpiOverride = null; }
            }
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark }) Messages(directory, theme);
    }
    private static string Name(ThemeChoice theme) => theme == ThemeChoice.Dark ? "morkt" : "ljust";

    [DllImport("user32.dll")] private static extern IntPtr GetDCEx(IntPtr window, IntPtr clip, uint flags);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int left, int top, uint operation);

    /// <summary>The surface of a window of our own as Windows shows it. DrawToBitmap paints every child whole, so it misses regions and lets a native field cover what lies above it.</summary>
    internal static Bitmap Surface(Control window)
    {
        const uint withoutChildClipping = 0x2, copy = 0x00CC0020;
        window.Refresh(); Application.DoEvents();
        var bitmap = new Bitmap(window.Width, window.Height); using var g = Graphics.FromImage(bitmap);
        IntPtr to = g.GetHdc(), from = GetDCEx(window.Handle, 0, withoutChildClipping);
        try { if (!BitBlt(to, 0, 0, bitmap.Width, bitmap.Height, from, 0, 0, copy)) throw new InvalidOperationException("Fönstrets yta kunde inte läsas."); }
        finally { ReleaseDC(window.Handle, from); g.ReleaseHdc(to); }
        return bitmap;
    }

    private static void Render(Form form, ThemeChoice theme, string path)
    {
        using (form)
        {
            Palette.Apply(form, theme);
            form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
            form.Show(); Application.DoEvents();
            if (form is Sheet) { using var surface = Surface(form); surface.Save(path, ImageFormat.Png); return; }
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new(Point.Empty, bitmap.Size));
            bitmap.Save(path, ImageFormat.Png);
        }
    }

    private static void Messages(string directory, ThemeChoice theme)
    {
        new AppSettings { Theme = theme }.Save();
        var forms = new (string Name, MessageForm Form)[]
        {
            ("stang-editorn", new(new("Stänga utan att kopiera eller spara bilden?", "Bilden med dina markeringar är inte kopierad eller sparad.") { Title = "Osparade markeringar" },
                new("Fortsätt redigera", DialogResult.No), new MessageChoice("Stäng utan att spara", DialogResult.Yes, ButtonRole.Danger))),
            ("tre-svar", new(new("Vill du spara ett redigerbart projekt innan du stänger?", "Projektet innehåller originalvideo och källjud. En redan kopierad videofil påverkas inte.") { Title = "Osparade redigeringar", Stacked = true },
                new("Fortsätt redigera", DialogResult.Cancel, ButtonRole.Quiet, Hint: "Esc"), new MessageChoice("Spara projektet", DialogResult.Yes, ButtonRole.Primary, UiIcon.Save), new MessageChoice("Stäng utan att spara", DialogResult.No, ButtonRole.DangerText))),
            ("sokvag", new(new("Vill du spara en kopia av inspelningen?", "Inspelningen är klar, men den kunde inte öppnas för granskning. Videon finns här:") { Path = @"C:\Users\demo\.screenprompt\work\session-3f9a1c7e5b2d4860a4c1d9e7f0b38a62\recording.mp4", PathNote = "Mappen rensas automatiskt." },
                new("Spara inte", DialogResult.No), new MessageChoice("Spara en kopia…", DialogResult.Yes, ButtonRole.Primary, UiIcon.Save))),
            ("besked", new(new("Skärmbilden kunde inte tas", "Kontrollera skärmen och försök igen."), new("OK", DialogResult.OK, ButtonRole.Primary))),
        };
        foreach (var (name, form) in forms) { form.DiagnosticMode = true; Render(form, theme, Path.Combine(directory, $"meddelande-{name}-{Name(theme)}.png")); }
    }

    private sealed class Sheet : Form
    {
        private readonly float scale;
        private int S(int value) => (int)(value * scale);

        public Sheet(float scale)
        {
            this.scale = scale;
            // Borderless, so that the picture holds only the components.
            FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None; ClientSize = new(S(Wide), S(High));
            Swatches(); TypeSteps(); Bands(); Buttons(); Fields(); Lists(); Choices(); Strips(); ListsAndStatus(); Icons();
        }
        // A form cannot normally be larger than the screen.
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified) => base.SetBoundsCore(x, y, S(Wide), S(High), specified);
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0024) // WM_GETMINMAXINFO: ptMaxTrackSize.
            {
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 32, S(Wide)); System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 36, S(High));
            }
        }

        private T Put<T>(T control, int x, int y, int width = 0, int height = 0) where T : Control
        {
            control.Dock = DockStyle.None; Controls.Add(control);
            if (width == 0) { var size = control.GetPreferredSize(Size.Empty); control.AutoSize = false; control.Bounds = new(S(x), S(y), size.Width, height == 0 ? size.Height : S(height)); }
            else { control.AutoSize = false; control.Bounds = new(S(x), S(y), S(width), height == 0 ? control.GetPreferredSize(new(S(width), 0)).Height : S(height)); }
            return control;
        }
        private void Say(string text, TextStep step, int x, int y, bool muted = false) => Controls.Add(new Line(text, step, muted) { Location = new(S(x), S(y)) });

        private void Swatches()
        {
            Say("Färger", TextStep.Section22, 32, 36);
            string[] names = ["Mark", "Yta", "Text", "Dämpad text", "Linje", "Kant på kontroller", "Signalgult", "Fara", "Ledband", "Nuvarande stopp", "Videoscen", "Nedsänkt"];
            for (var i = 0; i < names.Length; i++)
            {
                int x = 32 + i % 6 * 150, y = 80 + i / 6 * 100;
                Put(new Swatch(i), x, y, 136, 56); Say(names[i], TextStep.Strong14, x, y + 60);
            }
        }
        private void TypeSteps()
        {
            Say("Typsteg, Big Shoulders och Barlow", TextStep.Section22, 968, 36);
            var steps = new (string, TextStep, string)[] { ("35 / 700", TextStep.Title28, "Vad vill du göra?"), ("28 / 700", TextStep.Section22, "Bilder till prompten"), ("22 / 700", TextStep.Heading18, "Markerade tidpunkter"),
                ("16 / 400", TextStep.Body16, "Videon är klar att granska."), ("16 / 600", TextStep.Strong16, "Ladda ned original"), ("14 / 400", TextStep.Small14, "Ikryssade bilder följer med."), ("13 / 400", TextStep.Small13, "Version 1.24.0 · 00:12,800") };
            var y = 76;
            foreach (var (label, step, text) in steps) { Say(label, TextStep.Small13, 968, y + (step == TextStep.Title28 ? 12 : 4), true); Say(text, step, 1074, y); y += step switch { TextStep.Title28 => 40, TextStep.Section22 => 34, _ => 29 }; }
        }
        private void Bands()
        {
            Say("Ledbandet i två höjder", TextStep.Section22, 32, 306);
            var big = new WayBand { Dock = DockStyle.None, Current = WayStop.Review };
            big.SetStatus(WayStop.Record, "42 s inspelat"); big.SetStatus(WayStop.Review, "3 bilder valda"); big.SetStatus(WayStop.HandOver, "Text klar");
            Put(big, 32, 346, 1376, 64);
            var last = new WayBand { Dock = DockStyle.None, Current = WayStop.HandOver };
            last.SetStatus(WayStop.Record, "42 s inspelat"); last.SetStatus(WayStop.Review, "3 bilder valda"); last.SetStatus(WayStop.HandOver, "Text klar");
            var look = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            look.Controls.Add(Ui.Text("Utseende", margin: new(0, S(10), S(8), 0)));
            var choice = new UiComboBox { Width = S(158), Margin = Padding.Empty }; choice.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]); choice.SelectedIndex = 0; look.Controls.Add(choice);
            last.Trailing = look; Put(last, 32, 424, 904, 64);
            var small = new WayBand { Dock = DockStyle.None, Compact = true, Recording = true }; small.SetStatus(WayStop.Record, "00:27"); Put(small, 968, 424, 440, 44);
            var narrow = new WayBand { Dock = DockStyle.None, Compact = true, Current = WayStop.Review }; narrow.SetStopEnabled(WayStop.HandOver, false); narrow.PreviewFocus = true; Put(narrow, 968, 478, 270, 44);
        }
        private void Buttons()
        {
            Say("Knappar", TextStep.Section22, 32, 520);
            string[] states = ["Vila", "Hover", "Nedtryckt", "Fokus", "Spärrad", "Upptagen"];
            var rows = new (string Name, string Text, ButtonRole Role, UiIcon Icon)[] { ("Primär", "Kopiera prompt", ButtonRole.Primary, UiIcon.Copy), ("Lägets handling", "Ta bild", ButtonRole.Strong, UiIcon.Camera), ("Sekundär", "Ladda ned", ButtonRole.Secondary, UiIcon.Download), ("Tyst", "Avbryt", ButtonRole.Quiet, UiIcon.None), ("Fara", "Rensa arbete", ButtonRole.Danger, UiIcon.Trash) };
            for (var c = 0; c < 6; c++) Say(states[c], TextStep.Strong14, 159 + c * 208, 556, true);
            for (var r = 0; r < rows.Length; r++)
            {
                Say(rows[r].Name, TextStep.Strong14, 32, 592 + r * 54, true);
                for (var c = 0; c < 6; c++)
                    Put(new UiButton { Text = rows[r].Text, Role = rows[r].Role, Icon = rows[r].Icon, Enabled = c != 4, Busy = c == 5, Preview = c switch { 1 => UiButton.PreviewState.Hover, 2 => UiButton.PreviewState.Pressed, 3 => UiButton.PreviewState.Focus, _ => UiButton.PreviewState.None } }, 159 + c * 208, 582 + r * 54);
            }
            const int y = 860;
            Put(new UiButton { Text = "Vidare till prompten", Role = ButtonRole.Primary, Large = true, Icon = UiIcon.ArrowRight, IconAfterText = true }, 32, y - 6);
            Put(new UiButton { Text = "Spela", Icon = UiIcon.Play, Hint = "K" }, 304, y);
            Put(new UiButton { Text = "Öppna bild", Icon = UiIcon.Image, Compact = true }, 456, y + 4);
            Put(new UiButton { AccessibleName = "Ångra", Icon = UiIcon.Undo }, 600, y);
            Put(new UiButton { Text = "Ritläge", Icon = UiIcon.Pen, Toggled = false }, 660, y);
            Put(new UiButton { Text = "Ritläge", Icon = UiIcon.Pen, Toggled = true }, 790, y);
            Put(new UiButton { Text = "Ta bort", Icon = UiIcon.Trash, Role = ButtonRole.DangerText }, 920, y);
        }
        private void Fields()
        {
            Say("Fält", TextStep.Section22, 32, 936);
            var font = UiFonts.Pixels(TextWeight.Regular, S(16)); // Windows scales the font of a native field on a real screen.
            SwedishNumericUpDown Number(decimal value) => new() { DecimalPlaces = 2, Maximum = 100, Value = value, Font = font };
            Say("Från (s)", TextStep.Strong14, 32, 972); var from = new UiField(Number(18)); from.Attach("Nu", () => { }, "Hämta tiden från bildrutan"); Put(from, 32, 994, 210, 44);
            Say("Fokus", TextStep.Strong14, 256, 972); Put(new UiField(Number(23.5m)) { PreviewFocus = true }, 256, 994, 208, 44);
            Say("Fel", TextStep.Strong14, 32, 1048); Put(new UiField(Number(50)) { Error = true }, 32, 1070, 210, 44);
            Say("Spärrat", TextStep.Strong14, 256, 1048); var off = new UiField(Number(12.8m)) { Enabled = false }; off.Attach("Nu", () => { }, "Hämta tiden från bildrutan"); Put(off, 256, 1070, 208, 44);
            Say("Text till textverktyget", TextStep.Strong14, 32, 1124); Put(new UiField(new TextBox { Text = "Bokningen är bekräftad och går ut", Font = font }), 32, 1146, 432, 44);
            Say("Skrivskyddat", TextStep.Strong14, 32, 1200);
            Put(Ui.Framed(new TextBox { Font = font, Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Text = "Här är listan med bokningar. Jag klickar på Ny bokning och fyller i formuläret." }, 12, UiRole.Sunken), 32, 1222, 432, 98);
        }
        private void Lists()
        {
            Say("Listruta och reglage", TextStep.Section22, 504, 936);
            UiComboBox Theme(bool focus, bool hover = false) { var box = new UiComboBox { PreviewFocus = focus, PreviewHover = hover }; box.Items.AddRange(["Följ systemet", "Ljust", "Mörkt"]); box.SelectedIndex = 0; return box; }
            Say("Stängd", TextStep.Strong14, 504, 972); Put(Theme(false), 504, 994, 208); Say("Hover", TextStep.Strong14, 728, 972); Put(Theme(false, true), 728, 994, 208);
            Say("Fokus", TextStep.Strong14, 504, 1048); Put(Theme(true), 504, 1070, 432);
            Say("Linjetjocklek, 4", TextStep.Strong14, 504, 1124); Put(new UiSlider { Maximum = 24, Value = 3 }, 504, 1146, 432, 32);
            Say("Med fokus", TextStep.Strong14, 504, 1190); Put(new UiSlider { Maximum = 24, Value = 12, PreviewFocus = true }, 504, 1212, 432, 32);
        }
        private void Choices()
        {
            Say("Kryss, radio, växel", TextStep.Section22, 976, 936);
            Put(new UiCheckBox { Text = "Ikryssad", Checked = true }, 971, 972); Put(new UiCheckBox { Text = "Tom" }, 1193, 972);
            Put(new UiCheckBox { Text = "Spärrad", Checked = true, Enabled = false }, 971, 1008); Put(new UiCheckBox { Text = "Fokus", Checked = true, PreviewFocus = true }, 1193, 1008);
            var radios = new Panel(); Controls.Add(radios); radios.Bounds = new(S(971), S(1044), S(440), S(36));
            foreach (var (text, on, x) in new[] { ("Vald", true, 0), ("Ej vald", false, 222) }) { var radio = new UiRadioButton { Text = text, Checked = on, Location = new(S(x), 0) }; radios.Controls.Add(radio); radio.Size = radio.GetPreferredSize(Size.Empty); }
            Put(new UiSwitch { Text = "Mikrofon", Checked = true }, 971, 1092); Put(new UiSwitch { Text = "Datorljud" }, 1193, 1092);
            Put(new UiStrip(StripStyle.Segments, new StripItem("Svart ruta", UiIcon.Cover), new StripItem("Färgad ram", UiIcon.Frame)), 976, 1146, 432);
            Put(new UiStrip(StripStyle.Segments, new StripItem("Svart ruta", UiIcon.Cover), new StripItem("Färgad ram", UiIcon.Frame)) { PreviewFocus = true }, 976, 1206, 432);
        }
        private void Strips()
        {
            Say("Flikar, verktyg och tidslinje", TextStep.Section22, 32, 1346);
            Put(new UiStrip(StripStyle.Tabs, new("Bild", UiIcon.Image), new("Klipp", UiIcon.Scissors, 1), new("Täck över", UiIcon.Cover, 1), new("Beskär", UiIcon.Crop), new("Exportera", UiIcon.Download)) { SelectedIndex = 1 }, 32, 1386, 936);
            Put(new UiStrip(StripStyle.Tools, new("Penna", UiIcon.Pen), new("Ellips", UiIcon.Ellipse), new("Rektangel", UiIcon.Rect), new("Pil", UiIcon.Arrow), new("Svart övertäckning", UiIcon.Cover), new("Text", UiIcon.Text)) { SelectedIndex = 3 }, 32, 1446, 936);
            var line = Line(); line.Position = 12.8; line.Selection = new(TimelinePart.Mark, 1); Put(line, 32, 1504, 936, 120);
            var chosen = Line(); chosen.Position = 5; chosen.Kept = new(2, 40); chosen.Selection = new(TimelinePart.Cut, 0); chosen.PreviewFocus = true; Put(chosen, 32, 1634, 936, 120);
        }
        private static TimelineView Line()
        {
            var line = new TimelineView { Duration = 42 };
            line.SetMarks([new(4.2), new(12.8), new(27.4, false), new(31.5)]); line.SetCuts([new(18, 23.5)]); line.SetCovers([new(8, 15), new(27, 33, true)]);
            return line;
        }
        private void ListsAndStatus()
        {
            Say("Lista, förlopp, status", TextStep.Section22, 1008, 1346);
            var list = new UiList { SelectedIndex = -1 }; list.Items.AddRange([new UiListRow("Bild 1", "4,20 s"), new UiListRow("Bild 2", "12,80 s"), new UiListRow("Bild 3", "31,50 s")]); list.SelectedIndex = 1;
            Put(new UiField(list, 0), 1008, 1386, 400, 122);
            var pictures = new UiCheckList { Thumbnails = true };
            foreach (var (title, time) in new[] { ("Bild 1", "4,20 s"), ("Bild 2", "12,80 s") }) pictures.Items.Add(new UiListRow(title, time, Picture()), true);
            pictures.SetItemChecked(1, false);
            Put(new UiField(pictures, 0), 1008, 1518, 400, 142);
            Say("Exporterar", TextStep.Strong14, 1008, 1668); Put(new UiProgress { Value = 0.62 }, 1008, 1692, 400, 12); Put(new UiProgress { Value = null }, 1008, 1712, 400, 12);
            var y = 1736;
            foreach (var (text, kind) in new[] { ("Ditt aktuella promptutkast är kopierat.", StatusKind.Done), ("Kontrollerar inspelningen…", StatusKind.Busy), ("Ange ett intervall inom videon, med slut efter start.", StatusKind.Error) }) { var status = new UiStatus(); status.Show(text, kind); Put(status, 1008, y, 400); y += 28; }
        }
        private static Bitmap Picture()
        {
            var image = new Bitmap(192, 108); using var g = Graphics.FromImage(image);
            g.Clear(Color.White); g.FillRectangle(Brushes.SteelBlue, 0, 0, 192, 20); g.FillRectangle(Brushes.LightGray, 16, 36, 110, 8); g.FillRectangle(Brushes.LightGray, 16, 54, 150, 8); return image;
        }
        private void Icons()
        {
            Say("Ikoner", TextStep.Section22, 32, 1770);
            var icons = Enum.GetValues<UiIcon>().Skip(1).ToArray();
            for (var i = 0; i < icons.Length; i++) Controls.Add(new Glyph(icons[i]) { Bounds = new(S(32 + i % 20 * 46), S(1812 + i / 20 * 46), S(24), S(24)) });
            for (int i = 0, x = 1008; i < AppIcon.Sizes.Length - 1; i++) { Controls.Add(new PictureBox { Image = AppIcon.Draw(AppIcon.Sizes[i]), SizeMode = PictureBoxSizeMode.AutoSize, Location = new(S(x), S(1850)) }); x += AppIcon.Sizes[i] + 16; }
        }
    }

    private sealed class Line : Control
    {
        private readonly TextStep step; private readonly bool muted;
        public Line(string text, TextStep step, bool muted) { this.step = step; this.muted = muted; Text = text; var size = Ui.Measure(text, Ui.FontFor(this, step)); Size = new(size.Width + 4, size.Height); }
        protected override void OnPaint(PaintEventArgs e) => Ui.DrawText(e.Graphics, Text, Ui.FontFor(this, step), ClientRectangle, muted ? Palette.For(BackColor.GetBrightness() < 0.5 ? ThemeChoice.Dark : ThemeChoice.Light).Muted : ForeColor);
    }
    private sealed class Glyph(UiIcon icon) : Control { protected override void OnPaint(PaintEventArgs e) => UiIcons.Draw(e.Graphics, icon, ClientRectangle, ForeColor); }
    private sealed class Swatch(int index) : Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Palette.For(BackColor.GetBrightness() < 0.5 ? ThemeChoice.Dark : ThemeChoice.Light);
            Color[] colors = [p.Background, p.Surface, p.Foreground, p.Muted, p.Border, p.ControlBorder, p.Accent, p.Danger, p.Band, p.Here, p.Stage, p.Sunken];
            Ui.DrawBox(e.Graphics, ClientRectangle, Ui.Scale(this, 3), colors[index], p.Border, 1);
        }
    }
}
