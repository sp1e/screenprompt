using System.Drawing.Imaging;
using ScreenPrompt;
using ScreenPrompt.Media;

// Draws the video review in every state with --video-review and a directory. The recording is a made-up page that ffmpeg turns into a film.
internal static partial class Program
{
    private sealed record ReviewShot(string Name, int Width, int Height, Action<VideoReviewForm> Prepare, bool Empty = false, int Scale = 100, bool Dark = true);

    private static void WriteVideoReview(string directory, string root)
    {
        Directory.CreateDirectory(directory); Directory.CreateDirectory(root);
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var film = DemoFilm(root);
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            new AppSettings { Theme = theme }.Save();
            foreach (var shot in ReviewShots())
            {
                if (theme == ThemeChoice.Dark && !shot.Dark) continue;
                Ui.DpiOverride = shot.Scale == 100 ? null : 96 * shot.Scale / 100;
                try { DrawReview(shot, film, root, Path.Combine(directory, $"video-{shot.Name}-{(theme == ThemeChoice.Dark ? "morkt" : "ljust")}.png")); }
                finally { Ui.DpiOverride = null; }
            }
        }
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark }) DrawReviewQuestions(directory, root, film, theme);
    }

    private static IEnumerable<ReviewShot> ReviewShots()
    {
        static void Tab(VideoReviewForm form, int index) => Field<UiStrip>(form, "tabs").SelectedIndex = index;
        static void Clipped(VideoReviewForm form) { Field<NumericUpDown>(form, "current").Value = 20; Call(form, "BeginPreview"); Finish((Task)Call(form, "WaitForPreviewAsync")!, 60); }
        static void Busy(VideoReviewForm form) { Call(form, "SetBusy", true); Call(form, "SetMessage", "Renderar video för urklipp…", StatusKind.Busy); }
        static void Receipt(VideoReviewForm form) => Call(form, "SetMessage", "Videofilen är kopierad och finns kvar efter stängning. · Videokodare: h264_nvenc.", StatusKind.Done);
        static void Failed(VideoReviewForm form) { Field<ReviewPreview>(form, "preview").ClearImage(); Call(form, "SetMessage", "Bildrutan kunde inte visas. Kontrollera videofilen och att medieverktyget finns tillgängligt.", StatusKind.Error); }
        static void Start(VideoReviewForm form) => Call(form, "SetMessage", "Granska videon. Ctrl+C kopierar den redigerade filen. Ctrl+S sparar projektet.", StatusKind.Plain);
        static void Bottom(VideoReviewForm form) { Start(form); Field<Panel>(form, "scroll").AutoScrollPosition = new(0, 9000); }
        foreach (var (size, width, height) in new[] { ("bred", 1280, 983), ("smal", 640, 1560) })
        {
            yield return new($"{size}-klipp", width, height, Start);
            yield return new($"{size}-tackover", width, height, form => Field<TimelineView>(form, "timeline").Selection = new(TimelinePart.Cover));
            yield return new($"{size}-ljud", width, height, form => Tab(form, 2));
            yield return new($"{size}-exportera", width, height, form => { Tab(form, 3); Receipt(form); });
            yield return new($"{size}-tom", width, height, _ => { }, Empty: true);
            yield return new($"{size}-tom-tackover", width, height, form => Tab(form, 1), Empty: true);
            yield return new($"{size}-bortklippt", width, height, Clipped);
            yield return new($"{size}-upptagen", width, height, Busy);
            yield return new($"{size}-fel", width, height, Failed);
        }
        yield return new("mellan-klipp", 1000, 700, Start);
        yield return new("liten-klipp", 640, 520, Start);
        yield return new("liten-nederst", 640, 520, Bottom);
        yield return new("trimning", 1280, 983, form => { Field<NumericUpDown>(form, "trimStart").Value = 3; Field<NumericUpDown>(form, "trimEnd").Value = 39; Field<TimelineView>(form, "timeline").Selection = new(TimelinePart.Kept); });
        yield return new("intervall", 1280, 983, form => { Field<TimelineView>(form, "timeline").Selection = TimelineSelection.None; Field<NumericUpDown>(form, "rangeStart").Value = 28; Field<NumericUpDown>(form, "rangeEnd").Value = 33; });
        foreach (var scale in new[] { 125, 150, 200 })
        {
            yield return new($"bred-{scale}", 1280, 983, Start, Scale: scale, Dark: false);
            yield return new($"bred-tackover-{scale}", 1280, 983, form => Tab(form, 1), Scale: scale, Dark: false);
            yield return new($"bred-nederst-{scale}", 1280, 983, Bottom, Scale: scale, Dark: false);
            yield return new($"smal-{scale}", 640, 1560, Start, Scale: scale, Dark: false);
            yield return new($"smal-nederst-{scale}", 640, 1560, Bottom, Scale: scale, Dark: false);
        }
    }

    private static VideoProject DemoProject(string film, bool empty) => new()
    {
        SourcePath = film, DurationSeconds = 42, Width = 1280, Height = 720, TrimEnd = 42,
        Cuts = empty ? [] : [new(18, 23.5)], Redactions = empty ? [] : [new(8, 15, 786, 220, 414, 62)], Bookmarks = empty ? [] : [4.2, 12.8, 27.4, 31.5],
        AudioTracks = empty ? [] : [new("microphone", film), new("system", film)],
        SelectedImagePaths = empty ? [] : ["a.png", "b.png", "c.png"],
        Prompt = new() { SelectedImagePaths = empty ? [] : ["a.png", "b.png", "c.png"], Draft = empty ? "" : "Formuläret nollställs." },
    };

    private static void DrawReview(ReviewShot shot, string film, string root, string path)
    {
        // The film lies in the session's folder, as a recording does.
        var session = new WorkSession(Path.Combine(root, "s-" + Guid.NewGuid().ToString("N")[..8]));
        var source = Path.Combine(session.DirectoryPath, "demo-bokning.mp4"); File.Copy(film, source);
        using var form = new VideoReviewForm(DemoProject(source, shot.Empty), session) { DiagnosticMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
        int S(int value) => value * shot.Scale / 100;
        // Windows allows no window higher than the screen, so the largest scales show the upper and the lower half.
        form.MaximumSize = new(6000, 6000); form.RecordRequested = () => { };
        form.Show(); form.ClientSize = new(S(shot.Width), Math.Min(S(shot.Height), Screen.PrimaryScreen!.WorkingArea.Height - S(40)));
        Application.DoEvents();
        if (!shot.Empty)
        {
            Field<HashSet<double>>(form, "openedMarks").UnionWith([4.2, 12.8, 31.5]);
            Call(form, "SyncControls");
            Field<TimelineView>(form, "timeline").Selection = new(TimelinePart.Cut);
            Field<ListBox>(form, "bookmarks").SelectedIndex = 1;
            Finish((Task)Call(form, "WaitForPreviewAsync")!, 60);
        }
        shot.Prepare(form);
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        // DrawToBitmap draws overlapping controls in the wrong order. Windows' own copy of the window shows them as on the screen.
        using (var g = Graphics.FromImage(bitmap))
        {
            var target = g.GetHdc();
            try { Require(PrintWindow(form.Handle, target, 2), "Fönstret kunde inte ritas av."); } finally { g.ReleaseHdc(target); }
        }
        bitmap.Save(path, ImageFormat.Png);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);

    /// <summary>The two questions with the draft's words, drawn from the windows that the review itself opens.</summary>
    private static void DrawReviewQuestions(string directory, string root, string film, ThemeChoice theme)
    {
        new AppSettings { Theme = theme }.Save();
        var ending = theme == ThemeChoice.Dark ? "morkt" : "ljust";
        void Draw(MessageForm message, string name)
        {
            message.Opacity = 0;
            using var bitmap = new Bitmap(message.Width, message.Height); message.DrawToBitmap(bitmap, new(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(directory, $"video-{name}-{ending}.png"), ImageFormat.Png);
            message.Close();
        }
        using var form = OpenReview(DemoProject(film, true), root);
        Modal(() => (DialogResult)Call(form, "AskToSave")!, message => Draw(message, "fraga-osparat"));
        Modal(() => { Set(form, "DiagnosticMode", false); Field<NumericUpDown>(form, "rangeEnd").Value = 0; Call(form, "AddCut"); return DialogResult.OK; }, message => Draw(message, "fraga-intervall"));
        Set(form, "DiagnosticMode", true);
    }

    private static string DemoFilm(string root)
    {
        var film = Path.Combine(root, "film.mp4");
        if (File.Exists(film)) return film;
        var picture = Path.Combine(root, "sida.png");
        using (var bitmap = new Bitmap(1280, 720))
        using (var g = Graphics.FromImage(bitmap))
        using (var title = new Font("Segoe UI", 26, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var text = new Font("Segoe UI", 20, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White); g.FillRectangle(Brushes.WhiteSmoke, 0, 72, 250, 648); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.DrawString("Hamnkontoret", text, Brushes.Black, 80, 22); g.DrawString("Ny bokning", title, Brushes.Black, 300, 100);
            string[] menu = ["Översikt", "Bokningar", "Båtplatser", "Kunder"];
            for (var i = 0; i < menu.Length; i++) g.DrawString(menu[i], text, Brushes.DimGray, 48, 150 + i * 54);
            string[] fields = ["Namn", "E-post", "Ankomst", "Avresa"];
            for (var i = 0; i < fields.Length; i++) { int x = 340 + i % 2 * 446, y = 190 + i / 2 * 110; g.DrawString(fields[i], text, Brushes.DimGray, x, y); g.DrawRectangle(Pens.Silver, x, y + 34, 400, 54); }
            g.FillRectangle(Brushes.SeaGreen, 1066, 610, 130, 46); g.DrawString("Skicka", text, Brushes.White, 1096, 618);
            bitmap.Save(picture, ImageFormat.Png);
        }
        RunFfmpeg("-loop", "1", "-framerate", "5", "-i", picture, "-t", "42", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", film);
        return film;
    }
}
