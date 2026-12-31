using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using ScreenPrompt.Media;
using ScreenPrompt.Capture;

namespace ScreenPrompt;

public static class Diagnostics
{
    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, uint flags);

    public static object GuiResources()
    {
        using var process = Process.GetCurrentProcess();
        return new { gdiHandles = GetGuiResources(process.Handle, 0), userHandles = GetGuiResources(process.Handle, 1), handles = process.HandleCount, workingSetBytes = process.WorkingSet64, privateBytes = process.PrivateMemorySize64 };
    }

    public static void WriteJson(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static AnnotationDocument CreateSampleDocument()
    {
        var image = new Bitmap(1100, 580);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.FromArgb(245, 246, 249));
            using var title = new Font("Segoe UI", 23, FontStyle.Bold);
            using var text = new Font("Segoe UI", 15);
            g.DrawString("Exempelbild för verifiering", title, Brushes.Black, 40, 40);
            g.DrawString("Syntetiskt innehåll. Ingen användarskärm har fångats.", text, Brushes.DimGray, 40, 95);
            g.FillRectangle(Brushes.White, 40, 160, 1020, 340);
            g.DrawString("Markera knappen och förklara vad du vill ändra.", text, Brushes.Black, 70, 200);
            g.FillRectangle(Brushes.Teal, 740, 360, 220, 64);
            g.DrawString("Fortsätt", text, Brushes.White, 785, 377);
            g.DrawString("Exempel på innehåll att dölja", text, Brushes.Black, 70, 370);
        }
        var document = new AnnotationDocument(image);
        document.Add(new(AnnotationTool.Ellipse, [new(715, 337), new(985, 450)], Color.Crimson, 5));
        document.Add(new(AnnotationTool.Arrow, [new(525, 300), new(730, 370)], Color.Crimson, 5));
        document.Add(new(AnnotationTool.Cover, [new(65, 365), new(430, 405)], Color.Black));
        return document;
    }

    public static void WriteUiProof(string directory)
    {
        Directory.CreateDirectory(directory);
        var original = AppSettings.Load();
        try
        {
            foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                new AppSettings { Theme = choice }.Save();
                using var home = new HomeForm(() => { }, true, true) { DiagnosticMode = true };
                using var editor = new EditorForm(CreateSampleDocument()) { DiagnosticMode = true };
                RenderForm(home, Path.Combine(directory, $"home-{choice.ToString().ToLowerInvariant()}.png"));
                RenderForm(editor, Path.Combine(directory, $"editor-{choice.ToString().ToLowerInvariant()}.png"));
                using var settings = new TranscriptionServices.ExternalSettingsForm { DiagnosticMode = true };
                RenderForm(settings, Path.Combine(directory, $"external-settings-{choice.ToString().ToLowerInvariant()}.png"));
                using var panel = new QuickPanelForm(new(false, false, true, true), Point.Empty, () => { }, () => { }, () => { }, () => { }) { DiagnosticMode = true };
                RenderForm(panel, Path.Combine(directory, $"quick-panel-{choice.ToString().ToLowerInvariant()}.png"));
                using var recordingPanel = new QuickPanelForm(new(true, false, true, true), Point.Empty, () => { }, () => { }, () => { }, () => { }) { DiagnosticMode = true };
                RenderForm(recordingPanel, Path.Combine(directory, $"quick-panel-recording-{choice.ToString().ToLowerInvariant()}.png"));
            }
        }
        finally { original.Save(); }
    }

    private static void RenderForm(Form form, string path)
    {
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.Opacity = 0;
        form.Show();
        Application.DoEvents();
        form.PerformLayout();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(path, ImageFormat.Png);
        form.Hide();
    }

    public static void WriteVideoUiProof(string source, string directory)
    {
        Directory.CreateDirectory(directory);
        var original = AppSettings.Load();
        try
        {
            foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                new AppSettings { Theme = choice }.Save();
                var engine = new MediaEngine();
                var info = Pump(engine.ProbeAsync(source));
                using var session = new WorkSession(Path.Combine(directory, "sessions"));
                var project = new VideoProject { SourcePath = source, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height, TrimEnd = info.DurationSeconds };
                using var review = new VideoReviewForm(project, session) { DiagnosticMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
                review.Show();
                Pump(review.WaitForPreviewAsync());
                RenderForm(review, Path.Combine(directory, $"review-{choice.ToString().ToLowerInvariant()}.png"));
                review.Close();
                var catalog = new CatalogResult { Displays = [new("display", "Syntetisk skärm", X: 0, Y: 0, Width: 1920, Height: 1080)], Microphones = [new("test-mic", "Exempelmikrofon", true)], SystemAudio = [new("test-system", "Exempelhögtalare", true)] };
                using var setup = new RecordingSetupForm(catalog) { DiagnosticMode = true };
                RenderForm(setup, Path.Combine(directory, $"recording-setup-{choice.ToString().ToLowerInvariant()}.png"));
            }
        }
        finally { original.Save(); }
    }

    private static T Pump<T>(Task<T> task)
    {
        var timer = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(120)) throw new TimeoutException("Gränssnittsprovet tog för lång tid.");
            Application.DoEvents(); Thread.Sleep(10);
        }
        return task.GetAwaiter().GetResult();
    }
    private static void Pump(Task task) => Pump(Wait(task));
    private static async Task<bool> Wait(Task task) { await task; return true; }

    public static void RunTranscriptionProof(string speech, string report)
    {
        // Keep one real STA message loop across all show/close cycles. DoEvents can
        // retire its temporary WinForms marshaling window between asynchronous cycles.
        using var dispatcher = new Control(); _ = dispatcher.Handle;
        using var context = new ApplicationContext();
        Exception? failure = null;
        dispatcher.BeginInvoke(new Action(async () =>
        {
            try { await ExerciseTranscriptionAsync(speech, report); }
            catch (Exception error) { failure = error; }
            finally { context.ExitThread(); }
        }));
        Application.Run(context);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public static async Task ExerciseTranscriptionAsync(string speech, string report)
    {
        // Explicit diagnostic input only: never opens recording devices or reads the screen.
        var before = GuiResources();
        var cycles = new List<object>();
        var watch = Stopwatch.StartNew();
        for (var index = 0; index < 3; index++)
        {
            using var session = new WorkSession(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report))!, "transcription-sessions"));
            var info = await new MediaEngine().ProbeAsync(speech);
            var project = new VideoProject { SourcePath = speech, DurationSeconds = info.DurationSeconds,
                Width = 1, Height = 1, AudioTracks = [new("microphone", speech)],
                TranscribeMicrophone = true, TranscribeSystemAudio = false };
            using var cancellation = new CancellationTokenSource();
            if (index == 1) cancellation.CancelAfter(1000);
            bool cancelled = false;
            try
            {
                var transcript = await TranscriptionServices.TranscribeAsync(project, session.DirectoryPath, "auto", "local", false, null, cancellation.Token);
                if (string.IsNullOrWhiteSpace(transcript.Text)) throw new InvalidDataException("Syntetiskt tal saknas i provets utskrift.");
                project.Prompt.OriginalTranscript = transcript;
                project.Prompt.Draft = ScreenPrompt.Transcription.PromptBuilder.Build(transcript, 0);
                using var form = new PromptReviewForm(new EditedProject(project), session.DirectoryPath) { DiagnosticMode = true,
                    ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
                form.Show();
                await form.CloseForParentAsync();
            }
            catch (OperationCanceledException) when (index == 1) { cancelled = true; }
            if (index == 1 && !cancelled) throw new InvalidOperationException("Avbrottsprovet avslutades innan avbrott.");
            cycles.Add(new { cycle = index + 1, cancelled, resources = GuiResources() });
        }
        WriteJson(report, new { method = "Synthetic file only: two completed local jobs with hidden prompt review and one cancelled job, all sessions disposed, no forced GC",
            elapsedSeconds = watch.Elapsed.TotalSeconds, before, after = GuiResources(), cycles });
    }

    public static async Task ExerciseWorkflowAsync(string reportPath)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(reportPath))!;
        var results = new List<object>();
        var initial = GuiResources();
        for (int cycle = 0; cycle < 3; cycle++)
        {
            using var session = new WorkSession(Path.Combine(parent, "workflow-sessions"));
            var captureDirectory = Path.Combine(session.DirectoryPath, "capture");
            var start = new ProcessStartInfo(CaptureClient.WorkerPath) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("--synthetic-proof"); start.ArgumentList.Add(captureDirectory); start.ArgumentList.Add("4"); start.ArgumentList.Add("software-lowlatency");
            using var process = Process.Start(start) ?? throw new IOException("Provets inspelningsprocess kunde inte starta.");
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45)); }
            finally { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
            await stdout; await stderr;
            if (process.ExitCode != 0) throw new IOException("Inspelningsprovet misslyckades.");
            var engine = new MediaEngine(); var source = Path.Combine(captureDirectory, "recording.mp4");
            var info = await engine.ProbeAsync(source);
            var project = new VideoProject { SourcePath = source, DurationSeconds = info.DurationSeconds, Width = info.Width, Height = info.Height, TrimStart = .2, TrimEnd = info.DurationSeconds - .2, IncludeMicrophone = false, IncludeSystemAudio = false };
            project.Redactions.Add(new(.5, 1.5, 20, 20, 80, 60));
            project.Cuts.Add(new(1.8, 2.1));
            var export = Path.Combine(session.DirectoryPath, "edited.mp4");
            await engine.ExportAsync(project, export);
            var edited = await engine.ProbeAsync(export);
            var exportedProject = new VideoProject { SourcePath = export, DurationSeconds = edited.DurationSeconds, Width = edited.Width, Height = edited.Height, TrimEnd = edited.DurationSeconds };
            var framePath = Path.Combine(session.DirectoryPath, "export-quality.png");
            await engine.ExtractFrameAsync(exportedProject, .5, framePath);
            using (var frame = new Bitmap(framePath))
            {
                int black = 0, points = 0;
                for (int y = 15; y < frame.Height - 15; y += 17) for (int x = 15; x < frame.Width - 15; x += 17)
                { var color = frame.GetPixel(x, y); points++; if (color.R + color.G + color.B < 20) black++; }
                if (black > points * .05) throw new IOException("Exportens bildkvalitet klarade inte pixelprovet.");
            }
            using (var review = new VideoReviewForm(project, session) { DiagnosticMode = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 })
            {
                review.Show(); await review.WaitForPreviewAsync(); review.Close();
            }
            results.Add(new { cycle = cycle + 1, inputSeconds = info.DurationSeconds, outputSeconds = edited.DurationSeconds, encoder = engine.LastEncoder, workerExit = process.ExitCode, resources = GuiResources() });
        }
        WriteJson(reportPath, new { method = "3 own synthetic occluded-window capture / edited export / hidden review / close cycles, audio off, no forced GC", before = initial, after = GuiResources(), cycles = results });
    }
}
