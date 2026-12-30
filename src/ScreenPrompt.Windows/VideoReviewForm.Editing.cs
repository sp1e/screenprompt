using System.Text.Json;
using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    private readonly Stack<string> undo = [];
    private readonly Stack<string> redo = [];
    // Times whose frame has been opened as an image. A recording takes one image per marked time.
    private readonly HashSet<double> openedMarks = [];
    private readonly int capturedImages;

    private double EditedDuration()
    {
        var start = Math.Clamp(project.TrimStart, 0, project.DurationSeconds);
        var end = Math.Clamp(project.TrimEnd, start, project.DurationSeconds);
        double removed = 0, previousEnd = start;
        foreach (var cut in project.Cuts.OrderBy(x => x.Start))
        {
            var cutStart = Math.Max(previousEnd, Math.Max(start, cut.Start));
            var cutEnd = Math.Min(end, cut.End);
            if (cutEnd <= cutStart) continue;
            removed += cutEnd - cutStart;
            previousEnd = cutEnd;
        }
        return Math.Max(0, end - start - removed);
    }

    // ---- Changes with undo -------------------------------------------------------------------------------------

    private void ApplyEdit(Action edit)
    {
        if (busy || syncing || closing) return;
        var previous = JsonSerializer.Serialize(project);
        var workspace = project.Prompt;
        var images = project.SelectedImagePaths;
        edit();
        try { _ = Timeline.KeepRanges(project); }
        catch (ArgumentException)
        {
            project = JsonSerializer.Deserialize<VideoProject>(previous)!;
            project.Prompt = workspace; project.SelectedImagePaths = images;
            SyncControls();
            ShowError("Ingen video blir kvar", "Redigeringen lämnar inget giltigt videoavsnitt. Behåll minst en del och kontrollera tiderna.");
            return;
        }
        undo.Push(previous);
        if (undo.Count > 40)
        {
            var recent = undo.Take(40).Reverse().ToArray();
            undo.Clear(); foreach (var snapshot in recent) undo.Push(snapshot);
        }
        redo.Clear();
        AfterEdit();
    }
    private void Undo() => Restore(undo, redo);
    private void Redo() => Restore(redo, undo);
    private void Restore(Stack<string> from, Stack<string> to)
    {
        if (busy || from.Count == 0) return;
        to.Push(JsonSerializer.Serialize(project));
        var selectedImages = project.SelectedImagePaths;
        var workspace = project.Prompt;
        project = JsonSerializer.Deserialize<VideoProject>(from.Pop()) ?? throw new InvalidOperationException("Projektet kunde inte återställas.");
        project.SelectedImagePaths = selectedImages; project.Prompt = workspace;
        AfterEdit();
    }
    // The prompt window warns when the transcript no longer matches the video.
    private void AfterEdit()
    {
        MarkDirty();
        SyncControls();
        promptReview?.RefreshSources();
        quietPreview = false;
        QueuePreview();
    }
    private void MarkDirty() { dirty = true; changeVersion++; }

    private bool ValidRange(out double start, out double end)
    {
        start = (double)rangeStart.Value; end = (double)rangeEnd.Value;
        if (end > start && start >= 0 && end <= project.DurationSeconds) return true;
        ShowError("Tidsintervallet går inte att använda", "Välj ett tidsintervall där Till är större än Från och ligger inom originalvideon.");
        return false;
    }
    private void AddCut()
    {
        if (!ValidRange(out var start, out var end)) return;
        var count = project.Cuts.Count;
        ApplyEdit(() => project.Cuts.Add(new(start, end)));
        if (project.Cuts.Count > count) timeline.Selection = new(TimelinePart.Cut, count);
    }
    private void RemoveCut()
    {
        var index = cuts.SelectedIndex;
        if (index >= 0) ApplyEdit(() => project.Cuts.RemoveAt(index));
    }
    private void AddCover()
    {
        if (!ValidRange(out var start, out var end)) return;
        var x = (int)coverX.Value; var y = (int)coverY.Value;
        var width = (int)coverWidth.Value; var height = (int)coverHeight.Value;
        if (width <= 0 || height <= 0 || x + width > project.Width || y + height > project.Height)
        {
            ShowError("Rektangeln går inte att använda", "Välj en rektangel med bredd och höjd inom videobilden."); return;
        }
        var count = project.Redactions.Count;
        ApplyEdit(() => project.Redactions.Add(new(start, end, x, y, width, height)));
        if (project.Redactions.Count > count) timeline.Selection = new(TimelinePart.Cover, count);
    }
    private void RemoveCover()
    {
        var index = covers.SelectedIndex;
        if (index >= 0) ApplyEdit(() => project.Redactions.RemoveAt(index));
    }

    // A rectangle drawn in the picture is the start of a cover, so its panel comes forward.
    private void TakeRectangle(Rectangle rectangle)
    {
        ShowRectangle(rectangle);
        tabs.SelectedIndex = 1;
        Arrange();
    }
    private void ShowRectangle(Rectangle rectangle)
    {
        coverX.Value = rectangle.X; coverY.Value = rectangle.Y;
        coverWidth.Value = rectangle.Width; coverHeight.Value = rectangle.Height;
        rectangleStatus.Text = $"Valt område: {rectangle.Width} × {rectangle.Height} px vid {rectangle.X}, {rectangle.Y}.";
    }

    // ---- Timeline and lists ------------------------------------------------------------------------------------

    private void ConnectTimeline()
    {
        timeline.Duration = project.DurationSeconds;
        timeline.Seek += (_, _) => { if (!syncing) SetPosition(timeline.Position); };
        timeline.SelectionChanged += (_, _) => { if (!syncing) ShowSelection(); };
        timeline.RangeChanging += (_, e) => ShowTimes(e.Selection.Part, e.Range);
        timeline.RangeChanged += (_, e) => TakeRange(e.Selection, e.Range);
        // An interrupted drag raises no event of its own. The fields go back to the project's times.
        timeline.MouseCaptureChanged += (_, _) => { if (!timeline.Capture && RangeOf(timeline.Selection) is { } range) ShowTimes(timeline.Selection.Part, range); };
        timeline.KeyDown += (_, e) => DeleteKey(e, timeline.Selection.Part);
        cuts.KeyDown += (_, e) => DeleteKey(e, TimelinePart.Cut);
        covers.KeyDown += (_, e) => DeleteKey(e, TimelinePart.Cover);
        cuts.SelectedIndexChanged += (_, _) => ListChosen(cuts, TimelinePart.Cut);
        covers.SelectedIndexChanged += (_, _) => ListChosen(covers, TimelinePart.Cover);
        bookmarks.SelectedIndexChanged += (_, _) =>
        {
            if (syncing) return;
            ListChosen(bookmarks, TimelinePart.Mark);
            SeekBookmark();
        };
        foreach (var field in new[] { rangeStart, rangeEnd })
            field.ValueChanged += (_, _) => { if (!syncing) MarkInterval(); };
        // The trimmed range shows its handles while its times have the keyboard.
        foreach (var field in new[] { trimStart, trimEnd })
            field.Enter += (_, _) => { if (!syncing && !busy) timeline.Selection = new(TimelinePart.Kept); };
    }

    /// <summary>Gives the timeline the project's data. Runs while syncing is set.</summary>
    private void SyncTimeline()
    {
        var before = timeline.Selection;
        var changed = before.Part switch
        {
            TimelinePart.Cut => timeline.Cuts.Count != project.Cuts.Count,
            TimelinePart.Cover => timeline.Covers.Count != project.Redactions.Count,
            _ => false,
        };
        if (changed) timeline.Selection = TimelineSelection.None;
        timeline.Kept = new(project.TrimStart, project.TrimEnd);
        timeline.SetCuts(project.Cuts.Select(cut => new TimelineRange(cut.Start, cut.End)));
        timeline.SetCovers(project.Redactions.Select(cover => new TimelineCover(cover.Start, cover.End)));
        timeline.SetMarks(project.Bookmarks.Select(time => new TimelineMark(time, capturedImages >= project.Bookmarks.Count || openedMarks.Contains(time))));
        if (RangeOf(timeline.Selection) is { } range && timeline.Selection.Part is TimelinePart.Cut or TimelinePart.Cover) SetRangeFields(range);
        timeline.Interval = MarkedInterval();
    }

    private TimelineRange? RangeOf(TimelineSelection part) => part.Part switch
    {
        TimelinePart.Cut when part.Index < project.Cuts.Count => new(project.Cuts[part.Index].Start, project.Cuts[part.Index].End),
        TimelinePart.Cover when part.Index < project.Redactions.Count => new(project.Redactions[part.Index].Start, project.Redactions[part.Index].End),
        TimelinePart.Kept => new(project.TrimStart, project.TrimEnd),
        TimelinePart.Interval => timeline.Interval,
        _ => null,
    };

    // Från and Till are drawn when they mark something of their own: neither the whole video nor a part that is already there.
    private TimelineRange? MarkedInterval()
    {
        double start = (double)rangeStart.Value, end = (double)rangeEnd.Value;
        bool Same(double from, double to) => Math.Abs(from - start) < 0.0005 && Math.Abs(to - end) < 0.0005;
        if (end <= start || Same(0, project.DurationSeconds) || Same(project.TrimStart, project.TrimEnd)
            || project.Cuts.Any(cut => Same(cut.Start, cut.End)) || project.Redactions.Any(cover => Same(cover.Start, cover.End))) return null;
        return new(start, end);
    }
    private void MarkInterval()
    {
        // New times belong to the next cut or cover. A part that stays chosen would put its own times back at the next refresh.
        if (timeline.Selection.Part is TimelinePart.Cut or TimelinePart.Cover) timeline.Selection = TimelineSelection.None;
        timeline.Interval = MarkedInterval();
        if (timeline.Interval is not null && timeline.Selection.Part == TimelinePart.None) timeline.Selection = new(TimelinePart.Interval);
    }

    private void ShowTimes(TimelinePart part, TimelineRange range)
    {
        var before = syncing;
        syncing = true;
        try
        {
            if (part == TimelinePart.Kept) { trimStart.Value = Clamp((decimal)range.Start, trimStart); trimEnd.Value = Clamp((decimal)range.End, trimEnd); }
            else SetRangeFields(range);
        }
        finally { syncing = before; }
    }
    private void SetRangeFields(TimelineRange range)
    {
        rangeStart.Value = Clamp((decimal)range.Start, rangeStart); rangeEnd.Value = Clamp((decimal)range.End, rangeEnd);
    }

    /// <summary>An edge was dropped or moved with the keyboard.</summary>
    private void TakeRange(TimelineSelection part, TimelineRange range)
    {
        if (busy || closing) { SyncControls(); return; }
        ShowTimes(part.Part, range);
        switch (part.Part)
        {
            case TimelinePart.Kept: ApplyEdit(() => { project.TrimStart = range.Start; project.TrimEnd = range.End; }); break;
            case TimelinePart.Cut: ApplyEdit(() => project.Cuts[part.Index] = new(range.Start, range.End)); break;
            case TimelinePart.Cover: ApplyEdit(() => project.Redactions[part.Index] = project.Redactions[part.Index] with { Start = range.Start, End = range.End }); break;
        }
    }

    /// <summary>What is chosen on the timeline is also chosen in its list, with its times and its panel. A numbered time leaves the other choices alone.</summary>
    private void ShowSelection()
    {
        var part = timeline.Selection;
        syncing = true;
        try
        {
            if (part.Part == TimelinePart.Mark) bookmarks.SelectedIndex = part.Index;
            if (part.Part is TimelinePart.Cut or TimelinePart.Cover or TimelinePart.None)
            {
                cuts.SelectedIndex = part.Part == TimelinePart.Cut ? part.Index : -1;
                covers.SelectedIndex = part.Part == TimelinePart.Cover ? part.Index : -1;
            }
            if (part.Part is TimelinePart.Cut or TimelinePart.Cover && RangeOf(part) is { } range)
            {
                SetRangeFields(range);
                timeline.Interval = MarkedInterval();
            }
            if (part.Part == TimelinePart.Cover) { var cover = project.Redactions[part.Index]; ShowRectangle(new(cover.X, cover.Y, cover.Width, cover.Height)); }
        }
        finally { syncing = false; }
        UpdateListActions();
        if (part.Part is TimelinePart.Cut or TimelinePart.Kept) tabs.SelectedIndex = 0;
        else if (part.Part == TimelinePart.Cover) tabs.SelectedIndex = 1;
        Arrange();
    }
    private void ListChosen(ListBox list, TimelinePart part)
    {
        if (syncing) return;
        if (list.SelectedIndex >= 0) timeline.Selection = new(part, list.SelectedIndex);
        else if (timeline.Selection.Part == part) timeline.Selection = TimelineSelection.None;
        UpdateListActions();
    }
    private void DeleteKey(KeyEventArgs e, TimelinePart part)
    {
        if (e.KeyData != Keys.Delete || busy) return;
        if (part == TimelinePart.Cut) RemoveCut();
        else if (part == TimelinePart.Cover) RemoveCover();
        else return;
        e.Handled = e.SuppressKeyPress = true;
    }

    // ---- Times marked during the recording ---------------------------------------------------------------------

    private object BookmarkRow(double time) => new UiListRow(FormatTime(time), Thumbnail: thumbnails.TryGetValue(time, out var ready) ? ready.Image : null);
    private void SeekBookmark()
    {
        if (bookmarks.SelectedIndex >= 0 && bookmarks.SelectedIndex < project.Bookmarks.Count)
            SetPosition(project.Bookmarks[bookmarks.SelectedIndex]);
    }
    private void OpenBookmark()
    {
        var index = bookmarks.SelectedIndex;
        if (index < 0 || index >= project.Bookmarks.Count) return;
        var time = project.Bookmarks[index];
        SeekBookmark();
        _ = StartOperationAsync("Hämtar markerad bildruta…", async token => { await OpenFrameAsync(token); openedMarks.Add(time); SyncControls(); });
    }
}
