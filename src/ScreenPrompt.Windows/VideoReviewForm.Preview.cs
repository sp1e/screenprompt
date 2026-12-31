using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    private CancellationTokenSource? previewCancellation;
    private Task previewTask = Task.CompletedTask;
    // A refresh after a job must not replace the job's receipt in the footer.
    private bool quietPreview;

    private void SetPosition(double value)
    {
        if (busy || closing) return;
        var seconds = Math.Clamp(value, 0, Math.Max(0, Project.DurationSeconds - 0.001));
        syncing = true;
        try
        {
            current.Value = Clamp((decimal)seconds, current);
            timeline.Position = seconds;
        }
        finally { syncing = false; }
        quietPreview = false;
        QueuePreview();
    }
    private void QueuePreview()
    {
        if (DiagnosticMode || disposed || closing || busy) return;
        previewCancellation?.Cancel();
        seekDelay.Stop(); seekDelay.Start();
    }
    private void BeginPreview()
    {
        if (disposed || closing || busy) return;
        previewCancellation?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        previewCancellation = cancellation;
        var previous = previewTask;
        previewTask = LoadPreviewAsync(previous, (double)current.Value, quietPreview, cancellation);
    }
    private async Task LoadPreviewAsync(Task previous, double seconds, bool quiet, CancellationTokenSource cancellation)
    {
        try
        {
            // Chaining cancelled seeks keeps at most one decoder process active.
            await Settled(previous);
            cancellation.Token.ThrowIfCancellationRequested();
            await ShowFrameAsync(seconds, quiet, cancellation.Token);
            // The small pictures use the same single decoder, after the large one. A new seek interrupts them and the next preview goes on.
            await LoadThumbnailsAsync(cancellation.Token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(previewCancellation, cancellation)) previewCancellation = null;
            cancellation.Dispose();
        }
    }
    private async Task ShowFrameAsync(double seconds, bool quiet, CancellationToken token)
    {
        if (Timeline.SourceToOutput(Project, seconds) is null)
        {
            // The picture's own surface says why it is empty.
            preview.ClearImage(ReviewPreview.Clipped);
            if (!quiet) SetMessage(StartText);
            return;
        }
        try
        {
            var bitmap = await ReadFrameAsync(Project, seconds, null, token);
            if (disposed || closing || token.IsCancellationRequested) { bitmap.Dispose(); return; }
            preview.SetImage(bitmap);
            if (!quiet) SetMessage($"Bildruta vid {FormatTime(seconds)}. Dra en rektangel för en ny övertäckning.", StatusKind.Info);
        }
        catch (Exception e) when (e is not OperationCanceledException && ExpectedFailure.IsImage(e))
        {
            if (disposed || closing || token.IsCancellationRequested) return;
            preview.ClearImage();
            SetMessage("Bildrutan kunde inte visas. Kontrollera videofilen och att medieverktyget finns tillgängligt.", StatusKind.Error);
        }
    }

    /// <summary>One frame with the project's covers, in full size or fitted within a smaller box.</summary>
    private async Task<Bitmap> ReadFrameAsync(VideoProject source, double seconds, Size? limit, CancellationToken token)
    {
        var path = Path.Combine(session.DirectoryPath, $"preview-{Guid.NewGuid():N}.png");
        try
        {
            await media.ExtractFrameAsync(source, seconds, path, token);
            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            using var file = new Bitmap(stream);
            if (limit is not { } box) return new Bitmap(file);
            var scale = Math.Min(1, Math.Min((double)box.Width / file.Width, (double)box.Height / file.Height));
            return new Bitmap(file, Math.Max(1, (int)(file.Width * scale)), Math.Max(1, (int)(file.Height * scale)));
        }
        finally { TryDeletePreview(path); }
    }

    // ---- Small pictures of the marked times --------------------------------------------------------------------

    /// <summary>Key says which covers the picture shows. A time that could not be read has no image and is not tried again until the covers change.</summary>
    private readonly record struct Thumbnail(string Key, Bitmap? Image);
    private readonly Dictionary<double, Thumbnail> thumbnails = [];
    private static readonly Size ThumbnailSize = new(192, 112);

    private async Task LoadThumbnailsAsync(CancellationToken token)
    {
        if (Project.Bookmarks.Count == 0) return;
        // A marked time shows its picture also when it lies in a removed part.
        var whole = Project.Snapshot();
        whole.Cuts = []; whole.TrimStart = 0; whole.TrimEnd = whole.DurationSeconds;
        foreach (var time in Project.Bookmarks.Distinct().ToArray())
        {
            token.ThrowIfCancellationRequested();
            var key = JsonSerializer.Serialize(new
            {
                Covers = whole.Redactions.Where(cover => cover.Start <= time && time < cover.End),
                Images = whole.Overlays.Where(overlay => overlay.Start <= time && time < overlay.End),
            });
            if (thumbnails.TryGetValue(time, out var ready) && ready.Key == key) continue;
            Bitmap? image = null;
            try { image = await ReadFrameAsync(whole, Math.Min(time, Math.Max(0, whole.DurationSeconds - 0.001)), ThumbnailSize, token); }
            catch (Exception e) when (e is not OperationCanceledException && ExpectedFailure.IsImage(e)) { System.Diagnostics.Debug.WriteLine($"Miniatyren vid {FormatTime(time)} kunde inte läsas: {e.Message}"); }
            if (disposed || closing || token.IsCancellationRequested) { image?.Dispose(); return; }
            thumbnails[time] = new(key, image);
            ShowThumbnail(time);
            ready.Image?.Dispose();
        }
    }
    private void ShowThumbnail(double time)
    {
        syncing = true;
        try
        {
            for (var i = 0; i < Project.Bookmarks.Count && i < bookmarks.Items.Count; i++)
            {
                if (Project.Bookmarks[i] != time) continue;
                bookmarks.Items[i] = BookmarkRow(time);
                // The list only draws a replaced row again when its text is new.
                bookmarks.Invalidate(bookmarks.GetItemRectangle(i));
            }
        }
        finally { syncing = false; }
    }

    internal async Task WaitForPreviewAsync()
    {
        bool pending = seekDelay.Enabled;
        seekDelay.Stop();
        if (pending || (previewTask.IsCompleted && !preview.HasImage)) BeginPreview();
        await previewTask;
    }
}
