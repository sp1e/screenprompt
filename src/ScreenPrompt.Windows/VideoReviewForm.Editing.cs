using ScreenPrompt.Media;

namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    // Times whose frame has been opened as an image. A recording takes one image per marked time.
    private readonly HashSet<double> openedMarks = [];
    private readonly int capturedImages;

    // ---- Changes with undo -------------------------------------------------------------------------------------

    private void ApplyEdit(Action<VideoProject> edit)
    {
        if (busy || syncing || closing) return;
        if (edited.Edit(edit)) return;
        SyncControls();
        ShowError("Ingen video blir kvar", "Redigeringen lämnar inget giltigt videoavsnitt. Behåll minst en del och kontrollera tiderna.");
    }
    private void Undo() { if (!busy) edited.Undo(); }
    private void Redo() { if (!busy) edited.Redo(); }
    private IReadOnlyList<string> picturesMissingCover = [];
    private string? pictureWarning;
    private string[] MissingCovers() => [.. Project.SelectedImagePaths.Where(path => edited.CoverOf(path) == PictureCover.Missing)];
    private void ShowChange(ProjectChange change)
    {
        SyncControls();
        if (change is not (ProjectChange.Video or ProjectChange.Pictures)) return;
        var warning = WarnAboutPictures();
        if (change != ProjectChange.Video) return;
        // The next preview would otherwise replace the warning with its own message.
        quietPreview = warning;
        QueuePreview();
    }

    /// <summary>A picture that is already taken keeps what it shows. The footer warns when another picture shows something that the video hides,
    /// and the warning goes away when no picture does. Returns true while the footer shows the warning.</summary>
    private bool WarnAboutPictures()
    {
        var missing = MissingCovers();
        var another = missing.Except(picturesMissingCover).Any();
        var shown = pictureWarning is not null && message.Text == pictureWarning;
        picturesMissingCover = missing;
        if (!another && !shown) return false;
        if (missing.Length == 0) { pictureWarning = null; SetMessage(StartText); return false; }
        pictureWarning = missing.Length == 1 ? $"Bilden från {FormatTime(edited.Taken(missing[0])!.SourceSeconds)} saknar en övertäckning. Ta om bilden."
            : $"{missing.Length} bilder saknar en övertäckning. Ta om bilderna.";
        SetMessage(pictureWarning, StatusKind.Error);
        return true;
    }

    private bool ValidRange(out double start, out double end)
    {
        start = (double)rangeStart.Value; end = (double)rangeEnd.Value;
        if (end > start && start >= 0 && end <= Project.DurationSeconds) return true;
        ShowError("Tidsintervallet går inte att använda", "Välj ett tidsintervall där Till är större än Från och ligger inom originalvideon.");
        return false;
    }
    private void AddCut()
    {
        if (!ValidRange(out var start, out var end)) return;
        var count = Project.Cuts.Count;
        ApplyEdit(video => video.Cuts.Add(new(start, end)));
        if (Project.Cuts.Count > count) timeline.Selection = new(TimelinePart.Cut, count);
    }
    private void RemoveCut()
    {
        var index = cuts.SelectedIndex;
        if (index >= 0) ApplyEdit(video => video.Cuts.RemoveAt(index));
    }
    private void AddCover()
    {
        if (!ValidRange(out var start, out var end)) return;
        var x = (int)coverX.Value; var y = (int)coverY.Value;
        var width = (int)coverWidth.Value; var height = (int)coverHeight.Value;
        if (width <= 0 || height <= 0 || x + width > Project.Width || y + height > Project.Height)
        {
            ShowError("Rektangeln går inte att använda", "Välj en rektangel med bredd och höjd inom videobilden."); return;
        }
        var count = Project.Redactions.Count;
        ApplyEdit(video => video.Redactions.Add(new(start, end, x, y, width, height)));
        if (Project.Redactions.Count > count) timeline.Selection = new(TimelinePart.Cover, count);
    }
    private void RemoveCover()
    {
        var index = covers.SelectedIndex;
        if (index >= 0) ApplyEdit(video => video.Redactions.RemoveAt(index));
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
        timeline.Duration = Project.DurationSeconds;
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
            TimelinePart.Cut => timeline.Cuts.Count != Project.Cuts.Count,
            TimelinePart.Cover => timeline.Covers.Count != Project.Redactions.Count,
            _ => false,
        };
        if (changed) timeline.Selection = TimelineSelection.None;
        timeline.Kept = new(Project.TrimStart, Project.TrimEnd);
        timeline.SetCuts(Project.Cuts.Select(cut => new TimelineRange(cut.Start, cut.End)));
        timeline.SetCovers(Project.Redactions.Select(cover => new TimelineCover(cover.Start, cover.End)));
        timeline.SetMarks(Project.Bookmarks.Select(time => new TimelineMark(time, capturedImages >= Project.Bookmarks.Count || openedMarks.Contains(time))));
        if (RangeOf(timeline.Selection) is { } range && timeline.Selection.Part is TimelinePart.Cut or TimelinePart.Cover) SetRangeFields(range);
        timeline.Interval = MarkedInterval();
    }

    private TimelineRange? RangeOf(TimelineSelection part) => part.Part switch
    {
        TimelinePart.Cut when part.Index < Project.Cuts.Count => new(Project.Cuts[part.Index].Start, Project.Cuts[part.Index].End),
        TimelinePart.Cover when part.Index < Project.Redactions.Count => new(Project.Redactions[part.Index].Start, Project.Redactions[part.Index].End),
        TimelinePart.Kept => new(Project.TrimStart, Project.TrimEnd),
        TimelinePart.Interval => timeline.Interval,
        _ => null,
    };

    // Från and Till are drawn when they mark something of their own: neither the whole video nor a part that is already there.
    private TimelineRange? MarkedInterval()
    {
        double start = (double)rangeStart.Value, end = (double)rangeEnd.Value;
        bool Same(double from, double to) => Math.Abs(from - start) < 0.0005 && Math.Abs(to - end) < 0.0005;
        if (end <= start || Same(0, Project.DurationSeconds) || Same(Project.TrimStart, Project.TrimEnd)
            || Project.Cuts.Any(cut => Same(cut.Start, cut.End)) || Project.Redactions.Any(cover => Same(cover.Start, cover.End))) return null;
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
            case TimelinePart.Kept: ApplyEdit(video => { video.TrimStart = range.Start; video.TrimEnd = range.End; }); break;
            case TimelinePart.Cut: ApplyEdit(video => video.Cuts[part.Index] = new(range.Start, range.End)); break;
            case TimelinePart.Cover: ApplyEdit(video => video.Redactions[part.Index] = video.Redactions[part.Index] with { Start = range.Start, End = range.End }); break;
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
            if (part.Part == TimelinePart.Cover) { var cover = Project.Redactions[part.Index]; ShowRectangle(new(cover.X, cover.Y, cover.Width, cover.Height)); }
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
        if (bookmarks.SelectedIndex >= 0 && bookmarks.SelectedIndex < Project.Bookmarks.Count)
            SetPosition(Project.Bookmarks[bookmarks.SelectedIndex]);
    }
    private void OpenBookmark()
    {
        var index = bookmarks.SelectedIndex;
        if (index < 0 || index >= Project.Bookmarks.Count) return;
        var time = Project.Bookmarks[index];
        SeekBookmark();
        _ = StartOperationAsync("Hämtar markerad bildruta…", async token => { await OpenFrameAsync(token); openedMarks.Add(time); SyncControls(); });
    }
}
