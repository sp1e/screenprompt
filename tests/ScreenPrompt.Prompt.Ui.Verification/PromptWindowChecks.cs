using System.Reflection;
using ScreenPrompt;
using ScreenPrompt.Media;
using ScreenPrompt.Transcription;

/// <summary>Checks the prompt review, the image editor and the dialogs as windows: the band, the states, the sizes and the questions.
/// Nothing reaches the clipboard, a service or the user's files.</summary>
internal static class PromptWindowChecks
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static Action<string, bool> record = (_, _) => { };

    public static void Run(string run, Action<string, bool> recorder)
    {
        record = recorder;
        CheckBand(run);
        CheckNavigation(run);
        CheckJobs(run);
        CheckMissingModel(run);
        CheckQuestion(run);
        CheckShapes(run);
        CheckMoving(run);
        CheckThumbnails(run);
        CheckEditor();
        CheckEditorBand();
        CheckEditorFooter();
        CheckTextDialog();
        CheckExternalWindow();
        CheckSizes(run);
        CheckRealQuestions(run);
        PromptLayoutChecks.Run(run, recorder);
        CheckResources(run);
    }

    internal static VideoProject Project(string run, int pictures = 3)
    {
        var paths = PromptProof.Pictures(run, pictures);
        var project = new VideoProject { SourcePath = Path.Combine(run, "synthetic-only.mp4"), DurationSeconds = 42, Width = 1280, Height = 720, TrimEnd = 42, SelectedImagePaths = [.. paths] };
        project.Prompt.SelectedImagePaths = [.. paths];
        project.Prompt.Draft = "Synthetic draft";
        project.Prompt.OriginalTranscript = new("Synthetic words.", [new(0, 1, "Synthetic words.")], "sv", "synthetic", new('A', 64), new('B', 64), ["microphone"],
            MediaEngine.GetTranscriptionFingerprint(project), DateTimeOffset.UtcNow);
        return project;
    }
    internal static PromptReviewForm Window(VideoProject project, string run, PromptTranscriptionOperation? transcribe = null)
    {
        var form = new PromptReviewForm(new EditedProject(project), run, transcribe ?? ((_, _, _, _, _, _, _) => throw new IOException("Synthetic failure.")));
        PromptProof.Model(form, true);
        form.CopyBundle = (_, _) => { };
        return form;
    }
    private static T Named<T>(Control parent, string name) where T : Control => PromptProof.Named<T>(parent, name);
    internal static IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(control => All(control).Prepend(control));
    private static WayBand Band(Control form) => All(form).OfType<WayBand>().Single();
    internal static void Key(Form form, Keys keys)
    {
        object[] arguments = [new Message(), keys];
        form.GetType().GetMethod("ProcessCmdKey", Hidden)!.Invoke(form, arguments);
    }

    private static void CheckBand(string run)
    {
        var project = Project(run);
        using var form = PromptProof.Show(Window(project, run));
        var band = Band(form);
        record("The band says what is recorded, chosen and ready", band.StatusOf(WayStop.Record) == "42 s inspelat" && band.StatusOf(WayStop.Review) == "3 bilder valda" && band.StatusOf(WayStop.HandOver) == "Text klar");
        Named<CheckedListBox>(form, "promptImages").SetItemChecked(0, false);
        record("The band follows the chosen pictures", band.StatusOf(WayStop.Review) == "2 bilder valda");
        Named<TextBox>(form, "promptDraft").Text = "";
        record("The band says when the prompt has no text", band.StatusOf(WayStop.HandOver) == "Ingen text");
        project.Cuts.Add(new(1, 2));
        form.RefreshSources();
        record("The band says when the transcript is out of date", band.StatusOf(WayStop.HandOver) == "Transkript inaktuellt");
        record("The band words cover minutes, one picture and none", PromptWords.Recorded(125) == "2 min 5 s inspelat" && PromptWords.Recorded(0.2) == "1 s inspelat"
            && PromptWords.Chosen(0) == "Inga bilder valda" && PromptWords.Chosen(1) == "1 bild vald" && PromptWords.Marks(1) == "1 markering");
    }

    private static void CheckNavigation(string run)
    {
        using (var alone = PromptProof.Show(Window(Project(run), run)))
            record("Stops without a listener or an owner are dimmed", !Band(alone).IsStopEnabled(WayStop.Record) && !Band(alone).IsStopEnabled(WayStop.Review));
        int recorded = 0, review = 0;
        using var form = Window(Project(run), run);
        form.RecordRequested += (_, _) => recorded++;
        form.ReviewRequested += (_, _) => review++;
        PromptProof.Show(form);
        Band(form).Activate((int)WayStop.Record);
        Band(form).Activate((int)WayStop.Review);
        record("The band asks its owner to go to recording and review", recorded == 1 && review == 1);
        using var owner = new Form();
        PromptProof.Show(owner);
        using var owned = Window(Project(run), run);
        owned.DiagnosticMode = true; owned.ShowInTaskbar = false; owned.StartPosition = FormStartPosition.Manual; owned.Location = new(-30000, -30000); owned.Opacity = 0;
        owned.Show(owner);
        record("Review stays available when only an owner exists", Band(owned).IsStopEnabled(WayStop.Review));
    }

    private static void CheckJobs(string run)
    {
        record("Progress texts get the right mark", PromptReviewForm.KindOf("Transkriberar ljudet…") == StatusKind.Busy && PromptReviewForm.KindOf("Inget tal hittades.") == StatusKind.Info
            && PromptReviewForm.KindOf("Transkriptet är klart för granskning.") == StatusKind.Done);
        var project = Project(run);
        using var form = PromptProof.Show(Window(project, run, async (_, _, _, _, _, _, token) => { await Task.Delay(Timeout.Infinite, token); throw new OperationCanceledException(token); }));
        var status = Named<PromptStatus>(form, "jobStatus");
        var start = Named<Button>(form, "transcribe");
        var stop = Named<Button>(form, "cancelTranscription");
        record("Nothing turns and no cancel button shows before a job", !status.Turning && !stop.Visible);
        start.PerformClick(); Application.DoEvents();
        record("A job turns the mark, shows cancel and says so in the band", status.Turning && status.Kind == StatusKind.Busy && stop.Visible && Band(form).StatusOf(WayStop.HandOver) == "Transkriberar");
        record("A job locks the pictures and the choices but not the text or the copying", !Named<Control>(form, "promptImages").Enabled && !Named<Control>(form, "provider").Enabled && !Named<Control>(form, "regenerateDraft").Enabled
            && Named<Control>(form, "promptDraft").Enabled && Named<Control>(form, "copyCombined").Enabled);
        stop.PerformClick();
        Wait(() => !stop.Enabled);
        record("The timer behind the mark stops with the job", !status.Turning && status.Kind == StatusKind.Info && start.Enabled && !stop.Visible);
    }

    private static void CheckMissingModel(string run)
    {
        using var form = PromptProof.Show(Window(Project(run), run));
        typeof(PromptReviewForm).GetField("injectedTranscriber", Hidden)!.SetValue(form, false);
        PromptProof.Model(form, false);
        var install = Named<Button>(form, "installModel");
        record("Without the local model the install button stands in the place of the transcription", install.Visible && !Named<Button>(form, "transcribe").Enabled && !Named<Button>(form, "transcribe").Visible && !Named<Control>(form, "modelStatus").Visible);
        Named<ComboBox>(form, "provider").SelectedIndex = 1;
        record("The external service needs no local model", !install.Visible && Named<Button>(form, "transcribe") is { Enabled: true, Visible: true } && Named<CheckBox>(form, "externalConsent").Visible && Named<Button>(form, "configureExternal").Visible);
        var asked = 0;
        Named<ComboBox>(form, "provider").SelectedIndex = 0;
        form.Ask = _ => { asked++; return DialogResult.Cancel; };
        install.PerformClick();
        record("Installing asks first and the safe answer downloads nothing", asked == 1 && install.Enabled);
    }

    private static void CheckQuestion(string run)
    {
        var project = Project(run);
        using var form = PromptProof.Show(Window(project, run));
        var draft = Named<TextBox>(form, "promptDraft");
        var answer = DialogResult.No;
        var asked = 0;
        form.Ask = _ => { asked++; return answer; };
        Named<Button>(form, "regenerateDraft").PerformClick();
        record("A new suggestion asks first and the safe answer keeps the text", asked == 1 && draft.Text == "Synthetic draft" && project.Prompt.Draft == draft.Text);
        answer = DialogResult.Yes;
        Named<Button>(form, "regenerateDraft").PerformClick();
        record("Yes replaces the text with a suggestion from the original", asked == 2 && draft.Text.Contains("Synthetic words.", StringComparison.Ordinal) && project.Prompt.Draft == draft.Text);
    }

    private static void CheckShapes(string run)
    {
        var project = Project(run);
        using var form = PromptProof.Show(Window(project, run));
        var list = Named<UiCheckList>(form, "promptImages");
        var draft = Named<TextBox>(form, "promptDraft");
        list.SetItemChecked(1, false); list.SelectedIndex = 2;
        draft.Focus(); draft.Select(4, 3);
        form.ClientSize = new(Ui.Scale(form, 700), Ui.Scale(form, 900)); Application.DoEvents();
        var narrow = list.InRow && list.SelectedIndex == 2 && !list.GetItemChecked(1) && list.CheckedItems.Count == 2 && draft.SelectionStart == 4 && draft.SelectionLength == 3;
        record("A narrow window puts the pictures in a row and keeps choices, text and selection", narrow && draft.Text == "Synthetic draft");
        list.Focus();
        form.ClientSize = new(Ui.Scale(form, 1180), Ui.Scale(form, 788)); Application.DoEvents();
        record("A wide window brings the column back with the same choices", !list.InRow && list.SelectedIndex == 2 && !list.GetItemChecked(1) && list.CheckedItems.Count == 2 && project.Prompt.SelectedImagePaths.Count == 2);
    }

    private static void CheckMoving(string run)
    {
        var project = Project(run);
        var second = project.Prompt.SelectedImagePaths[1];
        using var form = PromptProof.Show(Window(project, run));
        var list = Named<UiCheckList>(form, "promptImages");
        list.SelectedIndex = 1;
        Named<Button>(form, "imageUp").PerformClick();
        record("Moving a picture renumbers the rows and changes the copy order", list.SelectedIndex == 0 && project.Prompt.SelectedImagePaths[0] == second
            && list.Items.Cast<UiListRow>().Select(row => row.Title).SequenceEqual(["Bild 1", "Bild 2", "Bild 3"]));
        Named<Button>(form, "imageUp").PerformClick();
        record("The first picture stays first", list.SelectedIndex == 0 && project.Prompt.SelectedImagePaths[0] == second);
    }

    private static void CheckThumbnails(string run)
    {
        var form = PromptProof.Show(Window(Project(run), run));
        PromptProof.Pump(form.ThumbnailsRead);
        var picture = (Bitmap)((UiListRow)Named<UiCheckList>(form, "promptImages").Items[0]!).Thumbnail!;
        record("Every row gets its picture", picture.GetPixel(picture.Width / 2, picture.Height / 2).A == 255);
        var close = form.CloseForParentAsync();
        PromptProof.Pump(close);
        var freed = false;
        try { _ = picture.Width; } catch (ArgumentException) { freed = true; }
        record("Closing frees the small pictures", form.IsDisposed && freed);
    }

    private static void CheckEditor()
    {
        using var editor = PromptProof.Show(PromptProof.Editor());
        var tools = All(editor).OfType<UiStrip>().Single(strip => strip.AccessibleName == "Ritverktyg");
        var widths = All(editor).OfType<UiStrip>().Single(strip => strip.AccessibleName == "Linjebredd i pixlar");
        var canvas = All(editor).OfType<AnnotationCanvas>().Single();
        record("The editor opens with the line width that the picture draws with", widths.SelectedIndex == 1 && canvas.StrokeWidth == 4);
        widths.SelectedIndex = 3;
        record("Choosing a line width changes the width on the picture", canvas.StrokeWidth == 12 && widths.ItemName(3) == "Linjebredd 12 px");
        record("The tools are one tight row of icons", !tools.ShowsNames && !widths.ShowsNames && tools.Width == Ui.Scale(editor, 36) * 7 && tools.Parent!.Height == Ui.Scale(editor, 48)
            && All(editor).OfType<UiButton>().Single(button => button.AccessibleName == "Gör om (Ctrl+Y)").Right < Ui.Scale(editor, 640));
        for (var i = 0; i < 6; i++)
        {
            Key(editor, Keys.D1 + i);
            if (tools.SelectedIndex != i || (int)canvas.Tool != i) { record($"Key {i + 1} chooses its tool", false); return; }
        }
        record("Keys 1 to 6 choose the tools", !canvas.Erasing);
        Key(editor, Keys.D7);
        record("Key 7 chooses the eraser", tools.SelectedIndex == 6 && canvas.Erasing && tools.ItemName(6) == "Sudda, tangent 7");
        tools.SelectedIndex = 2;
        record("Choosing in the row changes the tool on the picture", canvas.Tool == AnnotationTool.Rectangle && !canvas.Erasing);
        record("Tools name their key for screen readers", tools.ItemName(0) == "Penna, tangent 1");
        Key(editor, Keys.Control | Keys.Z);
        record("Undo changes the number in the band", Band(editor).StatusOf(WayStop.Review) == "2 markeringar");
        Key(editor, Keys.Control | Keys.Shift | Keys.Z);
        record("Redo brings the marking back", Band(editor).StatusOf(WayStop.Review) == "3 markeringar");
        CheckErasedEditor(editor);
        editor.ClientSize = new(Ui.Scale(editor, 640), Ui.Scale(editor, 500)); Application.DoEvents();
        var buttons = All(editor).OfType<UiButton>().Where(button => button.Visible).ToArray();
        record("The smallest editor keeps every button inside the window", buttons.Length == 6 && !tools.ShowsNames
            && buttons.All(button => button.Parent!.ClientRectangle.Contains(button.Bounds) && editor.ClientRectangle.Contains(editor.RectangleToClient(button.RectangleToScreen(button.ClientRectangle)))));
    }

    private static void CheckErasedEditor(EditorForm editor)
    {
        var document = (AnnotationDocument)typeof(EditorForm).GetField("document", Hidden)!.GetValue(editor)!;
        var undo = All(editor).OfType<UiButton>().Single(button => button.AccessibleName == "Ångra (Ctrl+Z)");
        document.Erase(document.Markings.ToArray());
        typeof(EditorForm).GetMethod("MarkEdited", Hidden)!.Invoke(editor, null);
        var empty = Band(editor).StatusOf(WayStop.Review);
        record("Undo is there when the last marking is erased", undo.Enabled && empty == "Inga markeringar");
        Key(editor, Keys.Control | Keys.Z);
        record("Undo brings the erased markings back", Band(editor).StatusOf(WayStop.Review) == "3 markeringar");
        CheckUndoInDrag(editor, document);
    }

    // Ctrl+Z in the middle of a drag takes the drag back and nothing else, and the picture is still as copied.
    private static void CheckUndoInDrag(EditorForm editor, AnnotationDocument document)
    {
        var canvas = All(editor).OfType<AnnotationCanvas>().Single(); var all = document.Markings.ToArray();
        void Mouse(string method, int x) => typeof(AnnotationCanvas).GetMethod(method, Hidden)!.Invoke(canvas, [new MouseEventArgs(MouseButtons.Left, 1, x, canvas.Height / 2, 0)]);
        void Drag() { Mouse("OnMouseDown", 0); Mouse("OnMouseMove", canvas.Width); }
        typeof(EditorForm).GetMethod("MarkDelivered", Hidden)!.Invoke(editor, ["Kopierad", "Bilden är kopierad."]);
        Key(editor, Keys.D7);
        Drag(); Key(editor, Keys.Control | Keys.Z); Mouse("OnMouseUp", canvas.Width);
        var kept = document.Markings.SequenceEqual(all) && !editor.HasUnsavedChanges && Band(editor).StatusOf(WayStop.HandOver) == "Kopierad";
        Drag(); Mouse("OnMouseUp", canvas.Width);
        var erased = document.Count < all.Length;
        Key(editor, Keys.Control | Keys.Z); Key(editor, Keys.D1);
        record("Undo in the middle of a drag takes back only the drag", kept && erased && document.Markings.SequenceEqual(all));
    }

    private static void CheckEditorBand()
    {
        using (var editor = new EditorForm(new AnnotationDocument(new Bitmap(320, 180))))
        {
            PromptProof.Show(editor);
            record("The screenshot editor says that nothing is copied", !Band(editor).IsStopEnabled(WayStop.Record) && Band(editor).StatusOf(WayStop.HandOver) == "Inte kopierad" && Band(editor).StatusOf(WayStop.Review) == "Inga markeringar");
        }
        var handed = 0;
        using var owned = new EditorForm(new AnnotationDocument(new Bitmap(320, 180)), ownerSaves: true);
        owned.HandOverRequested += (_, _) => handed++;
        PromptProof.Show(owned);
        var words = All(owned).OfType<PromptFooter>().Single().Status;
        record("The footer says that the owner saves the picture", words.Text == "320 × 180 px. Sparas när du stänger.");
        Band(owned).Activate((int)WayStop.HandOver);
        record("Hand over goes to the listener instead of the clipboard", handed == 1 && Band(owned).StatusOf(WayStop.HandOver) == "Sparas när du stänger");
        var path = Path.Combine(AppPaths.Root, "editor-check.png");
        Directory.CreateDirectory(AppPaths.Root);
        typeof(EditorForm).GetMethod("SaveImageTo", Hidden)!.Invoke(owned, [path]);
        record("Saving passes the last stop", File.Exists(path) && Band(owned).StatusOf(WayStop.HandOver) == "Sparad" && Band(owned).StateOf(WayStop.HandOver) == WayState.Passed);
        typeof(EditorForm).GetMethod("MarkEdited", Hidden)!.Invoke(owned, null);
        record("A new marking makes the picture undelivered again", Band(owned).StateOf(WayStop.HandOver) == WayState.Remaining);
    }

    /// <summary>The footer names the size of the picture, the eraser and the outcome. None of them may move the picture.</summary>
    private static void CheckEditorFooter()
    {
        using var editor = PromptProof.Show(PromptProof.Editor());
        var footer = All(editor).OfType<PromptFooter>().Single(); var canvas = All(editor).OfType<AnnotationCanvas>().Single();
        record("The footer names the size of the picture only", footer.Status.Text == "1280 × 720 px");
        var moved = new List<string>();
        foreach (var size in new Size[] { new(1190, 760), new(640, 500) })
        {
            editor.ClientSize = new(Ui.Scale(editor, size.Width), Ui.Scale(editor, size.Height));
            Key(editor, Keys.D1); Application.DoEvents(); var place = canvas.Bounds;
            if (footer.Height != Ui.Scale(editor, 60)) moved.Add($"foten är {footer.Height} vid {size.Width}");
            Key(editor, Keys.D7); Application.DoEvents();
            if (canvas.Bounds != place || !footer.Status.Text.StartsWith("Klicka på", StringComparison.Ordinal)) moved.Add($"suddgummit vid {size.Width}");
            foreach (var words in new[] { "Kopierad. Klistra in med Ctrl+V.", "Fil kopierad. Klistra in med Ctrl+V.", "Bilden är sparad." })
            {
                typeof(EditorForm).GetMethod("MarkDelivered", Hidden)!.Invoke(editor, ["Kopierad", words]); Application.DoEvents();
                if (canvas.Bounds != place) moved.Add($"{words} vid {size.Width}");
            }
        }
        record("No text in the footer moves the picture " + string.Join(", ", moved), moved.Count == 0);
        Key(editor, Keys.D1); typeof(EditorForm).GetMethod("MarkDelivered", Hidden)!.Invoke(editor, ["Kopierad", "Bilden är kopierad."]);
        Key(editor, Keys.D4);
        record("The outcome stays when another drawing tool is chosen", footer.Status.Text == "Bilden är kopierad.");
        record("The short names have their whole name for screen readers", All(footer).OfType<UiButton>().Select(button => button.AccessibleName).SequenceEqual(["Spara PNG…", "Kopiera som PNG-fil", "Kopiera bild"]));
    }

    private static void CheckTextDialog()
    {
        using var dialog = PromptProof.Show(PromptProof.TextWindow(20));
        var notice = (Label)typeof(TextDialog).GetField("fullNotice", Hidden)!.GetValue(dialog)!;
        var before = notice.Text.Length;
        PromptProof.NativeMethods.Insert(PromptProof.Input(dialog), new string('å', 50)); Application.DoEvents();
        record("Text over the limit is cut with a notice", before == 0 && PromptProof.Input(dialog).TextLength == 20 && notice.Visible && notice.Text.Contains("20", StringComparison.Ordinal));
        record("The notice stands clear of the field and the buttons", Apart(dialog));
        PromptProof.NativeMethods.PressEnter(PromptProof.Input(dialog)); Application.DoEvents();
        record("Enter in the text field uses the text", dialog.DialogResult == DialogResult.OK && !PromptProof.Input(dialog).Text.Contains('\n'));
    }

    private static void CheckExternalWindow()
    {
        using var window = PromptProof.Show(new TranscriptionServices.ExternalSettingsForm());
        var height = window.ClientSize.Height;
        ((TextBox)typeof(TranscriptionServices.ExternalSettingsForm).GetField("address", Hidden)!.GetValue(window)!).Text = "http://example.invalid";
        All(window).OfType<UiButton>().Single(button => button.Text == "Spara inställningar").PerformClick(); Application.DoEvents();
        var field = (UiField)typeof(TranscriptionServices.ExternalSettingsForm).GetField("addressField", Hidden)!.GetValue(window)!;
        var text = All(window).OfType<PromptLabel>().Single(label => label.Text.StartsWith("Inställningarna kunde inte sparas", StringComparison.Ordinal));
        record("An address without encryption is refused, marked and explained", window.Visible && field.Error && text.Visible);
        record("The window grows so that the explanation shows without scrolling", window.ClientSize.Height > height && text.Parent!.ClientRectangle.Contains(text.Bounds));
        record("The key is never shown as text", ((TextBox)typeof(TranscriptionServices.ExternalSettingsForm).GetField("key", Hidden)!.GetValue(window)!).UseSystemPasswordChar);
    }

    private static void CheckSizes(string run)
    {
        foreach (var scale in new[] { 100, 125, 150, 200 })
        {
            Ui.DpiOverride = 96 * scale / 100;
            try
            {
                foreach (var size in new Size[] { new(1180, 788), new(960, 700), new(940, 560), new(939, 700), new(640, 480) })
                    foreach (var external in new[] { false, true })
                    {
                        using var form = Window(Project(run), run);
                        form.ClientSize = new(Ui.Scale(form, size.Width), Ui.Scale(form, size.Height));
                        PromptProof.Show(form);
                        if (external) { Named<ComboBox>(form, "provider").SelectedIndex = 1; Application.DoEvents(); }
                        record($"Nothing overlaps in the prompt review at {size.Width}×{size.Height}, {scale} %{(external ? ", external" : "")}", Apart(form));
                    }
                using var editor = PromptProof.Show(PromptProof.Editor());
                record($"Nothing overlaps in the image editor at {scale} %", Apart(editor));
                using var window = PromptProof.Show(new TranscriptionServices.ExternalSettingsForm());
                record($"Nothing overlaps in the external window at {scale} %", Apart(window));
            }
            finally { Ui.DpiOverride = null; }
        }
    }

    // The real message windows, answered with Esc.
    private static void CheckRealQuestions(string run)
    {
        var project = Project(run);
        using (var form = PromptProof.Show(Window(project, run)))
        {
            var text = Escape(run, "fraga-ersatt", () => Named<Button>(form, "regenerateDraft").PerformClick());
            record("Esc in the replace question keeps the text", text.StartsWith("Behåll min text", StringComparison.Ordinal) && project.Prompt.Draft == "Synthetic draft");
            typeof(PromptReviewForm).GetField("injectedTranscriber", Hidden)!.SetValue(form, false);
            PromptProof.Model(form, false);
            text = Escape(run, "fraga-installera", () => Named<Button>(form, "installModel").PerformClick());
            record("Esc in the install question starts no download", text.StartsWith("Avbryt", StringComparison.Ordinal) && !Named<Button>(form, "cancelTranscription").Visible);
        }
        using var editor = PromptProof.Show(PromptProof.Editor());
        editor.DiagnosticMode = false;
        var answer = Escape(run, "fraga-stang", editor.Close);
        record("Esc in the editor's close question keeps the picture open", answer.StartsWith("Fortsätt redigera", StringComparison.Ordinal) && editor.Visible && editor.HasUnsavedChanges);
        editor.DiagnosticMode = true;
    }

    /// <summary>Runs an action that opens a message window, draws the window, presses Esc and returns the text of the default button.</summary>
    private static string Escape(string run, string name, Action action)
    {
        var chosen = "";
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            if (Application.OpenForms.OfType<MessageForm>().FirstOrDefault() is not { Visible: true } window) return;
            timer.Stop();
            using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(run, name + ".png")); }
            chosen = (window.AcceptButton as Button)?.Text ?? window.ActiveControl?.Text ?? "";
            window.CancelButton!.PerformClick();
        };
        timer.Start();
        action(); Application.DoEvents();
        return chosen;
    }

    private static void CheckResources(string run)
    {
        void Round()
        {
            using (var form = PromptProof.Show(Window(Project(run), run)))
            {
                form.ClientSize = new(700, 800); Application.DoEvents();
                form.ClientSize = new(1180, 788); PromptProof.Pump(form.ThumbnailsRead);
                PromptProof.Pump(form.CloseForParentAsync());
            }
            using (PromptProof.Show(PromptProof.Editor())) { }
            using (PromptProof.Show(new TranscriptionServices.ExternalSettingsForm())) { }
        }
        for (var i = 0; i < 3; i++) Round();
        GC.Collect(); GC.WaitForPendingFinalizers();
        var before = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 0);
        for (var i = 0; i < 10; i++) Round();
        GC.Collect(); GC.WaitForPendingFinalizers();
        var after = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 0);
        Console.WriteLine($"GDI-objekt före {before}, efter tio varv {after}.");
        record("Ten rounds of opening and closing leave no drawing objects behind", after <= before + 5);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int kind);

    /// <summary>True when visible siblings do not cover each other and no sibling sticks out to the side.</summary>
    private static bool Apart(Control parent)
    {
        var children = parent.Controls.Cast<Control>().Where(control => control.Visible && control.Width > 0 && control.Height > 0).ToArray();
        for (var i = 0; i < children.Length; i++)
        {
            if (children[i].Left < 0 || children[i].Right > parent.ClientSize.Width) return Report(parent, children[i], null);
            // A heading's line box reaches into the space around it, so text may touch by a few pixels.
            var slack = children[i] is PromptLabel ? Ui.Scale(parent, 6) : 0;
            for (var j = i + 1; j < children.Length; j++)
            {
                var other = children[j] is PromptLabel ? Ui.Scale(parent, 6) : 0;
                var common = Rectangle.Intersect(children[i].Bounds, children[j].Bounds);
                if (common.Width > 0 && common.Height > Math.Max(slack, other)) return Report(parent, children[i], children[j]);
            }
        }
        return children.All(Apart);
    }
    private static bool Report(Control parent, Control first, Control? second)
    {
        Console.Error.WriteLine($"{parent.GetType().Name} {parent.ClientSize}: {Describe(first)}{(second is null ? " utanför" : " över " + Describe(second))}");
        return false;
        static string Describe(Control control) => $"{control.GetType().Name} \"{(control.Name.Length > 0 ? control.Name : control.Text)}\" {control.Bounds}";
    }

    private static void Wait(Func<bool> done)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!done()) { if (watch.Elapsed.TotalSeconds > 5) throw new TimeoutException("Fönstret blev inte klart."); Application.DoEvents(); Thread.Sleep(5); }
    }
}
