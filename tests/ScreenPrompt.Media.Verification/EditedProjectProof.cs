using ScreenPrompt.Media;

internal static partial class Program
{
    private static async Task RunEditedProjectProofs()
    {
        await Run("rules.kept-duration-follows-output-duration", () =>
        {
            var p = Model(); p.TrimStart = .25; p.TrimEnd = 2.75; p.Cuts = [new(1.25, 2), new(1, 1.5), new(.5, .75)];
            Require(Math.Abs(Timeline.KeptDuration(p) - Timeline.OutputDuration(p)) < 1e-9, "The shown length differs from the exported length");
            p.Cuts = [new(0, 3)]; Require(Timeline.KeptDuration(p) == 0, "A fully removed video has a length");
            p.Cuts = []; p.TrimStart = 2; p.TrimEnd = 1; Require(Timeline.KeptDuration(p) == 0, "Reversed trim has a length");
            p.TrimStart = -1; p.TrimEnd = 9; Require(Timeline.KeptDuration(p) == 3, "Times outside the video are not clamped");
            return Task.CompletedTask;
        });
        await Run("rules.project-files-cannot-be-replaced", () =>
        {
            var p = Model(); string At(string name) => Path.Combine(root, name);
            p.AudioTracks = [new("microphone", At("microphone.wav"))]; p.Overlays = [new(0, 1, At("overlay.png"))]; p.SelectedImagePaths = [At("picture.png")];
            foreach (var name in new[] { "SOURCE.mp4", "microphone.wav", "overlay.png", "picture.png" }) Require(p.UsesFile(At(name)), name + " is not protected");
            Require(p.UsesFile(Path.Combine(root, "x", "..", "source.mp4")) && !p.UsesFile(At("new.mp4")), "Path comparison");
            return Task.CompletedTask;
        });
        await Run("edited-video.renders-once-per-edit", VerifyEditedVideo);
        await Run("edited-project.undo-redo-and-prompt", VerifyUndo);
        await Run("edited-project.rejected-edit-changes-nothing", () =>
        {
            var edited = new EditedProject(Model()); edited.MarkSaved("x"); var changes = 0; edited.Changed += _ => changes++;
            var prompt = edited.Current.Prompt;
            Require(!edited.Edit(p => p.Cuts.Add(new(0, 3))), "An edit that removes the whole video was accepted");
            Require(edited.Current.Cuts.Count == 0 && edited.UndoCount == 0 && !edited.HasUnsavedWork && changes == 0 && ReferenceEquals(prompt, edited.Current.Prompt), "A rejected edit left traces");
            return Task.CompletedTask;
        });
        await Run("edited-project.pictures-and-events", VerifyPictures);
        await Run("edited-project.save-keeps-later-changes-unsaved", VerifyUnsavedWork);
        await Run("edited-project.transcript-state", VerifyTranscriptState);
    }

    private static async Task VerifyEditedVideo()
    {
        var directory = Path.Combine(root, "edited-video"); Directory.CreateDirectory(directory);
        var video = new EditedVideo(Engine, directory); var p = Model(); p.Cuts = [new(1, 2)];
        var first = await video.EnsureAsync(p); var written = File.GetLastWriteTimeUtc(first.Path);
        Require(first.Encoder is not null, "The encoder is unknown after a render");
        p.Prompt.Draft = "Ny text"; p.Prompt.Language = "sv"; p.SelectedImagePaths = [Path.Combine(root, "overlay.png")]; p.Bookmarks = [.5]; p.TranscribeMicrophone = false;
        Require(await video.EnsureAsync(p) == first && File.GetLastWriteTimeUtc(first.Path) == written, "A prompt change rendered the video again");
        Require((await new EditedVideo(Engine, directory).EnsureAsync(p)).Encoder is null, "An existing file claims a known encoder");
        var names = new HashSet<string> { EditedVideo.Fingerprint(p) };
        var overlay = Path.Combine(root, "overlay.png"); var sound = Path.Combine(root, "microphone.wav");
        foreach (var change in new Action<VideoProject>[] { x => x.TrimStart = .1, x => x.TrimEnd = 2.9, x => x.Cuts = [], x => x.Redactions = [new(0, 1, 0, 0, 8, 8)],
            x => x.Overlays = [new(0, 1, overlay)], x => x.AudioTracks = [new("microphone", sound)], x => x.IncludeMicrophone = false, x => x.IncludeSystemAudio = false })
        {
            var changed = p.Snapshot(); change(changed);
            Require(names.Add(EditedVideo.Fingerprint(changed)), $"Edit {names.Count} would reuse the old video");
        }
        p.Cuts = [new(0, 3)]; await ThrowsAsync<InvalidOperationException>(() => video.EnsureAsync(p));
    }

    private static Task VerifyUndo()
    {
        var edited = new EditedProject(Model()); var prompt = edited.Current.Prompt; var pictures = edited.Current.SelectedImagePaths;
        Require(!edited.Undo() && !edited.Redo(), "Empty history");
        Require(edited.Edit(p => p.TrimStart = .5) && edited.Edit(p => p.Cuts.Add(new(1, 2))), "Edits were rejected");
        edited.EditPrompt(p => p.Draft = "Text"); edited.AddPicture("a.png");
        Require(edited.Undo() && edited.Current.Cuts.Count == 0 && edited.Current.TrimStart == .5, "Undo took the wrong step");
        Require(edited.Undo() && edited.Current.TrimStart == 0, "Second undo");
        Require(ReferenceEquals(prompt, edited.Current.Prompt) && ReferenceEquals(pictures, edited.Current.SelectedImagePaths) && prompt.Draft == "Text" && pictures.Count == 1, "Undo touched the prompt or the pictures");
        Require(edited.Redo() && edited.Redo() && edited.Current.Cuts.Count == 1 && !edited.Redo(), "Redo");
        edited.Undo(); edited.Edit(p => p.TrimEnd = 2.5); Require(!edited.Redo(), "A new edit kept the redo history");
        for (var i = 0; i < 50; i++) edited.Edit(p => p.TrimStart += .01);
        Require(edited.UndoCount == 40, "Undo history is not limited to 40 steps");
        while (edited.Undo()) { }
        Require(Math.Abs(edited.Current.TrimStart - .6) < 1e-6, "The limit removed the newest steps");
        return Task.CompletedTask;
    }

    private static Task VerifyPictures()
    {
        var edited = new EditedProject(Model()); List<ProjectChange> changes = []; edited.Changed += changes.Add;
        edited.AddPicture("a.png"); edited.AddPicture("b.png"); edited.EditPrompt(p => p.SelectedImagePaths = ["b.png"]);
        edited.ReplacePicture("b.png", "c.png"); edited.Edit(p => p.TrimStart = 1);
        Require(edited.Current.SelectedImagePaths.SequenceEqual(["a.png", "c.png"]) && edited.Current.Prompt.SelectedImagePaths.SequenceEqual(["c.png"]), "A marked picture lost its place");
        Require(changes.SequenceEqual([ProjectChange.Pictures, ProjectChange.Pictures, ProjectChange.Prompt, ProjectChange.Pictures, ProjectChange.Video]), "Events: " + string.Join(", ", changes));
        return Task.CompletedTask;
    }

    private static async Task VerifyUnsavedWork()
    {
        var edited = new EditedProject(Model()); Require(edited.HasUnsavedWork && edited.SavedPath is null, "A new recording counts as saved");
        var path = Path.Combine(root, "edited.screenprompt");
        await edited.SaveAsync(path); Require(!edited.HasUnsavedWork && edited.SavedPath == path && File.Exists(path), "Save");
        List<ProjectChange> changes = []; edited.Changed += changes.Add;
        edited.MarkUnsaved(); edited.MarkUnsaved(); Require(edited.HasUnsavedWork && changes.SequenceEqual([ProjectChange.Unsaved]), "Only the first marking should be reported");
        var saving = edited.SaveAsync(path); edited.EditPrompt(p => p.Draft = "Under sparandet"); await saving;
        Require(edited.HasUnsavedWork, "A change during the save counts as saved");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await ThrowsAsync<OperationCanceledException>(() => edited.SaveAsync(path, cancelled.Token)); Require(edited.HasUnsavedWork, "A cancelled save counts as saved");
    }

    private static Task VerifyTranscriptState()
    {
        var project = Model(); project.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav"))];
        var edited = new EditedProject(project); Require(edited.Transcript == TranscriptState.None, "No transcript");
        edited.EditPrompt(p => p.OriginalTranscript = Transcript() with { SourceFingerprint = MediaEngine.GetTranscriptionFingerprint(edited.Current) });
        Require(edited.Transcript == TranscriptState.Current, "Fresh transcript");
        edited.Edit(p => p.Cuts.Add(new(1, 2))); Require(edited.Transcript == TranscriptState.Outdated, "Removed speech is not reported");
        edited.Undo(); Require(edited.Transcript == TranscriptState.Current, "Undo did not restore the transcript state");
        edited.Current.TrimStart = double.NaN; Require(edited.Transcript == TranscriptState.Unknown, "Unreadable times");
        return Task.CompletedTask;
    }
}
