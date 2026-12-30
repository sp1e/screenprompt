using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    private CancellationTokenSource? operationCancellation;
    private Task operationTask = Task.CompletedTask;
    private readonly List<FrameEditorSession> frameEditors = [];
    private readonly Dictionary<string, string> exportEncoders = new(StringComparer.OrdinalIgnoreCase);
    private string encoderNotice = "";

    // A failed job has already been reported. It must not fail the next job or stop the window from closing.
    private static async Task Settled(Task task) =>
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);

    private async Task StartOperationAsync(string text, Func<CancellationToken, Task> operation)
    {
        if (busy || closing || disposed) return;
        seekDelay.Stop(); previewCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        operationCancellation = cancellation;
        SetBusy(true); SetMessage(text, StatusKind.Busy);
        operationTask = RunOperationAsync(operation, cancellation);
        await operationTask;
    }
    private async Task RunOperationAsync(Func<CancellationToken, Task> operation, CancellationTokenSource cancellation)
    {
        try { await Settled(previewTask); cancellation.Token.ThrowIfCancellationRequested(); await operation(cancellation.Token); }
        catch (OperationCanceledException) { if (!disposed) SetMessage("Jobbet avbröts. Dina redigeringar finns kvar.", StatusKind.Done); }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            if (disposed || closing) return;
            const string heading = "Jobbet kunde inte slutföras", advice = "Kontrollera ledigt utrymme, filerna och medieverktyget. Dina redigeringar finns kvar.";
            SetMessage($"{heading}. {advice}", StatusKind.Error);
            if (!DiagnosticMode) MessageForm.Tell(this, heading, advice);
        }
        finally
        {
            if (ReferenceEquals(operationCancellation, cancellation)) operationCancellation = null;
            cancellation.Dispose();
            if (!disposed) { SetBusy(false); if (!closing) { quietPreview = true; QueuePreview(); } }
        }
    }

    // ---- Export ------------------------------------------------------------------------------------------------

    private async Task<string> EnsureExportAsync(CancellationToken token)
    {
        if (project.TrimEnd <= project.TrimStart || EditedDuration() <= 0)
            throw new InvalidOperationException("Ingen video återstår efter klippen.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(project))));
        var path = Path.Combine(session.DirectoryPath, $"edited-{fingerprint}.mp4");
        if (!File.Exists(path))
        {
            await media.ExportAsync(project, path, token);
            exportEncoders[path] = media.LastEncoder ?? "okänd";
        }
        token.ThrowIfCancellationRequested();
        encoderNotice = EncoderStatus(path);
        return path;
    }
    private string EncoderStatus(string path)
    {
        if (!exportEncoders.TryGetValue(path, out var encoder)) return "Tidigare renderad export.";
        return encoder.StartsWith("libx264", StringComparison.OrdinalIgnoreCase)
            ? $"CPU-kodning: {encoder}. Exporten kan använda mer CPU."
            : $"Videokodare: {encoder}.";
    }
    /// <summary>Receipt for a finished export, with the encoder that made the file.</summary>
    private void ShowExported(string text) => SetMessage($"{text} · {encoderNotice}", StatusKind.Done);

    private async Task CopyVideoAsync(CancellationToken token)
    {
        var path = await EnsureExportAsync(token);
        token.ThrowIfCancellationRequested();
        ClipboardService.CopyFile(path);
        ShowExported("Videofilen är kopierad och finns kvar efter stängning.");
    }
    private async Task PlayVideoAsync(CancellationToken token)
    {
        var path = await EnsureExportAsync(token);
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        ShowExported("Den redigerade videon öppnades i din videospelare.");
    }
    private async Task SaveVideoAsync()
    {
        if (busy || closing) return;
        using var dialog = new SaveFileDialog { Filter = "MP4-video|*.mp4", FileName = $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.mp4", InitialDirectory = AppPaths.Root };
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveVideoToAsync(dialog.FileName);
    }
    private async Task SaveVideoToAsync(string destinationPath)
    {
        if (IsProjectMedia(destinationPath))
        {
            ShowError("Välj ett annat filnamn", "Filen ingår i projektet och kan inte ersättas. Välj ett annat namn för den redigerade videon.");
            return;
        }
        await StartOperationAsync("Renderar och sparar redigerad video…", async token =>
        {
            var export = await EnsureExportAsync(token);
            token.ThrowIfCancellationRequested();
            var temporary = destinationPath + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var source = new FileStream(export, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
                await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                    await source.CopyToAsync(destination, token);
                token.ThrowIfCancellationRequested();
                File.Move(temporary, destinationPath, true);
            }
            finally { TryDeletePreview(temporary); }
            ShowExported("Den redigerade videon är sparad.");
        });
    }
    private bool IsProjectMedia(string path)
    {
        var target = Path.GetFullPath(path);
        return new[] { project.SourcePath }.Concat(project.AudioTracks.Select(track => track.Path))
            .Concat(project.Overlays.Select(overlay => overlay.ImagePath)).Concat(project.SelectedImagePaths)
            .Any(source => string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase));
    }

    // ---- The project file --------------------------------------------------------------------------------------

    private async Task SaveProjectAsync()
    {
        if (busy || closing) return;
        var destination = ChooseProjectPath();
        if (destination is null) return;
        await StartOperationAsync("Sparar redigerbart projekt…", async token => await SaveProjectToAsync(destination, token));
    }
    private string? ChooseProjectPath()
    {
        using var dialog = new SaveFileDialog { Filter = "ScreenPrompt-projekt|*.screenprompt", FileName = savedProjectPath is null ? $"ScreenPrompt-{DateTime.Now:yyyyMMdd-HHmmss}.screenprompt" : Path.GetFileName(savedProjectPath), InitialDirectory = savedProjectPath is null ? AppPaths.Root : Path.GetDirectoryName(savedProjectPath), Title = "Spara projekt med originalvideo och separata ljudkällor" };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }
    private async Task SaveProjectToAsync(string path, CancellationToken token)
    {
        SaveOpenImages();
        var savedVersion = changeVersion;
        await ProjectStore.SaveAsync(project, path, token);
        token.ThrowIfCancellationRequested();
        savedProjectPath = path; dirty = changeVersion != savedVersion; SyncControls();
        SetMessage("Projektet är sparat med originalmaterial och redigeringar. Exportera video när du vill dela enbart slutresultatet.", StatusKind.Done);
    }
    public void MarkSaved(string path) { savedProjectPath = path; dirty = false; SyncControls(); }

    // ---- Frames in the image editor ----------------------------------------------------------------------------

    private async Task OpenFrameAsync(CancellationToken token)
    {
        var path = Path.Combine(session.DirectoryPath, $"frame-{Guid.NewGuid():N}.png");
        bool retained = false;
        try
        {
            await media.ExtractFrameAsync(project, (double)current.Value, path, token);
            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            using var file = new Bitmap(stream);
            var document = new AnnotationDocument(new Bitmap(file));
            var editor = new EditorForm(document, ownerSaves: true) { DiagnosticMode = DiagnosticMode };
            var frame = new FrameEditorSession(editor, document, path);
            frameEditors.Add(frame);
            project.SelectedImagePaths.Add(path); MarkDirty(); retained = true;
            promptReview?.RefreshImages();
            FollowEditor(frame);
            if (recordRequested is not null) editor.RecordRequested += (_, _) => recordRequested?.Invoke();
            editor.HandOverRequested += (_, _) => OpenPrompt();
            editor.Show(this);
            SetMessage("Bildrutan är öppen i bildeditorn. Ctrl+C där kopierar bilden med dina markeringar.", StatusKind.Done);
        }
        finally { if (!retained) TryDeletePreview(path); }
    }
    private void FollowEditor(FrameEditorSession frame)
    {
        frame.Editor.Edited += () =>
        {
            var firstChange = !dirty;
            MarkDirty();
            if (firstChange) SyncControls();
        };
        frame.Editor.FormClosing += (_, e) =>
        {
            // When the review closes, OnFormClosing saves the markings and asks before it is approved.
            if (e.Cancel || allowClose || (e.CloseReason == CloseReason.FormOwnerClosing && !DiagnosticMode)) return;
            try
            {
                PersistFrameEditor(frame);
            }
            catch (Exception error) when (ExpectedFailure.IsImage(error))
            {
                e.Cancel = true;
                ShowError("Bilden är inte sparad", "Bildens markeringar kunde inte sparas i arbetsprojektet. Försök igen eller kopiera bilden innan du stänger.");
            }
        };
        frame.Editor.FormClosed += (_, _) => frameEditors.Remove(frame);
    }
    // The prompt, the project and the close question read image files, so markings in open editors go to disk first.
    private void SaveOpenImages()
    {
        foreach (var frame in frameEditors.ToArray())
            if (!frame.Editor.IsDisposed) PersistFrameEditor(frame);
    }
    private void PersistFrameEditor(FrameEditorSession frame)
    {
        if (frame.SavedVersion == frame.Editor.Version) return;
        using var rendered = frame.Document.Render();
        var flattenedPath = Path.Combine(session.DirectoryPath, $"annotated-{Guid.NewGuid():N}.png");
        rendered.Save(flattenedPath, System.Drawing.Imaging.ImageFormat.Png);
        var index = project.SelectedImagePaths.IndexOf(frame.Path);
        if (index >= 0) project.SelectedImagePaths[index] = flattenedPath;
        var promptIndex = project.Prompt.SelectedImagePaths.IndexOf(frame.Path);
        if (promptIndex >= 0) project.Prompt.SelectedImagePaths[promptIndex] = flattenedPath;
        frame.Path = flattenedPath; frame.SavedVersion = frame.Editor.Version;
        MarkDirty(); SyncControls(); promptReview?.RefreshImages();
    }

    // ---- The next stop -----------------------------------------------------------------------------------------

    public void OpenPrompt(bool transcribeAfterStop = false)
    {
        if (closing || disposed || busy) return;
        try { SaveOpenImages(); }
        catch (Exception e) when (ExpectedFailure.IsImage(e))
        {
            ShowError("Bilderna är inte sparade", "Bildens markeringar kunde inte sparas i arbetsprojektet. Kontrollera ledigt utrymme och försök igen.");
            return;
        }
        if (promptReview is null || promptReview.IsDisposed)
        {
            promptReview = new PromptReviewForm(() => project, session.DirectoryPath, saveOpenImages: SaveOpenImages) { DiagnosticMode = DiagnosticMode };
            promptReview.Changed += (_, _) => { MarkDirty(); SyncControls(); };
            promptReview.FormClosed += (_, _) => promptReview = null;
            promptReview.ReviewRequested += (_, _) => { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); };
            if (recordRequested is not null) promptReview.RecordRequested += (_, _) => recordRequested?.Invoke();
            promptReview.Show(this);
        }
        else { promptReview.RefreshImages(); promptReview.Show(); promptReview.Activate(); }
        if (transcribeAfterStop && !DiagnosticMode && project.Prompt.AutoTranscribe && project.AudioTracks.Count > 0)
            _ = promptReview.StartDefaultTranscriptionAsync();
    }

    private static void TryDeletePreview(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Own temporary media is eligible for session cache cleanup. */ }
    }

    private sealed class FrameEditorSession(EditorForm editor, AnnotationDocument document, string path)
    {
        public EditorForm Editor { get; } = editor;
        public AnnotationDocument Document { get; } = document;
        public string Path { get; set; } = path;
        public int SavedVersion { get; set; } = editor.Version;
    }
}
