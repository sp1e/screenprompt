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
        await Run("edited-project.picture-covers", VerifyPictureCovers);
        await Run("edited-project.picture-facts-survive-saving", VerifyPictureFacts);
        await Run("edited-project.save-keeps-later-changes-unsaved", VerifyUnsavedWork);
        await Run("edited-project.transcript-state", VerifyTranscriptState);
        await Run("edited-project.progress", VerifyProgress);
    }

    private static async Task VerifyEditedVideo()
    {
        var directory = Path.Combine(root, "edited-video"); Directory.CreateDirectory(directory);
        var video = new EditedVideo(Engine, directory); var p = Model(); p.Cuts = [new(1, 2)];
        var first = await video.EnsureAsync(p); var written = File.GetLastWriteTimeUtc(first.Path);
        Require(first.Encoder is not null, "The encoder is unknown after a render");
        p.Prompt.Draft = "Ny text"; p.Prompt.Language = "sv"; p.SelectedImagePaths = [Path.Combine(root, "overlay.png")]; p.TakenPictures = [TakenPicture.FromRecording(1, p.SelectedImagePaths[0])]; p.Bookmarks = [.5]; p.TranscribeMicrophone = false;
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
        edited.EditPrompt(p => p.Draft = "Text"); edited.AddPicture(TakenPicture.FromRecording(1, "a.png"));
        Require(edited.Undo() && edited.Current.Cuts.Count == 0 && edited.Current.TrimStart == .5, "Undo took the wrong step");
        Require(edited.Undo() && edited.Current.TrimStart == 0, "Second undo");
        Require(ReferenceEquals(prompt, edited.Current.Prompt) && ReferenceEquals(pictures, edited.Current.SelectedImagePaths) && prompt.Draft == "Text" && pictures.Count == 1 && edited.Taken("a.png") is not null, "Undo touched the prompt or the pictures");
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
        edited.AddPicture(TakenPicture.FromRecording(1, "a.png")); edited.AddPicture(TakenPicture.FromRecording(2, "b.png")); edited.EditPrompt(p => p.SelectedImagePaths = ["b.png"]);
        edited.ReplacePicture("b.png", "c.png", []); edited.Edit(p => p.TrimStart = 1);
        Require(edited.Current.SelectedImagePaths.SequenceEqual(["a.png", "c.png"]) && edited.Current.Prompt.SelectedImagePaths.SequenceEqual(["c.png"]), "A marked picture lost its place");
        Require(changes.SequenceEqual([ProjectChange.Pictures, ProjectChange.Pictures, ProjectChange.Prompt, ProjectChange.Pictures, ProjectChange.Video]), "Events: " + string.Join(", ", changes));
        return Task.CompletedTask;
    }

    private static Task VerifyPictureCovers()
    {
        var edited = new EditedProject(Model());
        edited.Edit(p => p.Redactions.Add(new(0, 2, 10, 10, 20, 20)));
        edited.AddPicture(TakenPicture.FromVideo(edited.Current, 1, "frame.png")); edited.AddPicture(TakenPicture.FromRecording(1, "recorded.png"));
        edited.Current.SelectedImagePaths.Add("old.png");
        PictureCover Cover(string path) => edited.CoverOf(path);
        Require(Cover("frame.png") == PictureCover.Complete, "A cover that was there when the picture was taken is reported");
        Require(Cover("recorded.png") == PictureCover.Missing && Cover("old.png") == PictureCover.Unknown, "A raw or an undescribed picture counts as covered");
        edited.Edit(p => p.Redactions.Add(new(.5, 1.5, 15, 15, 30, 10)));
        Require(Cover("frame.png") == PictureCover.Missing, "A later cover is not reported");
        // The first cover already hides 15 to 30. A cover drawn in the picture hides the rest.
        edited.ReplacePicture("frame.png", "drawn.png", [new(30, 15, 15, 10)]);
        Require(Cover("drawn.png") == PictureCover.Complete && edited.Taken("drawn.png") is { Marked: true, Covers.Count: 1 }, "A cover drawn in the picture does not count");
        edited.ReplacePicture("drawn.png", "erased.png", []); Require(Cover("erased.png") == PictureCover.Missing, "An erased cover still counts");
        edited.Undo(); Require(Cover("erased.png") == PictureCover.Complete, "Undo of the cover keeps the warning");
        edited.Edit(p => p.Redactions.Add(new(1.01, 1.5, 0, 0, 90, 90))); Require(Cover("erased.png") == PictureCover.Complete, "A cover at another time is reported");
        edited.Edit(p => p.Redactions.Clear()); Require(Cover("recorded.png") == PictureCover.Complete && Cover("old.png") == PictureCover.Complete, "A video without covers gives a warning");
        // The recorder clock differs a little from the finished file.
        edited.Edit(p => p.Redactions.Add(new(1.2, 2, 0, 0, 20, 20))); Require(Cover("recorded.png") == PictureCover.Missing, "The recorder clock is trusted to the millisecond");
        return Task.CompletedTask;
    }

    private static async Task VerifyPictureFacts()
    {
        var overlay = Path.Combine(root, "overlay.png"); var edited = new EditedProject(Model());
        edited.Edit(p => p.Redactions.Add(new(0, 2, 10, 10, 20, 20)));
        edited.AddPicture(TakenPicture.FromVideo(edited.Current, 1, overlay) with { Marked = true, Drawn = [new(1, 2, 3, 4)] });
        var path = Path.Combine(root, "facts.screenprompt"); await edited.SaveAsync(path);
        var opened = new EditedProject(await ProjectStore.OpenAsync(path, Path.Combine(root, "facts")));
        var picture = opened.Current.SelectedImagePaths.Single(); var taken = opened.Taken(picture);
        Require(taken is { Origin: PictureOrigin.Frame, SourceSeconds: 1, Marked: true } && taken.Covers.SequenceEqual([new(10, 10, 20, 20)]) && taken.Drawn.SequenceEqual([new(1, 2, 3, 4)]), "How the picture was taken is lost in the project file");
        Require(opened.CoverOf(picture) == PictureCover.Complete, "The opened picture is reported");
        opened.Edit(p => p.Redactions.Add(new(0, 2, 50, 50, 10, 10))); Require(opened.CoverOf(picture) == PictureCover.Missing, "A cover added after opening is not reported");
        var older = Path.Combine(root, "facts-older.screenprompt"); await RewriteManifest(path, older, node => ((System.Text.Json.Nodes.JsonObject)node["Project"]!).Remove("TakenPictures"));
        var old = new EditedProject(await ProjectStore.OpenAsync(older, Path.Combine(root, "facts"))); Require(old.CoverOf(old.Current.SelectedImagePaths.Single()) == PictureCover.Unknown, "An older project claims to know its pictures");
        foreach (var broken in new Action<VideoProject>[] { p => p.TakenPictures.Add(p.TakenPictures[0]), p => p.TakenPictures[0] = p.TakenPictures[0] with { Path = "other.png" },
            p => p.TakenPictures[0] = p.TakenPictures[0] with { SourceSeconds = double.NaN }, p => p.TakenPictures[0] = p.TakenPictures[0] with { Covers = [new(0, 0, 0, 1)] }, p => p.TakenPictures = null! })
        { var bad = edited.Current.Snapshot(); broken(bad); Throws<ArgumentException>(() => Timeline.Validate(bad)); }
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

    private static async Task VerifyProgress()
    {
        var work = Path.Combine(root, "progress");
        var project = Model(); project.SourcePath = Path.Combine(work, "recording.mp4"); project.AudioTracks = [new("microphone", Path.Combine(root, "microphone.wav"))];
        var edited = new EditedProject(project);
        Require(edited.Prompt == PromptState.NoTranscript, "A new project");
        edited.EditPrompt(p => p.Draft = "Skriven för hand"); Require(edited.Prompt == PromptState.Ready, "A text written without a transcript");
        edited.EditPrompt(p => { p.Draft = " "; p.OriginalTranscript = Transcript() with { SourceFingerprint = MediaEngine.GetTranscriptionFingerprint(edited.Current) }; });
        Require(edited.Prompt == PromptState.NoText, "A transcript without a text");
        edited.EditPrompt(p => p.Draft = "Text"); Require(edited.Prompt == PromptState.Ready, "A text with a current transcript");
        edited.Edit(p => p.Cuts.Add(new(1, 2))); Require(edited.Prompt == PromptState.Outdated, "Removed speech is hidden behind the finished text");
        edited.Undo(); Require(edited.Prompt == PromptState.Ready, "Undo did not restore the prompt state");

        Require(edited.IsNewRecording(work) && !edited.IsNewRecording(work + "-other") && !edited.IsNewRecording(Path.Combine(root, "prog")), "Which work folder the recording belongs to");
        edited.MarkSaved(Path.Combine(root, "progress.screenprompt")); Require(!edited.IsNewRecording(work), "A saved project counts as a new recording");
        await Task.CompletedTask;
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
