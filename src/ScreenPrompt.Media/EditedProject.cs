namespace ScreenPrompt.Media;

/// <summary>What a change concerned, so that each window only redraws what it shows.</summary>
public enum ProjectChange { Video, Pictures, Prompt, Saved, Unsaved }

public enum TranscriptState { None, Current, Outdated, Unknown }

/// <summary>How far the prompt has come. A transcript that no longer holds comes first, because the text may quote what has been removed.</summary>
public enum PromptState { NoTranscript, NoText, Outdated, Ready }

/// <summary>A project that is being edited: its undo history, whether work is unsaved and where it was saved. The windows change the project
/// only through this module, so no window has to remember what must follow a change. Used from one thread, the window's.</summary>
public sealed class EditedProject(VideoProject project)
{
    private const int UndoSteps = 40;
    private readonly LinkedList<VideoProject> undo = [];
    private readonly LinkedList<VideoProject> redo = [];
    private int version;
    private int savedVersion = -1;

    /// <summary>The project as it is now. Undo replaces it, so read it again after every change. Read only: changes go through the methods.</summary>
    public VideoProject Current { get; private set; } = project;
    public string? SavedPath { get; private set; }
    /// <summary>True from the start: a new recording is unsaved work until SaveAsync or MarkSaved.</summary>
    public bool HasUnsavedWork => version != savedVersion;
    public int UndoCount => undo.Count;
    public int RedoCount => redo.Count;
    public event Action<ProjectChange>? Changed;

    /// <summary>Changes the video with one undo step. Returns false, with the project as it was, when the change leaves no valid video.</summary>
    public bool Edit(Action<VideoProject> change)
    {
        var before = Current.Snapshot();
        change(Current);
        try { _ = Timeline.KeepRanges(Current); }
        catch (ArgumentException) { Restore(before); return false; }
        undo.AddLast(before);
        if (undo.Count > UndoSteps) undo.RemoveFirst();
        redo.Clear();
        Touch(ProjectChange.Video);
        return true;
    }

    public bool Undo() => Step(undo, redo);
    public bool Redo() => Step(redo, undo);

    /// <summary>Changes the prompt, its transcript or its pictures. Undo leaves the prompt alone.</summary>
    public void EditPrompt(Action<PromptWorkspace> change)
    {
        change(Current.Prompt);
        Touch(ProjectChange.Prompt);
    }

    public void AddPicture(TakenPicture picture)
    {
        Current.SelectedImagePaths.Add(picture.Path);
        Current.TakenPictures.Add(picture);
        Touch(ProjectChange.Pictures);
    }

    /// <summary>Markings give a picture a new file. It keeps its place in the project and in the prompt. Drawn are all covers that the picture now has from the image editor.</summary>
    public void ReplacePicture(string path, string replacement, IReadOnlyList<CoverArea> drawn)
    {
        if (Current.TakenPictures.FindIndex(taken => SamePath(taken.Path, path)) is >= 0 and var description)
            Current.TakenPictures[description] = Current.TakenPictures[description] with { Path = replacement, Marked = true, Drawn = drawn };
        foreach (var list in new[] { Current.SelectedImagePaths, Current.Prompt.SelectedImagePaths })
            if (list.IndexOf(path) is >= 0 and var index) list[index] = replacement;
        Touch(ProjectChange.Pictures);
    }

    /// <summary>How a picture was taken, or null for a picture from an older project.</summary>
    public TakenPicture? Taken(string path) => Current.TakenPictures.Find(taken => SamePath(taken.Path, path));

    /// <summary>Whether a picture hides what the video hides now. Without covers in the video every picture is complete.</summary>
    public PictureCover CoverOf(string path) => Current.Redactions.Count == 0 ? PictureCover.Complete
        : Taken(path) is not { } taken ? PictureCover.Unknown : taken.Misses(Current.Redactions) ? PictureCover.Missing : PictureCover.Complete;

    /// <summary>Work outside the project file, such as markings in an open image editor. Raises Changed only when the saved project becomes outdated.</summary>
    public void MarkUnsaved()
    {
        var first = !HasUnsavedWork;
        version++;
        if (first) Changed?.Invoke(ProjectChange.Unsaved);
    }

    /// <summary>A change made while the file is written stays unsaved work.</summary>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var saving = version;
        await ProjectStore.SaveAsync(Current, path, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Saved(path, saving);
    }
    public void MarkSaved(string path) => Saved(path, version);

    /// <summary>Whether the transcript still matches the sound and the times that remain. Unknown when the project's times or sources cannot be read.</summary>
    public TranscriptState Transcript
    {
        get
        {
            if (Current.Prompt.OriginalTranscript is not { } transcript) return TranscriptState.None;
            try
            {
                return string.Equals(transcript.SourceFingerprint, MediaEngine.GetTranscriptionFingerprint(Current), StringComparison.OrdinalIgnoreCase)
                    ? TranscriptState.Current : TranscriptState.Outdated;
            }
            catch (ArgumentException) { return TranscriptState.Unknown; }
        }
    }

    public PromptState Prompt => Transcript is TranscriptState.Outdated or TranscriptState.Unknown ? PromptState.Outdated
        : !string.IsNullOrWhiteSpace(Current.Prompt.Draft) ? PromptState.Ready
        : Current.Prompt.OriginalTranscript is null ? PromptState.NoTranscript : PromptState.NoText;

    /// <summary>Whether the video was recorded into this work folder and has not been saved as a project. Other videos were opened.</summary>
    public bool IsNewRecording(string workFolder) => SavedPath is null
        && Path.GetFullPath(Current.SourcePath).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(workFolder)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private bool Step(LinkedList<VideoProject> from, LinkedList<VideoProject> to)
    {
        if (from.Last is not { } last) return false;
        from.RemoveLast();
        to.AddLast(Current.Snapshot());
        Restore(last.Value);
        Touch(ProjectChange.Video);
        return true;
    }

    // The prompt and the pictures have no undo of their own, so they survive every step of the video.
    private void Restore(VideoProject earlier)
    {
        earlier.Prompt = Current.Prompt;
        earlier.SelectedImagePaths = Current.SelectedImagePaths;
        earlier.TakenPictures = Current.TakenPictures;
        Current = earlier;
    }
    private void Saved(string path, int saved)
    {
        SavedPath = path; savedVersion = saved;
        Changed?.Invoke(ProjectChange.Saved);
    }
    private void Touch(ProjectChange change)
    {
        version++;
        Changed?.Invoke(change);
    }
}
