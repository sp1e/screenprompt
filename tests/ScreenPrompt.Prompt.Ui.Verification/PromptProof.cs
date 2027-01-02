using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using ScreenPrompt;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

/// <summary>Draws the prompt review, the image editor and the dialogs in every state with --proof and a directory. All content is made up,
/// nothing is copied and no service is called.</summary>
internal static class PromptProof
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Words = "Visa felmeddelandet bredvid fältet. När man sparar utan namn visas felet högst upp på sidan. Det ska stå vid fältet Namn i stället, med samma text.";
    private const string Draft = "Ändra formuläret Ny kund så att felen syns där de uppstår.\r\n\r\n1. Visa felmeddelandet bredvid fältet, i rött, under rutan.\r\n2. Flytta fokus till det första fältet med fel.\r\n3. Behåll det som användaren redan har skrivit.\r\n\r\nBild 1 visar felet i dag. Bild 2 visar vilket fält det gäller. Bild 3 visar knappen Spara.";

    public static void Write(string directory, string work)
    {
        Directory.CreateDirectory(directory);
        var pictures = Pictures(work, 3);
        foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
        {
            var name = theme == ThemeChoice.Dark ? "morkt" : "ljust";
            new AppSettings { Theme = theme }.Save();
            foreach (var (state, prepare) in States())
                foreach (var narrow in new[] { false, true })
                    Prompt(Path.Combine(directory, $"prompt-{(narrow ? "smal" : "bred")}-{state}-{name}.png"), work, pictures, prepare, narrow ? new(640, 1180) : default);
            Windows(directory, name, "");
        }
        new AppSettings { Theme = ThemeChoice.Light }.Save();
        Prompt(Path.Combine(directory, "prompt-bred-atta-bilder.png"), work, Pictures(work, 8), States()[0].Prepare, default);
        Prompt(Path.Combine(directory, "prompt-smal-atta-bilder.png"), work, Pictures(work, 8), States()[0].Prepare, new(640, 1180));
        Prompt(Path.Combine(directory, "prompt-minst.png"), work, pictures, States()[1].Prepare, new(640, 480));
        Prompt(Path.Combine(directory, "prompt-bred-lag.png"), work, pictures, States()[1].Prepare, new(960, 560));
        foreach (var scale in new[] { 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                Prompt(Path.Combine(directory, $"prompt-bred-{scale}.png"), work, pictures, States()[0].Prepare, default);
                Prompt(Path.Combine(directory, $"prompt-smal-{scale}.png"), work, pictures, States()[1].Prepare, new(640, 680));
                Windows(directory, "ljust", "-" + scale);
            }
            finally { Ui.DpiOverride = null; }
        }
    }

    private static (string Name, Action<PromptReviewForm, VideoProject> Prepare)[] States() =>
    [
        ("klar", (_, _) => { }),
        ("extern", (form, _) =>
        {
            Named<ComboBox>(form, "provider").SelectedIndex = 1;
            Status(form, "Extern tjänst konfigurerad. Godkänn ljudöverföring före varje jobb.", StatusKind.Info);
        }),
        ("modell-saknas", (form, project) =>
        {
            project.Prompt.OriginalTranscript = null; project.Prompt.Draft = "";
            // Without the injected transcriber, as in the app.
            typeof(PromptReviewForm).GetField("injectedTranscriber", Hidden)!.SetValue(form, false);
            Model(form, false); form.RefreshImages();
            Status(form, "Installera den lokala modellen först. Transkriberingen behöver sedan inget nätverk.", StatusKind.Info);
        }),
        ("inaktuellt", (form, project) => { project.Cuts.Add(new(4, 9)); form.RefreshSources(); }),
        ("tackning-saknas", (form, project) => { project.Redactions.Add(new(7, 10, 300, 250, 460, 80)); form.RefreshImages(); }),
        ("transkriberar", (form, _) => { Named<Button>(form, "transcribe").PerformClick(); Status(form, "Transkriberar ljudet lokalt. Inget skickas från datorn.", StatusKind.Busy); }),
        ("fel", (form, _) => Status(form, "Transkriberingen misslyckades. Föregående transkript och prompt finns kvar. Kontrollera källjud, modell och tjänsteinställningar.", StatusKind.Error)),
    ];

    private static void Status(PromptReviewForm form, string text, StatusKind kind) => Named<UiStatus>(form, "jobStatus").Show(text, kind);
    public static void Model(PromptReviewForm form, bool installed)
    {
        typeof(PromptReviewForm).GetField("modelInstalled", Hidden)!.SetValue(form, installed);
        typeof(PromptReviewForm).GetMethod("UpdateControls", Hidden)!.Invoke(form, null);
    }
    public static T Named<T>(Control parent, string name) where T : Control => parent.Controls.Find(name, true).OfType<T>().Single();

    private static void Prompt(string path, string work, IReadOnlyList<string> pictures, Action<PromptReviewForm, VideoProject> prepare, Size size)
    {
        var project = new VideoProject { SourcePath = Path.Combine(work, "synthetic-only.mp4"), DurationSeconds = 42, Width = 1280, Height = 720, TrimEnd = 42, SelectedImagePaths = [.. pictures] };
        project.TakenPictures = [.. pictures.Select((picture, index) => index % 3 == 2 ? TakenPicture.FromRecording(4 + 4 * index, picture)
            : TakenPicture.FromVideo(project, 4 + 4 * index, picture) with { Marked = index % 3 == 0 })];
        project.Prompt.SelectedImagePaths = [.. pictures.Take(3)];
        project.Prompt.Draft = Draft;
        project.Prompt.OriginalTranscript = new TranscriptDocument(Words, [new(0, 1, Words)], "sv", "whisper.cpp base", new('A', 64), new('B', 64), ["microphone"], MediaEngine.GetTranscriptionFingerprint(project), DateTimeOffset.UtcNow);
        using var form = new PromptReviewForm(new EditedProject(project), work, async (_, _, _, _, _, _, token) => { await Task.Delay(Timeout.Infinite, token); throw new OperationCanceledException(token); }) { DiagnosticMode = true };
        Model(form, true);
        form.RecordRequested += (_, _) => { };
        form.ReviewRequested += (_, _) => { };
        if (!size.IsEmpty) form.ClientSize = new(Ui.Scale(form, size.Width), Math.Min(Ui.Scale(form, size.Height), 1500));
        Show(form);
        prepare(form, project);
        Pump(form.ThumbnailsRead);
        Save(form, path);
        Pump(form.CloseForParentAsync());
    }

    private static void Windows(string directory, string name, string suffix)
    {
        using (var editor = Editor())
        {
            Show(editor); Save(editor, Path.Combine(directory, $"editor-{name}{suffix}.png"));
            editor.ClientSize = new(Ui.Scale(editor, 640), Ui.Scale(editor, 500)); Application.DoEvents();
            Save(editor, Path.Combine(directory, $"editor-smal-{name}{suffix}.png"));
            PromptWindowChecks.Key(editor, Keys.D7); Application.DoEvents();
            Save(editor, Path.Combine(directory, $"editor-sudda-{name}{suffix}.png"));
            typeof(EditorForm).GetMethod("MarkDelivered", Hidden)!.Invoke(editor, ["Kopierad", "Kopierad. Klistra in med Ctrl+V."]); Application.DoEvents();
            Save(editor, Path.Combine(directory, $"editor-kopierad-{name}{suffix}.png"));
        }
        using (var text = TextWindow(300))
        {
            Show(text);
            NativeMethods.Insert(Input(text), string.Concat(Enumerable.Repeat("Säg vilket fält som är fel. ", 12)));
            Save(text, Path.Combine(directory, $"text-{name}{suffix}.png"));
        }
        using (var external = new TranscriptionServices.ExternalSettingsForm { DiagnosticMode = true })
        {
            Show(external); Save(external, Path.Combine(directory, $"extern-{name}{suffix}.png"));
            typeof(TranscriptionServices.ExternalSettingsForm).GetMethod("ShowFailure", Hidden)!.Invoke(external, null);
            Save(external, Path.Combine(directory, $"extern-fel-{name}{suffix}.png"));
        }
    }

    public static EditorForm Editor()
    {
        var document = new AnnotationDocument(Picture(1280, 720, 1));
        var editor = new EditorForm(document) { DiagnosticMode = true };
        document.Add(new(AnnotationTool.Rectangle, [new(300, 250), new(760, 330)], Color.FromArgb(219, 47, 67)));
        document.Add(new(AnnotationTool.Arrow, [new(980, 520), new(780, 330)], Color.FromArgb(219, 47, 67)));
        document.Add(new(AnnotationTool.Cover, [new(300, 420), new(620, 470)], Color.Black));
        for (var i = 0; i < 3; i++) typeof(EditorForm).GetMethod("MarkEdited", Hidden)!.Invoke(editor, null);
        editor.RecordRequested += (_, _) => { };
        return editor;
    }
    public static TextDialog TextWindow(int limit) => (TextDialog)typeof(TextDialog).GetConstructors(Hidden).Single().Invoke(["Lägg till text", "Skriv texten som ska stå i bilden.", "Lägg till", "", limit]);
    public static TextBox Input(TextDialog dialog) => (TextBox)typeof(TextDialog).GetField("input", Hidden)!.GetValue(dialog)!;

    public static T Show<T>(T form) where T : Form
    {
        if (form is PromptScaledForm window) window.DiagnosticMode = true;
        form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
        form.Show(); Application.DoEvents();
        return form;
    }
    private static void Save(Form form, string path)
    {
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new(Point.Empty, bitmap.Size));
        bitmap.Save(path, ImageFormat.Png);
    }
    public static void Pump(Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted) { if (watch.Elapsed.TotalSeconds > 20) throw new TimeoutException("Bilderna blev inte klara."); Application.DoEvents(); Thread.Sleep(5); }
        task.GetAwaiter().GetResult(); Application.DoEvents();
    }

    public static string[] Pictures(string work, int count) => [.. Enumerable.Range(1, count).Select(number =>
    {
        var path = Path.Combine(work, $"{(number == 1 ? "annotated" : number == 2 ? "frame" : "selected")}-prov-{number}.png");
        if (File.Exists(path)) return path;
        using var picture = Picture(1280, 720, number);
        picture.Save(path, ImageFormat.Png);
        return path;
    })];

    // A made-up form page, so that the pictures look like real screenshots.
    private static Bitmap Picture(int width, int height, int number)
    {
        var picture = new Bitmap(width, height);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(244, 246, 248));
        g.FillRectangle(Brushes.White, 220, 80, 840, 560);
        using var bold = new Font("Segoe UI", 28, FontStyle.Bold, GraphicsUnit.Pixel);
        using var plain = new Font("Segoe UI", 20, GraphicsUnit.Pixel);
        g.DrawString("Ny kund", bold, Brushes.Black, 300, 120);
        string[] labels = ["Namn", "E-post", "Telefon"];
        for (var i = 0; i < labels.Length; i++)
        {
            g.DrawString(labels[i], plain, Brushes.DimGray, 300, 190 + i * 100);
            g.DrawRectangle(Pens.Gray, 300, 222 + i * 100, 460, 48);
        }
        g.FillRectangle(number == 3 ? Brushes.SeaGreen : Brushes.SteelBlue, 300, 540, 160, 56);
        g.DrawString("Spara", plain, Brushes.White, 350, 554);
        using var mark = new Pen(Color.FromArgb(219, 47, 67), 6);
        if (number == 2) g.DrawEllipse(mark, 270, 280, 540, 110);
        return picture;
    }

    internal static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, nint wParam, string lParam);
        /// <summary>EM_REPLACESEL obeys the length limit like a paste.</summary>
        public static void Insert(TextBox box, string text) => SendMessage(box.Handle, 0x00C2, 1, text);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
        private static extern bool PostMessage(IntPtr window, int message, nint wParam, nint lParam);
        public static void PressEnter(Control control) => PostMessage(control.Handle, 0x0100, 0x0D, 0);
    }
}
