using System.Reflection;
using System.Runtime.InteropServices;
using ScreenPrompt;

/// <summary>Checks how the prompt review and the image editor behave on the screen: that they open drawn, that nothing moves without a
/// reason, and that the buttons show what they can do. Everything is measured on windows outside the screen.</summary>
internal static class PromptLayoutChecks
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int FirstVisibleRow = 0x00CE;
    private static readonly int[] Scales = [100, 125, 150, 200];
    private static readonly string Long = string.Concat(Enumerable.Repeat("En rad i prompten.\r\n", 40));
    private static Action<string, bool> record = (_, _) => { };

    public static void Run(string run, Action<string, bool> recorder)
    {
        record = recorder;
        CheckFirstPicture(run);
        CheckStill(run);
        CheckGrowing(run);
        CheckEditorActivation();
        CheckFooter(run);
        CheckRoles(run);
        CheckColumns(run);
        CheckImagesInBox(run);
        CheckScrollBars(run);
        CheckPageBars(run);
        CheckWriting(run);
        CheckMoves(run);
        CheckSuggestion(run);
        CheckDirections(run);
        CheckUndoButtons();
    }

    private static T Named<T>(Control parent, string name) where T : Control => PromptProof.Named<T>(parent, name);
    private static void AtScales(Action<int> check)
    {
        foreach (var scale in Scales)
        {
            Ui.DpiOverride = 96 * scale / 100;
            try { check(scale); } finally { Ui.DpiOverride = null; }
        }
    }
    private static PromptReviewForm Sized(string run, int width, int height)
    {
        var form = PromptWindowChecks.Window(PromptWindowChecks.Project(run), run);
        form.ClientSize = new(Ui.Scale(form, width), Ui.Scale(form, height));
        return PromptProof.Show(form);
    }
    private static void Activated(Form form) => typeof(Form).GetMethod("OnActivated", Hidden)!.Invoke(form, [EventArgs.Empty]);

    // Windows shows a white surface for a window that is visible before it is drawn.
    private static void CheckFirstPicture(string run)
    {
        foreach (var (name, open) in new (string, Func<PromptScaledForm>)[]
        {
            ("prompt review", () => PromptWindowChecks.Window(PromptWindowChecks.Project(run), run)),
            ("image editor", PromptProof.Editor),
            ("text window", () => PromptProof.TextWindow(20)),
            ("external window", () => new TranscriptionServices.ExternalSettingsForm()),
        })
        {
            using var form = open();
            bool? drawn = null, whenShown = null;
            form.Paint += (_, _) => drawn ??= Cloaked(form);
            form.Shown += (_, _) => whenShown = Cloaked(form);
            PromptProof.Show(form);
            record($"The {name} stays hidden until its first picture is drawn", drawn == true && whenShown == false);
        }
    }

    private static void CheckStill(string run)
    {
        foreach (var (name, size, scrolled) in new[] { ("wide", new Size(1180, 788), 0), ("narrow", new(700, 1100), 0), ("low", new(640, 480), 0), ("scrolled", new(640, 480), 200), ("wide, scrolled", new(960, 480), 120) })
        {
            using var form = Sized(run, size.Width, size.Height);
            var body = (Panel)Named<TextBox>(form, "promptDraft").Parent!.Parent!;
            if (scrolled > 0) { body.AutoScrollPosition = new(0, scrolled); Application.DoEvents(); }
            var ready = scrolled == 0 || body.AutoScrollPosition.Y < 0;
            var moved = new List<string>();
            // Windows leaves hidden controls behind when it scrolls, and nobody sees them follow.
            foreach (var control in PromptWindowChecks.All(form).Where(control => control.Visible))
            {
                control.LocationChanged += (_, _) => moved.Add($"{control.GetType().Name} {control.Name} {control.Text} {control.Location}");
                control.SizeChanged += (_, _) => moved.Add($"{control.GetType().Name} {control.Name} {control.Text} {control.Size}");
            }
            form.RefreshSources();
            Activated(form);
            if (moved.Count > 0) Console.Error.WriteLine($"{name}: {moved.Count} flyttar, {string.Join(", ", moved.Distinct().Take(8))}");
            record($"Coming back to the prompt review moves nothing in a {name} window", ready && moved.Count == 0);
        }
    }

    private static void CheckGrowing(string run)
    {
        foreach (var (name, width, height) in new[] { ("wide", 1180, 788), ("narrow", 700, 1100) })
        {
            using var form = Sized(run, width, height);
            var field = Named<TextBox>(form, "promptDraft").Parent!;
            var below = Named<TextBox>(form, "originalTranscript").Parent!;
            var heights = new List<int> { field.Height };
            var tops = new List<int> { below.Top };
            field.SizeChanged += (_, _) => heights.Add(field.Height);
            below.LocationChanged += (_, _) => tops.Add(below.Top);
            form.Height += 80; Application.DoEvents();
            record($"A taller {name} window lets the prompt field grow without shrinking on the way",
                heights[^1] > heights[0] && heights.SequenceEqual(heights.Order()) && tops[^1] > tops[0] && tops.SequenceEqual(tops.Order()));
        }
    }

    private static void CheckEditorActivation()
    {
        using var editor = PromptProof.Show(PromptProof.Editor());
        var drawn = 0;
        foreach (var control in PromptWindowChecks.All(editor).Where(control => control is UiButton or UiStrip or PromptBar)) control.Invalidated += (_, _) => drawn++;
        Activated(editor);
        record("Coming back to the image editor draws nothing again", drawn == 0);
        var before = AppSettings.Load();
        var other = PromptWindowChecks.All(editor).OfType<PromptBar>().First().Colors == Palette.For(ThemeChoice.Dark) ? ThemeChoice.Light : ThemeChoice.Dark;
        (before with { Theme = other }).Save();
        Activated(editor);
        var followed = drawn > 0 && PromptWindowChecks.All(editor).OfType<PromptBar>().All(bar => bar.Colors == Palette.For(other));
        before.Save();
        record("A theme chosen in another window still reaches the image editor", followed);
    }

    private static void CheckFooter(string run) => AtScales(scale =>
    {
        using var form = Sized(run, 1180, 788);
        var button = Named<Button>(form, "copyCombined");
        var status = Named<UiStatus>(form, "jobStatus");
        var places = new List<(int Height, int Top)>();
        foreach (var (text, kind) in new[]
        {
            ("Granska originalet, ändra prompten och välj bilder. Inget skickas automatiskt.", StatusKind.Plain),
            ("Installera den lokala modellen först. Transkriberingen behöver sedan inget nätverk.", StatusKind.Info),
            ("Transkriberingen misslyckades. Föregående transkript och prompt finns kvar. Kontrollera källjud, modell och tjänsteinställningar.", StatusKind.Error),
            ("Transkriberar.", StatusKind.Busy),
        })
        {
            status.Show(text, kind); Application.DoEvents();
            places.Add((button.Parent!.Height, button.Parent.Top + button.Top));
        }
        record($"The buttons in the footer keep their place when the status changes, {scale} %", places.Distinct().Count() == 1);
        record($"The prompt review has a quiet band and a low footer, {scale} %", places[0].Height == Ui.Scale(form, 60)
            && PromptWindowChecks.All(form).OfType<WayBand>().Single() is { Quiet: true } band && band.Height == Ui.Scale(form, 44));
        using var external = Sized(run, 1180, 788);
        Named<ComboBox>(external, "provider").SelectedIndex = 1; Application.DoEvents();
        // The work area limits the window in the largest scales.
        if (external.ClientSize.Height == Ui.Scale(external, 788))
            record($"The choices for the external service fit in the window without scrolling, {scale} %", !((Panel)Named<TextBox>(external, "promptDraft").Parent!.Parent!).VerticalScroll.Visible);
    });

    private static void CheckRoles(string run)
    {
        var project = PromptWindowChecks.Project(run);
        using var form = PromptProof.Show(PromptWindowChecks.Window(project, run));
        var start = Named<UiButton>(form, "transcribe");
        record("Transcribing steps back when there is a transcript that holds", start.Enabled && start.Role == ButtonRole.Secondary);
        record("Copying the text and copying the pictures look alike", Named<UiButton>(form, "copyText").Role == ButtonRole.Quiet && Named<UiButton>(form, "copyImages").Role == ButtonRole.Quiet);
        project.Cuts.Add(new(1, 2)); form.RefreshSources();
        record("Transcribing leads the row when the transcript is out of date", start.Role == ButtonRole.Strong && start.Width == start.GetPreferredSize(Size.Empty).Width);
        project.Cuts.Clear(); form.RefreshSources();
        var back = start.Role == ButtonRole.Secondary;
        project.Prompt.OriginalTranscript = null; form.RefreshImages();
        record("Transcribing leads the row when there is no transcript", back && start.Role == ButtonRole.Strong);
    }

    private static void CheckColumns(string run) => AtScales(scale =>
    {
        using var form = Sized(run, 1180, 788);
        PromptLabel Label(string text) => PromptWindowChecks.All(form).OfType<PromptLabel>().Single(label => label.Text == text);
        var note = Label("Ikryssade följer med i denna ordning.");
        int prompt = Ground(Label("Prompt")), pictures = Ground(Label("Bilder")), words = Ground(note);
        Console.WriteLine($"Grundlinjer i {scale} %: Prompt {prompt}, Bilder {pictures}, hjälptext {words}.");
        record($"Prompt and Bilder stand on the same line and their fields start at the same height, {scale} %", Math.Abs(prompt - pictures) <= 1 && Math.Abs(prompt - words) <= 1
            && Named<TextBox>(form, "promptDraft").Parent!.Top == Named<Control>(form, "promptImages").Parent!.Top);
        if (form.ClientSize.Height == Ui.Scale(form, 788)) record($"Three pictures fit in the list without a scroll bar, {scale} %", !HasBar(Named<Control>(form, "promptImages")));
        record($"The words about the check marks fit beside the heading, {scale} %", note.Visible && note.Right <= Named<Control>(form, "promptImages").Parent!.Right);
    });
    /// <summary>The lowest row that the first letter of a label draws on, counted in the window's body.</summary>
    private static int Ground(PromptLabel label)
    {
        using var picture = new Bitmap(label.Width, label.Height);
        label.DrawToBitmap(picture, new(Point.Empty, picture.Size));
        var back = label.BackColor.GetBrightness();
        // The first stem of P, B and I lies within a fifth of the height.
        for (var y = picture.Height - 1; y >= 0; y--)
            for (var x = 0; x < picture.Height / 5; x++)
                if (Math.Abs(picture.GetPixel(x, y).GetBrightness() - back) > .3f) return label.Top + y;
        return -1;
    }

    // The frame around the list rounds its corners. In the narrow window the same list stands in a box without the frame.
    private static void CheckImagesInBox(string run)
    {
        using var form = Sized(run, 1180, 788);
        var list = Named<Control>(form, "promptImages");
        bool rounded = list.Region is not null;
        form.ClientSize = new(Ui.Scale(form, 700), Ui.Scale(form, 1100)); Application.DoEvents();
        bool whole = list.Region is null && list.Parent is not UiField;
        form.ClientSize = new(Ui.Scale(form, 1180), Ui.Scale(form, 788)); Application.DoEvents();
        record("The whole row of pictures shows in the narrow window", rounded && whole);
        record("The list of pictures gets its frame and its corners back in the wide window", list.Parent is UiField && list.Region is not null);
    }

    private static void CheckScrollBars(string run)
    {
        using var form = Sized(run, 1180, 788);
        var draft = Named<TextBox>(form, "promptDraft");
        var original = Named<TextBox>(form, "originalTranscript");
        var field = draft.Parent!;
        var width = draft.Width;
        record("Texts that fit have no scroll bar and the same margin on both sides", !HasBar(draft) && !HasBar(original) && draft.Left == field.Width - draft.Right);
        draft.Text = Long;
        record("A long text has a scroll bar near the frame", HasBar(draft) && field.Width - draft.Right == Ui.Scale(form, 4));
        draft.Text = "";
        record("An empty prompt has no scroll bar", !HasBar(draft) && draft.Width == width);
        draft.Text = string.Join("\r\n", Enumerable.Range(1, 14));
        var low = HasBar(draft);
        form.Height += 200; Application.DoEvents();
        var tall = HasBar(draft);
        form.Height -= 200; Application.DoEvents();
        record("The scroll bar goes when the window gives the text room and comes back", low && !tall && HasBar(draft));
        form.ClientSize = new(Ui.Scale(form, 700), Ui.Scale(form, 480)); Application.DoEvents();
        record("The scroll bar follows into a narrow window", HasBar(draft) && field.Width - draft.Right == Ui.Scale(form, 4));
    }

    // A scroll bar for the contents of the earlier size takes room from the new one, and then a second bar comes below.
    private static void CheckPageBars(string run) => AtScales(scale =>
    {
        using var form = Sized(run, 1180, 788);
        form.MaximumSize = new(6000, 6000);
        var body = (Panel)Named<TextBox>(form, "promptDraft").Parent!.Parent!;
        var right = true;
        for (var height = 1500; height >= 500; height -= 125)
            foreach (var (width, lower) in new[] { (1180, 0), (1180, 1), (700, 0), (700, 1), (1180, 0) })
            {
                form.ClientSize = new(Ui.Scale(form, width), Ui.Scale(form, height) - lower);
                right &= !body.HorizontalScroll.Visible && body.VerticalScroll.Visible == body.AutoScrollMinSize.Height > body.Height;
            }
        record($"The page has a scroll bar only when its contents are taller than the window, {scale} %", right);
    });

    private static void CheckWriting(string run)
    {
        using var form = Sized(run, 1180, 788);
        var draft = Named<TextBox>(form, "promptDraft");
        draft.Select(draft.TextLength, 0);
        PromptProof.NativeMethods.Insert(draft, "\r\n" + Long); Application.DoEvents();
        var caret = draft.GetPositionFromCharIndex(draft.TextLength - 3).Y;
        record("Pasting a long text shows the scroll bar and the place where the user writes", HasBar(draft) && caret >= 0 && caret < draft.ClientSize.Height);
        draft.Undo(); Application.DoEvents();
        record("Undo still works after the scroll bar has come and gone", draft.Text == "Synthetic draft" && !HasBar(draft) && form.ActiveControl == draft);
        PromptProof.NativeMethods.Insert(draft, "\r\n" + Long);
        draft.Select(30, draft.TextLength); PromptProof.NativeMethods.Insert(draft, ""); Application.DoEvents();
        record("A text that fits again shows from its first row", !HasBar(draft) && SendMessage(draft.Handle, FirstVisibleRow, 0, 0) == 0);
    }

    private static void CheckMoves(string run)
    {
        using var form = PromptProof.Show(PromptWindowChecks.Window(PromptWindowChecks.Project(run), run));
        var list = Named<UiCheckList>(form, "promptImages");
        Button up = Named<Button>(form, "imageUp"), down = Named<Button>(form, "imageDown");
        var first = !up.Enabled && down.Enabled;
        list.SelectedIndex = 1;
        var middle = up.Enabled && down.Enabled;
        list.SelectedIndex = 2;
        record("Only the moves that are possible can be chosen", first && middle && up.Enabled && !down.Enabled);
        list.SelectedIndex = 1;
        up.Focus(); up.PerformClick();
        record("The picture that reached the top gives the focus to the other button", list.SelectedIndex == 0 && !up.Enabled && down.Focused);
        down.PerformClick(); down.PerformClick();
        record("The picture that reached the bottom gives it back", list.SelectedIndex == 2 && !down.Enabled && up.Focused);
    }

    private static void CheckSuggestion(string run)
    {
        var project = PromptWindowChecks.Project(run);
        using var form = PromptProof.Show(PromptWindowChecks.Window(project, run));
        var regenerate = Named<Button>(form, "regenerateDraft");
        var with = regenerate.Enabled;
        project.Prompt.OriginalTranscript = null; form.RefreshImages();
        record("A suggestion from the original can be chosen only when there is an original", with && !regenerate.Enabled);
    }

    private static void CheckDirections(string run)
    {
        using var form = Sized(run, 640, 900);
        UiButton up = Named<UiButton>(form, "imageUp"), down = Named<UiButton>(form, "imageDown");
        record("Pictures in a row move to the left and to the right", up.Text == "Flytta åt vänster" && down.Text == "Flytta åt höger" && up.AccessibleName == up.Text && down.AccessibleName == down.Text
            && up.Top == down.Top && up.Right < down.Left && down.Right < Named<Control>(form, "imagePreview").Parent!.Left);
        form.ClientSize = new(Ui.Scale(form, 1180), Ui.Scale(form, 788)); Application.DoEvents();
        record("Pictures in a column move up and down", up.Text == "Flytta upp" && down.Text == "Flytta ned" && up.Icon == UiIcon.ArrowUp && down.AccessibleName == down.Text);
    }

    private static void CheckUndoButtons()
    {
        using (var empty = PromptProof.Show(new EditorForm(new AnnotationDocument(new Bitmap(320, 180)))))
            record("Undo and redo are dimmed in a picture without markings", !Button(empty, "Ångra (Ctrl+Z)").Enabled && !Button(empty, "Gör om (Ctrl+Y)").Enabled);
        using var editor = PromptProof.Show(PromptProof.Editor());
        UiButton undo = Button(editor, "Ångra (Ctrl+Z)"), redo = Button(editor, "Gör om (Ctrl+Y)");
        var canvas = PromptWindowChecks.All(editor).OfType<AnnotationCanvas>().Single();
        var start = undo.Enabled && !redo.Enabled;
        undo.PerformClick();
        var both = undo.Enabled && redo.Enabled;
        PromptWindowChecks.Key(editor, Keys.Control | Keys.Z);
        undo.Focus(); undo.PerformClick();
        record("Undo and redo follow what there is to take back and bring back", start && both && !undo.Enabled && redo.Enabled);
        record("The dimmed button gives the focus to the picture", canvas.Focused);
        PromptWindowChecks.Key(editor, Keys.Control | Keys.Y);
        var again = undo.Enabled && redo.Enabled;
        var document = (AnnotationDocument)typeof(EditorForm).GetField("document", Hidden)!.GetValue(editor)!;
        document.Add(new(AnnotationTool.Rectangle, [new(10, 10), new(60, 60)], Color.Red));
        ((Action)typeof(AnnotationCanvas).GetField("Changed", Hidden)!.GetValue(canvas)!)();
        record("A new marking leaves nothing to bring back", again && undo.Enabled && !redo.Enabled && !document.Redo());
    }
    private static UiButton Button(Control form, string name) => PromptWindowChecks.All(form).OfType<UiButton>().Single(button => button.AccessibleName == name);

    private static bool HasBar(Control control) => (GetWindowLong(control.Handle, -16) & 0x00200000) != 0; // GWL_STYLE, WS_VSCROLL
    private static bool Cloaked(Form form) => DwmGetWindowAttribute(form.Handle, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0; // DWMWA_CLOAKED
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(IntPtr window, int message, nint wParam, nint lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
