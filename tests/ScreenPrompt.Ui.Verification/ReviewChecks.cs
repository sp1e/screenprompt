using System.Diagnostics;
using System.Reflection;
using ScreenPrompt;
using ScreenPrompt.Media;

// Data-loss and close checks for the review windows. Synthetic media only; the clipboard and file dialogs are never used.
internal static partial class Program
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    private const int WmKeyDown = 0x0100;
    private static string group = "";

    private static void CheckReviewSafety(string source, string root)
    {
        var unhandled = new List<string>();
        void Collect(object sender, ThreadExceptionEventArgs e) => unhandled.Add($"{e.Exception.GetType().Name} i {group}");
        Application.ThreadException += Collect;
        // A message box would wait for the user. Answer it, and let the run fail.
        var dialogs = 0;
        using var watch = new System.Windows.Forms.Timer { Interval = 100 };
        watch.Tick += (_, _) => { if (Native.DismissOwnDialog()) dialogs++; };
        watch.Start();
        // DoEvents without an outer message loop removes the window context, and jobs would then continue on other threads.
        var context = SynchronizationContext.Current;
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            Group("Time text", CheckTimeText);
            Group("Clipboard lease", () => CheckClipboardLease(root));
            Group("Text dialog", CheckTextDialog);
            Group("Screenshot editor", () => CheckEditorClose(root));
            Group("Failed job", () => CheckFailedJob(source, root));
            Group("Failed preview", () => CheckFailedPreview(root));
            Group("Unexpected job error", () => CheckUnexpectedJobError(source, root));
            Group("Open image editor and prompt", () => CheckOpenEditorReachesPrompt(source, root));
            Group("Image that cannot be saved", () => CheckUnsavableImage(source, root));
            Group("Stale transcript", () => CheckStaleTranscript(source, root));
            Group("Close with open image editor", () => CheckCloseWithOpenEditor(source, root));
            Group("Save video over the original", () => CheckSaveOverOriginal(source, root));
            Record("Review checks raise no unhandled window errors: " + string.Join(", ", unhandled), unhandled.Count == 0);
            Record("Review checks open no message boxes", dialogs == 0);
        }
        finally
        {
            Application.ThreadException -= Collect;
            SynchronizationContext.SetSynchronizationContext(context);
            WindowsFormsSynchronizationContext.AutoInstall = true;
        }
    }

    private static void Group(string name, Action checks)
    {
        group = name;
        try { checks(); }
        catch (Exception error)
        {
            var cause = error is TargetInvocationException { InnerException: { } inner } ? inner : error;
            Program.checks.Add(new(name, false, cause.GetType().Name + ": " + cause.Message));
        }
    }

    private static void CheckTimeText()
    {
        var format = typeof(VideoReviewForm).GetMethod("FormatTime", Hidden)!;
        string Text(double seconds) => (string)format.Invoke(null, [seconds])!;
        Record("Times below an hour keep minutes and seconds", Text(300) == "05:00,000" && Text(3599.5) == "59:59,500");
        Record("Times from an hour show the hour, up to the 24-hour limit", Text(3900) == "1:05:00,000" && Text(86400) == "24:00:00,000");
    }

    private static void CheckClipboardLease(string root)
    {
        Directory.CreateDirectory(AppPaths.ClipboardCache);
        var old = Path.Combine(root, "old-video.mp4");
        File.WriteAllText(old, "synthetic video bytes");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30));
        File.SetAttributes(old, FileAttributes.ReadOnly);
        try
        {
            var lease = (string)typeof(ClipboardService).GetMethod("LeaseCopy", Hidden)!.Invoke(null, [old, ".mp4"])!;
            Record("A copied old video starts its seven days at the copy, also from a write-protected file",
                File.GetLastWriteTimeUtc(lease) > DateTime.UtcNow.AddMinutes(-5) && File.ReadAllText(lease) == "synthetic video bytes");
            File.SetAttributes(lease, FileAttributes.Normal);
        }
        finally { File.SetAttributes(old, FileAttributes.Normal); }
    }

    private static void CheckTextDialog()
    {
        var ask = typeof(TextDialog).GetMethod("Ask")!.GetParameters();
        Record("Prompt text has the same limit as the prompt review", ask.Single(p => p.Name == "maximumLength").DefaultValue is PromptWorkspace.MaximumTextCharacters);
        using var dialog = (TextDialog)typeof(TextDialog).GetConstructors(Hidden).Single().Invoke(["Prov", "Syntetisk text", "Kopiera", "", 40]);
        // Create parents before children so that the edit field notifies the dialog, which is never shown.
        void Create(Control control) { _ = control.Handle; foreach (Control child in control.Controls) Create(child); }
        Create(dialog);
        var input = (TextBox)typeof(TextDialog).GetField("input", Hidden)!.GetValue(dialog)!;
        var notice = typeof(TextDialog).GetField("fullNotice", Hidden)?.GetValue(dialog) as Label;
        void Paste(string text) => Native.SendMessage(input.Handle, 0x00C2, 1, text); // EM_REPLACESEL obeys the limit like a paste.
        Paste(new string('a', 40));
        var quietAtLimit = notice?.Text.Length == 0;
        Paste("överskjutande text");
        Record("Text that does not fit is reported in the dialog", quietAtLimit && input.TextLength == 40 && notice!.Text.Contains("40 tecken", StringComparison.Ordinal));
        input.Text = "kort";
        Record("The notice disappears when the text is shortened", notice?.Text.Length == 0);
    }

    private static void CheckEditorClose(string root)
    {
        CheckEditorFirstPicture();
        using (var clean = OpenEditor(out var questions, DialogResult.No))
        {
            PressEscape(clean);
            Record("Esc closes an unmarked screenshot without a question", clean.IsDisposed && questions.Count == 0);
        }
        using (var editor = OpenEditor(out var questions, DialogResult.No))
        {
            var canvas = Canvas(editor);
            canvas.Tool = AnnotationTool.Cover;
            Mouse(canvas, "OnMouseDown", .4f); Mouse(canvas, "OnMouseMove", .6f);
            PressEscape(editor);
            Mouse(canvas, "OnMouseUp", .6f);
            Record("Esc cancels a started drag before it closes anything", !editor.IsDisposed && questions.Count == 0 && !editor.HasUnsavedChanges);
            DrawCover(editor);
            Record("A marking counts as an unsaved change", editor.HasUnsavedChanges);
            PressEscape(editor);
            Record("Esc asks before it throws markings away, and No keeps them", !editor.IsDisposed && questions.Count == 1 && editor.HasUnsavedChanges);
            editor.Close();
            Record("The window's own close asks too", !editor.IsDisposed && questions.Count == 2);
            Call(editor, "Undo");
            Record("Undoing every marking leaves nothing to ask about", !editor.HasUnsavedChanges);
            Call(editor, "Redo");
            Record("Redo brings the unsaved marking back", editor.HasUnsavedChanges);
            var saved = Path.Combine(root, "saved-editor.png");
            Call(editor, "SaveImageTo", saved);
            Record("Saving the picture clears the unsaved state", File.Exists(saved) && !editor.HasUnsavedChanges);
            DrawCover(editor);
            Set(editor, "Ask", (Func<string, DialogResult>)(_ => DialogResult.Yes));
            PressEscape(editor);
            Record("Yes closes and discards", editor.IsDisposed);
        }
        using (var diagnostic = OpenEditor(out var questions, DialogResult.No))
        {
            DrawCover(diagnostic);
            Set(diagnostic, "DiagnosticMode", true);
            diagnostic.Close();
            Record("Diagnostic runs never ask", diagnostic.IsDisposed && questions.Count == 0);
        }
    }

    private static void CheckFailedJob(string source, string root)
    {
        var moved = Path.Combine(root, "moved.mp4");
        File.Copy(source, moved);
        using var review = OpenReview(NewProject(moved), root);
        review.OpenPrompt(); // An open prompt takes the ordinary asynchronous close path.
        File.Delete(moved);
        var job = Job(review, "CopyVideoAsync");
        Finish(job, 20);
        Record("A missing source file ends the job with a message", job.IsCompletedSuccessfully && Field<Control>(review, "message").Text.StartsWith("Jobbet kunde inte slutföras", StringComparison.Ordinal));
        Record("The review can be closed after a failed job", Closes(review));
    }

    private static void CheckFailedPreview(string root)
    {
        // Sound past the last picture: ffmpeg may exit without an error and without a frame.
        var longSound = Path.Combine(root, "long-sound.mp4");
        RunFfmpeg("-f", "lavfi", "-i", "testsrc2=size=320x180:rate=10:duration=1", "-f", "lavfi", "-i", "sine=duration=6", "-c:v", "libx264", "-c:a", "aac", longSound);
        using var review = OpenReview(new VideoProject { SourcePath = longSound, DurationSeconds = 6, Width = 320, Height = 180, TrimEnd = 6 }, root);
        Field<NumericUpDown>(review, "current").Value = 5.5m;
        var preview = (Task)Call(review, "WaitForPreviewAsync")!;
        Finish(preview, 20);
        Record("A preview past the last picture does not leave a failed job behind", preview.IsCompletedSuccessfully);
        Field<NumericUpDown>(review, "current").Value = 0;
        Finish(Job(review, "OpenFrameAsync"), 20);
        Record("The next job runs after a failed preview", Application.OpenForms.OfType<EditorForm>().Count() == 1);
        review.OpenPrompt();
        Record("The review can be closed after a failed preview", Closes(review));
    }

    private static void CheckUnexpectedJobError(string source, string root)
    {
        using var review = OpenReview(NewProject(source), root);
        review.OpenPrompt();
        var job = (Task)Call(review, "StartOperationAsync", "Prov", (Func<CancellationToken, Task>)(_ => Task.FromException(new NotSupportedException("Synthetic"))))!;
        Finish(job, 20);
        Record("An unexpected error still reaches the caller", job.Exception?.InnerException is NotSupportedException);
        Record("An unexpected job error cannot lock the window", Closes(review));
    }

    private static void CheckOpenEditorReachesPrompt(string source, string root)
    {
        var project = NewProject(source);
        using var review = OpenReview(project, root);
        review.OpenPrompt();
        var prompt = Application.OpenForms.OfType<PromptReviewForm>().Single();
        var editor = OpenFrame(review);
        var raw = project.SelectedImagePaths.Single();
        var list = (CheckedListBox)prompt.Controls.Find("promptImages", true).Single();
        list.SetItemChecked(0, true);
        DrawCover(editor);
        IReadOnlyList<string> copied = [];
        Set(prompt, "CopyBundle", (Action<string?, IReadOnlyList<string>>)((_, paths) => copied = paths));
        ((Button)prompt.Controls.Find("copyCombined", true).Single()).PerformClick();
        Record("Copying takes the covered picture while its editor is still open", copied.Count == 1 && copied[0] != raw && IsCovered(copied[0]) && !IsCovered(raw));

        DrawCover(editor, .1f, .2f);
        Call(prompt, "OnActivated", EventArgs.Empty);
        var shown = ((PictureBox)prompt.Controls.Find("imagePreview", true).Single()).Image as Bitmap;
        Record("Returning to the prompt shows the latest markings", shown is not null && IsCovered(shown, .15f) && project.Prompt.SelectedImagePaths.SequenceEqual(project.SelectedImagePaths));
        var written = project.SelectedImagePaths.Single();
        Call(prompt, "OnActivated", EventArgs.Empty);
        Record("An unchanged picture is not written again", project.SelectedImagePaths.Single() == written);

        DrawCover(editor, .7f, .8f);
        var archive = Path.Combine(root, "open-editor.screenprompt");
        Finish(SaveProject(review, archive), 60);
        var opening = ProjectStore.OpenAsync(archive, Path.Combine(root, "opened"));
        Finish(opening, 60);
        var stored = opening.GetAwaiter().GetResult();
        Record("A saved project holds only the covered picture while its editor is open",
            stored.SelectedImagePaths.Count == 1 && stored.Prompt.SelectedImagePaths.SequenceEqual(stored.SelectedImagePaths)
            && IsCovered(stored.SelectedImagePaths[0]) && IsCovered(stored.SelectedImagePaths[0], .75f)
            && Directory.GetFiles(Path.GetDirectoryName(stored.SelectedImagePaths[0])!, "*.png").Length == 1);
        Record("The review closes with both windows open", Closes(review));
    }

    private static void CheckUnsavableImage(string source, string root)
    {
        var project = NewProject(source);
        using var review = OpenReview(project, root);
        review.OpenPrompt();
        var prompt = Application.OpenForms.OfType<PromptReviewForm>().Single();
        var editor = OpenFrame(review);
        ((CheckedListBox)prompt.Controls.Find("promptImages", true).Single()).SetItemChecked(0, true);
        DrawCover(editor);
        // A disposed source bitmap makes rendering fail, like a full disk would.
        var document = typeof(EditorForm).GetField("document", Hidden)!.GetValue(editor)!;
        ((AnnotationDocument)document).Source.Dispose();
        var copies = 0;
        Set(prompt, "CopyBundle", (Action<string?, IReadOnlyList<string>>)((_, _) => copies++));
        ((Button)prompt.Controls.Find("copyCombined", true).Single()).PerformClick();
        Record("Nothing is copied when the markings cannot be saved, and the prompt says so",
            copies == 0 && prompt.Controls.Find("jobStatus", true).Single().Text.Contains("Inget kopierades", StringComparison.Ordinal));
        var archive = Path.Combine(root, "unsavable.screenprompt");
        File.WriteAllText(archive, "older project");
        Finish(SaveProject(review, archive), 20);
        Record("A project is not saved without markings that cannot be written", File.ReadAllText(archive) == "older project"
            && Field<Control>(review, "message").Text.StartsWith("Jobbet kunde inte slutföras", StringComparison.Ordinal) && Field<Control>(review, "editPanel").Enabled);
        var questions = 0;
        review.MarkSaved(Path.Combine(root, "saved.screenprompt"));
        Set(review, "DiagnosticMode", false);
        Set(review, "Ask", (Func<string, DialogResult>)(_ => { questions++; return DialogResult.No; }));
        Record("Markings that cannot be saved do not lock the review", Closes(review) && questions == 1);
    }

    private static void CheckStaleTranscript(string source, string root)
    {
        var project = NewProject(source);
        project.Prompt.OriginalTranscript = new("Synthetic words.", [new(0, 1, "Synthetic words.")], "en", "synthetic", new('A', 64), new('B', 64), ["mixed"],
            MediaEngine.GetTranscriptionFingerprint(project), DateTimeOffset.UtcNow);
        using var review = OpenReview(project, root);
        review.OpenPrompt();
        var prompt = Application.OpenForms.OfType<PromptReviewForm>().Single();
        var stale = prompt.Controls.Find("staleTranscript", true).Single();
        Record("A matching transcript has no warning", !stale.Visible);
        Field<NumericUpDown>(review, "rangeStart").Value = .5m;
        Field<NumericUpDown>(review, "rangeEnd").Value = 1m;
        Call(review, "AddCut");
        Record("A cut in the video warns at once in the open prompt", stale.Visible);
        Call(review, "Undo");
        Record("Undo removes the warning", !stale.Visible);
        Call(review, "Redo");
        Record("Redo brings the warning back", stale.Visible);
        Record("The review closes after edits", Closes(review));
    }

    private static void CheckCloseWithOpenEditor(string source, string root)
    {
        var project = NewProject(source);
        using var review = OpenReview(project, root);
        var editor = OpenFrame(review);
        review.OpenPrompt(); // Opened after the editor: Windows asks the prompt first and stops there.
        review.MarkSaved(Path.Combine(root, "saved.screenprompt"));
        DrawCover(editor);
        Record("Drawing in the image editor marks the project as changed", review.Text.EndsWith('*'));
        var questions = 0;
        Set(review, "DiagnosticMode", false);
        Set(review, "Ask", (Func<string, DialogResult>)(_ => { questions++; return DialogResult.Cancel; }));
        Record("Closing asks about new markings, and Cancel keeps both windows", !Closes(review) && questions == 1 && !review.IsDisposed && !editor.IsDisposed);
        Record("The markings are written before the question", IsCovered(project.SelectedImagePaths.Single()));
        Record("The review can be used after Cancel", Field<Control>(review, "editPanel").Enabled);
        Set(review, "Ask", (Func<string, DialogResult>)(_ =>
        {
            Set(review, "DiagnosticMode", true); // The error text goes to the status line instead of a dialog.
            throw new TimeoutException("Synthetic");
        }));
        Record("A failed save while closing keeps the review open and usable", !Closes(review) && !review.IsDisposed && !editor.IsDisposed
            && Field<Control>(review, "editPanel").Enabled && Field<Control>(review, "message").Text.StartsWith("Projektet kunde inte sparas", StringComparison.Ordinal));
        Set(review, "DiagnosticMode", false);
        Set(review, "Ask", (Func<string, DialogResult>)(_ => { questions++; return DialogResult.No; }));
        Record("No closes the review and its editor", Closes(review) && questions == 2 && editor.IsDisposed);
    }

    private static void CheckSaveOverOriginal(string source, string root)
    {
        var original = Path.Combine(root, "original.mp4");
        File.Copy(source, original);
        var bytes = File.ReadAllBytes(original);
        using var review = OpenReview(NewProject(original), root);
        Finish((Task)Call(review, "SaveVideoToAsync", Path.Combine(root, ".", "ORIGINAL.mp4"))!, 60);
        Record("Saving the video never replaces the imported original", File.ReadAllBytes(original).SequenceEqual(bytes));
        Record("The refusal is explained", Field<Control>(review, "message").Text.Contains("Välj ett annat namn", StringComparison.Ordinal));
        var other = Path.Combine(root, "edited.mp4");
        File.WriteAllText(other, "older export");
        Finish((Task)Call(review, "SaveVideoToAsync", other)!, 60);
        Record("An older export can still be replaced", new FileInfo(other).Length > 1000);
    }

    private static VideoProject NewProject(string source) => new() { SourcePath = source, DurationSeconds = 2, Width = 1280, Height = 720, TrimEnd = 2 };
    private static VideoReviewForm OpenReview(VideoProject project, string root)
    {
        var review = new VideoReviewForm(project, new WorkSession(Path.Combine(root, "work")))
        { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
        Set(review, "DiagnosticMode", true);
        review.Show();
        return review;
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    private static bool Cloaked(Form form) => DwmGetWindowAttribute(form.Handle, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
    // A window that is visible before it is drawn shows a white surface, longest for the first window after start.
    private static void CheckEditorFirstPicture()
    {
        using var editor = new EditorForm(new AnnotationDocument(new Bitmap(320, 180)))
        { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
        Set(editor, "DiagnosticMode", true);
        bool? atLoad = null, whenShown = null;
        editor.Load += (_, _) => atLoad = Cloaked(editor);
        editor.Shown += (_, _) => whenShown = Cloaked(editor);
        editor.Show(); Settled();
        Record("The image editor stays hidden until its first picture is drawn", atLoad == true && whenShown == false);
        editor.Close();
    }
    private static EditorForm OpenEditor(out List<string> questions, DialogResult answer)
    {
        var asked = questions = [];
        var editor = new EditorForm(new AnnotationDocument(new Bitmap(320, 180)))
        { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), Opacity = 0 };
        Set(editor, "DiagnosticMode", true);
        editor.Show();
        Set(editor, "DiagnosticMode", false);
        Set(editor, "Ask", (Func<string, DialogResult>)(question => { asked.Add(question); return answer; }));
        return editor;
    }
    private static EditorForm OpenFrame(VideoReviewForm review)
    {
        Finish(Job(review, "OpenFrameAsync"), 20);
        var editor = Application.OpenForms.OfType<EditorForm>().Single();
        editor.Location = new(-30000, -30000);
        return editor;
    }
    private static Task Job(VideoReviewForm review, string method)
    {
        var operation = typeof(VideoReviewForm).GetMethod(method, Hidden)!.CreateDelegate<Func<CancellationToken, Task>>(review);
        return (Task)Call(review, "StartOperationAsync", "Prov", operation)!;
    }
    private static Task SaveProject(VideoReviewForm review, string path) =>
        (Task)Call(review, "StartOperationAsync", "Prov", (Func<CancellationToken, Task>)(token => (Task)Call(review, "SaveProjectToAsync", path, token)!))!;
    private static bool Closes(VideoReviewForm review)
    {
        var close = RequestClose(review);
        var clock = Stopwatch.StartNew();
        while (!close.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(8)) { Application.DoEvents(); Thread.Sleep(5); }
        return close.IsCompletedSuccessfully && close.GetAwaiter().GetResult();
    }
    private static void Finish(Task task, int seconds) => PumpUntil(task, TimeSpan.FromSeconds(seconds));
    private static void PressEscape(Form form)
    {
        Native.PostMessage(Canvas(form).Handle, WmKeyDown, 0x1B, 0);
        for (var i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(5); }
    }
    private static AnnotationCanvas Canvas(Form form) => (AnnotationCanvas)typeof(EditorForm).GetField("canvas", Hidden)!.GetValue(form)!;
    private static void DrawCover(EditorForm editor, float from = .4f, float to = .6f)
    {
        var canvas = Canvas(editor);
        canvas.Tool = AnnotationTool.Cover;
        Mouse(canvas, "OnMouseDown", from); Mouse(canvas, "OnMouseMove", to); Mouse(canvas, "OnMouseUp", to);
    }
    // Positions are shares of the picture along its diagonal; the canvas centres it with a 16 pixel margin.
    private static void Mouse(AnnotationCanvas canvas, string method, float share)
    {
        var document = (AnnotationDocument)typeof(EditorForm).GetField("document", Hidden)!.GetValue(canvas.FindForm())!;
        var scale = Math.Min((canvas.ClientSize.Width - 32f) / document.Source.Width, (canvas.ClientSize.Height - 32f) / document.Source.Height);
        var x = canvas.Width / 2f + document.Source.Width * scale * (share - .5f);
        var y = canvas.Height / 2f + document.Source.Height * scale * (share - .5f);
        Call(canvas, method, new MouseEventArgs(MouseButtons.Left, 1, (int)x, (int)y, 0));
    }
    private static bool IsCovered(string path, float share = .5f) { using var image = new Bitmap(path); return IsCovered(image, share); }
    private static bool IsCovered(Bitmap image, float share = .5f) =>
        image.GetPixel((int)(image.Width * share), (int)(image.Height * share)).ToArgb() == Color.FromArgb(219, 47, 67).ToArgb();
    private static void RunFfmpeg(params string[] arguments)
    {
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-nostdin", "-v", "error", "-y" }.Concat(arguments)) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("ffmpeg kunde inte startas.");
        if (!process.WaitForExit(30000)) { process.Kill(true); throw new TimeoutException("Provfilen tog för lång tid."); }
        Require(process.ExitCode == 0, "Den syntetiska provfilen kunde inte skapas.");
    }
    private static object? Call(object target, string method, params object[] arguments) =>
        (target.GetType().GetMethod(method, Hidden) ?? throw new InvalidOperationException(method + " saknas.")).Invoke(target, arguments);
    private static T Field<T>(object target, string name) => (T)(target.GetType().GetField(name, Hidden)?.GetValue(target) ?? throw new InvalidOperationException(name + " saknas."));
    private static void Set(object target, string property, object value) =>
        (target.GetType().GetProperty(property, Hidden) ?? throw new InvalidOperationException(property + " saknas.")).SetValue(target, value);
}
