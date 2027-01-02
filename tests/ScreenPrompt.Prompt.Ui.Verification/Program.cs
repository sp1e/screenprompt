using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ScreenPrompt;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

internal static class Program
{
    private static readonly List<Check> checks = [];

    [STAThread]
    private static int Main(string[] args)
    {
        var report = Path.GetFullPath(Argument(args, "--report") ?? "artifacts/verification/phase3-prompt-ui.json");
        var dataRoot = Path.GetFullPath(Argument(args, "--data-root") ?? "artifacts/verification/prompt-ui");
        var run = Path.Combine(dataRoot, "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(run);
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        var previousRoot = Environment.GetEnvironmentVariable("SCREENPROMPT_DATA_ROOT");
        Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", Path.Combine(run, "data"));
        PromptReviewForm? form = null;
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Argument(args, "--proof") is { } proof) { PromptProof.Write(Path.GetFullPath(proof), run); return 0; }
            var paths = Enumerable.Range(1, 3).Select(number => Path.Combine(run, $"annotated-{number}.png")).ToArray();
            foreach (var path in paths)
            {
                using var bitmap = new Bitmap(320, 180);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.Azure);
                graphics.FillRectangle(Brushes.Black, 20, 20, 100, 50);
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            var project = new VideoProject
            {
                SourcePath = Path.Combine(run, "synthetic-only.mp4"), DurationSeconds = 10, Width = 1280, Height = 720,
                SelectedImagePaths = paths.ToList(), TakenPictures = [.. paths.Select(path => new TakenPicture(path, PictureOrigin.Frame, 1, []) { Marked = true })], Prompt = new()
                {
                    OriginalTranscript = Transcript("Original words in English."), Draft = "My reviewed draft", SelectedImagePaths = [paths[1]],
                },
            };
            var calls = 0;
            var mode = "success";
            var cancellationSeen = false;
            var request = new TaskCompletionSource<TranscriptDocument>();
            async Task<TranscriptDocument> Transcribe(VideoProject snapshot, string directory, string language, string provider,
                bool externalConsent, IProgress<string>? progress, CancellationToken token)
            {
                calls++;
                if (provider == "external") Require(externalConsent, "External call had no per-job consent.");
                if (mode == "too-long") return await TranscriptionServices.TranscribeAsync(new() { SourcePath = snapshot.SourcePath, DurationSeconds = 400, Width = 320, Height = 180 }, directory, language, "external", true, progress, token);
                if (mode == "failure") throw new IOException("Synthetic controlled failure.");
                if (mode == "cancel")
                {
                    try { await Task.Delay(Timeout.Infinite, token); }
                    catch (OperationCanceledException) { cancellationSeen = true; throw; }
                }
                return await request.Task.WaitAsync(token);
            }
            var edited = new EditedProject(project);
            form = new PromptReviewForm(edited, run, Transcribe)
            {
                ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0,
            };
            typeof(PromptReviewForm).GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
            var changes = 0;
            edited.Changed += _ => changes++;
            form.Show();
            Application.DoEvents();
            var original = Find<TextBox>(form, "originalTranscript");
            var draft = Find<TextBox>(form, "promptDraft");
            var list = Find<CheckedListBox>(form, "promptImages");
            var theme = Find<ComboBox>(form, "theme");
            var providerChoice = Find<ComboBox>(form, "provider");
            var consent = Find<CheckBox>(form, "externalConsent");
            var cancel = Find<Button>(form, "cancelTranscription");
            Record("Showing a review does not start transcription", calls == 0);
            Record("Original is a separately read-only text field", original.ReadOnly && original.Text == project.Prompt.OriginalTranscript!.Text && !draft.ReadOnly);
            var firstOriginal = project.Prompt.OriginalTranscript;
            draft.Text = "My edited prompt, without changing the original.";
            Record("Draft edits preserve the original document", ReferenceEquals(firstOriginal, project.Prompt.OriginalTranscript) && project.Prompt.Draft == draft.Text && changes > 0);
            Record("Image selection starts from the saved subset", list.CheckedItems.Count == 1 && project.Prompt.SelectedImagePaths.SequenceEqual([paths[1]]));
            list.SetItemChecked(1, true);
            list.SelectedIndex = 1;
            Find<Button>(form, "imageUp").PerformClick();
            Record("Copy order can be changed without selecting other images", project.Prompt.SelectedImagePaths.SequenceEqual([paths[0], paths[1]]));
            form.RefreshImages();
            Record("Image refresh preserves the explicit subset and order", project.Prompt.SelectedImagePaths.SequenceEqual([paths[0], paths[1]]) && list.CheckedItems.Count == 2);

            var previous = project;
            Require(edited.Edit(video => video.TrimEnd = 9) && edited.Undo(), "The fixture could not be trimmed.");
            project = edited.Current;
            draft.Text = "The window writes to the project after undo";
            Record("The window follows a replaced project after undo", !ReferenceEquals(previous, project) && project.Prompt.Draft == draft.Text);
            var stale = Find<Control>(form, "staleTranscript");
            Record("Changed source or timeline shows a separate warning beside preserved original", stale.Visible && stale.Text.Contains("gäller inte längre", StringComparison.Ordinal) && Ui.RoleOf(stale) == UiRole.Danger);
            var sourceText = Find<Label>(form, "audioSources").Text;
            Record("Original's sources and language use Swedish words", !sourceText.Contains("microphone", StringComparison.Ordinal) && !sourceText.Contains("språk: en ·", StringComparison.Ordinal) && !sourceText.Contains("språk: auto ·", StringComparison.Ordinal));
            Record("Image rows show position and origin, not GUID file names", list.Items.Cast<object>().Select(item => item.ToString()).SequenceEqual(["Bild 1, bildruta med ritning", "Bild 2, bildruta med ritning", "Bild 3, bildruta med ritning"]));

            CheckUnknownPictures(run, paths);

            foreach (var selection in new[] { ThemeChoice.Light, ThemeChoice.Dark })
            {
                theme.SelectedIndex = (int)selection;
                Application.DoEvents();
                var palette = Palette.For(selection);
                Record($"{selection} theme gives transcript, draft and image list readable foregrounds; the read-only original sits on the sunken surface",
                    original.ForeColor == palette.Foreground && draft.ForeColor == palette.Foreground && list.ForeColor == palette.Foreground
                    && original.BackColor == palette.Sunken && draft.BackColor == palette.Surface);
                Record($"{selection} theme persists explicit selection", AppSettings.Load().Theme == selection);
                form.ClientSize = new(960, 700);
                using var rendered = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(rendered, new(0, 0, form.Width, form.Height));
                rendered.Save(Path.Combine(run, $"prompt-{selection.ToString().ToLowerInvariant()}.png"), System.Drawing.Imaging.ImageFormat.Png);
                Record($"{selection} minimum window retains draft and image controls", draft.Width > 250 && draft.Height > 100 && list.Width > 200 && list.Height > 100);
            }
            Record("Theme changes and refreshed views do not retranscribe", calls == 0);
            Find<Button>(form, "transcribe").PerformClick();
            Record("Transcription starts once and remains cancellable", calls == 1 && cancel.Enabled);
            draft.Text = "I can keep editing while transcription runs.";
            request.SetResult(Transcript("New successful source transcript."));
            PumpUntil(() => !cancel.Enabled, TimeSpan.FromSeconds(5));
            Record("Success publishes the new original and preserves an edited draft", project.Prompt.OriginalTranscript!.Text == "New successful source transcript."
                && project.Prompt.Draft == "I can keep editing while transcription runs." && original.Text == project.Prompt.OriginalTranscript.Text);

            mode = "failure";
            var preserved = project.Prompt.OriginalTranscript;
            var preservedDraft = project.Prompt.Draft;
            Find<Button>(form, "transcribe").PerformClick();
            PumpUntil(() => !cancel.Enabled, TimeSpan.FromSeconds(5));
            Record("Failed transcription preserves original and draft", ReferenceEquals(preserved, project.Prompt.OriginalTranscript) && project.Prompt.Draft == preservedDraft);
            Record("A failure without its own explanation shows the general text", Find<Control>(form, "jobStatus").Text.StartsWith("Transkriberingen misslyckades", StringComparison.Ordinal));
            mode = "too-long";
            Find<Button>(form, "transcribe").PerformClick();
            PumpUntil(() => !cancel.Enabled, TimeSpan.FromSeconds(5));
            Record("A video over the limit says so before any audio is prepared", Find<Control>(form, "jobStatus").Text.StartsWith(TranscriptionLimits.TooLong, StringComparison.Ordinal));
            mode = "failure";
            providerChoice.SelectedIndex = 1;
            var callsBeforeConsent = calls;
            Find<Button>(form, "transcribe").PerformClick();
            Record("External provider requires per-job consent", !consent.Checked && consent.Enabled && calls == callsBeforeConsent);
            consent.Checked = true;
            Find<Button>(form, "transcribe").PerformClick();
            PumpUntil(() => !cancel.Enabled, TimeSpan.FromSeconds(5));
            Record("Consent is consumed even when the job fails", !consent.Checked && calls == callsBeforeConsent + 1);
            consent.Checked = true;
            providerChoice.SelectedIndex = 0;
            providerChoice.SelectedIndex = 1;
            Record("Provider changes cannot restore external consent", !consent.Checked);
            providerChoice.SelectedIndex = 0;

            mode = "success";
            project.Prompt.Draft = "";
            form.RefreshImages();
            request = new();
            Find<Button>(form, "transcribe").PerformClick();
            request.SetResult(Transcript("Generate only from this original."));
            PumpUntil(() => !cancel.Enabled, TimeSpan.FromSeconds(5));
            Record("Empty draft receives a proposal from a successful result", project.Prompt.Draft.Contains("Generate only from this original.", StringComparison.Ordinal));

            mode = "cancel";
            preserved = project.Prompt.OriginalTranscript;
            Find<Button>(form, "transcribe").PerformClick();
            var close = form.CloseForParentAsync();
            PumpUntil(close, TimeSpan.FromSeconds(5));
            Record("Parent close awaits cancellation before disposing the review", cancellationSeen && form.IsDisposed && close.IsCompletedSuccessfully);
            Record("Close cancellation preserves the previous original", ReferenceEquals(preserved, project.Prompt.OriginalTranscript));
            Record("Review does not retain a preview bitmap after close", !Application.OpenForms.OfType<PromptReviewForm>().Any());
            // Exercise the ordinary native close event, including its async re-entry boundary.
            using var ordinary = new PromptReviewForm(new EditedProject(project), run, Transcribe)
            { ShowInTaskbar = false, Location = new(-30000, -30000), StartPosition = FormStartPosition.Manual, Opacity = 0 };
            typeof(PromptReviewForm).GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(ordinary, true);
            ordinary.Show();
            ordinary.Close();
            PumpUntil(() => ordinary.IsDisposed, TimeSpan.FromSeconds(5));
            Record("Native close completes without recursive closing", ordinary.IsDisposed);
            CheckLargeImage(run);
            CheckRefreshBeforeCopy(run, paths);
            PromptWindowChecks.Run(run, Record);
        }
        catch (Exception e) { checks.Add(new("Prompt UI setup/completion", false, e.GetType().Name + ": " + e.Message)); }
        finally
        {
            if (form is not null && !form.IsDisposed) { PumpUntil(form.CloseForParentAsync(), TimeSpan.FromSeconds(5)); form.Dispose(); }
            Environment.SetEnvironmentVariable("SCREENPROMPT_DATA_ROOT", previousRoot);
        }
        var summary = new
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            ProductAssemblyPath = typeof(PromptReviewForm).Assembly.Location,
            ProductAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(PromptReviewForm).Assembly.Location))),
            MediaAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(VideoProject).Assembly.Location))),
            Method = "Offscreen opacity-zero STA native form with injected synthetic transcription delegates and app-owned generated PNGs. No clipboard access, user captures, microphone, model process or upload. Theme render files contain only this form's synthetic contents.",
            Artifacts = run, Passed = checks.Count(c => c.Passed), Failed = checks.Count(c => !c.Passed), Checks = checks,
        };
        File.WriteAllText(report, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Prompt UI checks: {summary.Passed} passed, {summary.Failed} failed.");
        foreach (var check in checks.Where(c => !c.Passed)) Console.Error.WriteLine(check.Name + ": " + check.Detail);
        return summary.Failed == 0 ? 0 : 1;
    }

    // Above the 32 MB preview limit: the window opens and says so instead of failing.
    private static void CheckLargeImage(string run)
    {
        var large = Path.Combine(run, "frame-large.png");
        using (var file = new FileStream(large, FileMode.CreateNew)) file.SetLength(33L * 1024 * 1024);
        var project = new VideoProject { SourcePath = Path.Combine(run, "synthetic-only.mp4"), DurationSeconds = 10, Width = 7680, Height = 4320, SelectedImagePaths = [large] };
        Exception? error = null;
        try
        {
            using var form = Offscreen(new PromptReviewForm(new EditedProject(project), run));
            Record("An image too large to preview is reported in the status line", Find<Control>(form, "jobStatus").Text.StartsWith("Bilden kan inte förhandsvisas", StringComparison.Ordinal));
            form.RefreshImages();
        }
        catch (Exception e) { error = e; }
        Record("An image too large to preview does not stop the prompt window", error is null);
    }

    // The owner writes open image editors to disk on request, and every copy checks the transcript against the timeline first.
    private static void CheckRefreshBeforeCopy(string run, string[] paths)
    {
        var project = new VideoProject { SourcePath = Path.Combine(run, "synthetic-only.mp4"), DurationSeconds = 10, Width = 1280, Height = 720, SelectedImagePaths = [paths[0], paths[1]] };
        project.Prompt.SelectedImagePaths = [paths[0]];
        project.Prompt.Draft = "Synthetic draft";
        project.Prompt.OriginalTranscript = Transcript("Synthetic words.") with { SourceFingerprint = MediaEngine.GetTranscriptionFingerprint(project) };
        var saves = 0;
        var fail = false;
        PromptReviewForm? form = null;
        using (form = Offscreen(new PromptReviewForm(new EditedProject(project), run, null, () =>
        {
            saves++;
            if (fail) throw new IOException("Synthetic full disk.");
            project.SelectedImagePaths[0] = project.Prompt.SelectedImagePaths[0] = paths[2];
            form?.RefreshImages();
        })))
        {
            var copies = new List<IReadOnlyList<string>>();
            typeof(PromptReviewForm).GetProperty("CopyBundle", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(form, (Action<string?, IReadOnlyList<string>>)((_, images) => copies.Add(images)));
            var stale = Find<Control>(form, "staleTranscript");
            Find<CheckedListBox>(form, "promptImages").SelectedIndex = 1;
            project.Cuts.Add(new(1, 2));
            Find<Button>(form, "copyCombined").PerformClick();
            Record("Copying first writes open image editors and uses the new files", saves > 0 && copies.Count == 1 && copies[0].SequenceEqual([paths[2]]));
            Record("Copying shows that the transcript no longer matches the video", stale.Visible);
            Record("Refreshed images keep the highlighted row", Find<CheckedListBox>(form, "promptImages").SelectedIndex == 1);
            project.Cuts.Clear();
            typeof(PromptReviewForm).GetMethod("OnActivated", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [EventArgs.Empty]);
            Record("Returning to the window checks the transcript again", !stale.Visible);
            fail = true;
            Find<Button>(form, "copyImages").PerformClick();
            Record("A failed write stops the copy with a message", copies.Count == 1 && Find<Control>(form, "jobStatus").Text.Contains("Inget kopierades", StringComparison.Ordinal));
        }
    }
    // Older project files do not say how their pictures were taken.
    private static void CheckUnknownPictures(string run, string[] paths)
    {
        var project = new VideoProject { SourcePath = Path.Combine(run, "synthetic-only.mp4"), DurationSeconds = 10, Width = 1280, Height = 720, SelectedImagePaths = [.. paths] };
        project.Prompt.SelectedImagePaths = [paths[0], paths[2]];
        using var form = Offscreen(new PromptReviewForm(new EditedProject(project), run, null));
        var warning = Find<PromptStatus>(form, "missingCovers");
        var list = Find<CheckedListBox>(form, "promptImages");
        Record("Pictures of unknown origin give no warning while the video has no covers", !warning.Visible && list.Items[0].ToString() == "Bild 1, okänt ursprung");
        project.Redactions.Add(new(0, 5, 10, 10, 100, 50));
        form.RefreshImages();
        Record("Pictures of unknown origin ask for a check when the video has covers", warning.Visible && warning.Kind == StatusKind.Info
            && warning.Text == "Det är okänt om bild 1 och 2 saknar en övertäckning. Kontrollera bilderna.");
    }
    private static PromptReviewForm Offscreen(PromptReviewForm form)
    {
        form.ShowInTaskbar = false; form.StartPosition = FormStartPosition.Manual; form.Location = new(-30000, -30000); form.Opacity = 0;
        typeof(PromptReviewForm).GetProperty("DiagnosticMode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
        form.Show();
        return form;
    }

    private static TranscriptDocument Transcript(string text) => new(text, [new(0, 1, text)], "en", "synthetic-ui-double", new('A', 64), new('B', 64), ["microphone"], new('C', 64), DateTimeOffset.UtcNow);
    private static T Find<T>(Control parent, string name) where T : Control => parent.Controls.Find(name, true).OfType<T>().Single();
    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    private static void Record(string name, bool passed) => checks.Add(new(name, passed, passed ? null : "Unexpected result."));
    private static void PumpUntil(Task task, TimeSpan timeout) { PumpUntil(() => task.IsCompleted, timeout); task.GetAwaiter().GetResult(); }
    private static void PumpUntil(Func<bool> finished, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (!finished())
        {
            if (watch.Elapsed > timeout) throw new TimeoutException("UI operation timed out.");
            Application.DoEvents(); Thread.Sleep(5);
        }
    }
    private static string? Argument(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index < 0 ? null : index + 1 < args.Length ? args[index + 1] : throw new ArgumentException("Missing argument: " + name);
    }
    private sealed record Check(string Name, bool Passed, string? Detail = null);
}
