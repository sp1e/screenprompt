using ScreenPrompt.Media;

namespace ScreenPrompt;

/// <summary>Parts and placement. From 940 pixels the pictures stand in a column to the right; a narrower window shows everything in one
/// column with the pictures in a row. The content scrolls when the window is too low.</summary>
public sealed partial class PromptReviewForm
{
    private const int WideFrom = 940;
    private readonly WayBand band = new() { Current = WayStop.HandOver, TabIndex = 0 };
    private readonly PromptAppearance appearance;
    private readonly Panel body = new() { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 1 };
    private PromptFooter footer = null!;
    private ComboBox theme => appearance.List;

    private readonly PromptLabel promptHeading = new("Prompt", TextStep.Title28);
    private readonly PromptLabel promptNote = new("Granska och ändra texten före kopiering.", TextStep.Small14, UiRole.Muted);
    private UiButton regenerate = null!;
    private readonly TextBox draft = TextArea("promptDraft", "Redigerbart promptförslag", false);
    private UiField draftField = null!;

    private readonly PromptLabel originalHeading = new("Originaltranskript", TextStep.Heading18);
    private readonly PromptLabel originalNote = new("Skrivskyddat. Ändringar i prompten påverkar inte originalet.", TextStep.Small14, UiRole.Muted);
    private readonly PromptStatus staleWarning = Ui.Role(new PromptStatus { Name = "staleTranscript", Visible = false }, UiRole.Danger);
    private readonly TextBox original = TextArea("originalTranscript", "Originaltranskript, skrivskyddat", true);
    private UiField originalField = null!;
    private readonly PromptLabel languageLabel = new("Språk", TextStep.Strong14);
    private readonly PromptLabel providerLabel = new("Tjänst", TextStep.Strong14);
    private readonly UiComboBox language = Choice("language", "Språk för transkribering", ["Automatiskt språk", "Svenska", "English"]);
    private readonly UiComboBox provider = Choice("provider", "Transkriberingstjänst", ["Lokalt på datorn", "Extern tjänst"]);
    private UiButton transcribeButton = null!;
    private UiButton configureExternal = null!;
    private UiButton installModel = null!;
    private readonly UiButton cancel = new() { Name = "cancelTranscription", Text = "Avbryt jobb", AccessibleName = "Avbryt jobb", Role = ButtonRole.Strong, Icon = UiIcon.Close, Enabled = false, Visible = false, AutoSize = false };
    private readonly PromptStatus modelStatus = new() { Name = "modelStatus" };
    private readonly PromptCard consentCard = new();
    private readonly UiCheckBox consent = new() { Name = "externalConsent", Text = "Jag godkänner att valda ljudkällor skickas till min konfigurerade tjänst för detta jobb.", AccessibleName = "Jag godkänner att valda ljudkällor skickas till min konfigurerade tjänst för detta jobb.", AutoSize = false, Enabled = false };
    private readonly PromptLabel sources = new("", TextStep.Small13, UiRole.Muted) { Name = "audioSources" };

    private readonly PromptLabel imagesHeading = new("Bilder", TextStep.Section22);
    private readonly PromptLabel imagesNote = new("Ikryssade bilder följer med, i den här ordningen.", TextStep.Small14, UiRole.Muted);
    private readonly PromptCard imagesCard = new() { Visible = false };
    private readonly UiCheckList images = new() { Name = "promptImages", Thumbnails = true, AccessibleName = "Bilder till prompten, i kopieringsordning" };
    private UiField imagesField = null!;
    private UiButton up = null!;
    private UiButton down = null!;
    private readonly PictureBox preview = new() { Name = "imagePreview", SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Förhandsvisning av vald bild" };
    private readonly PromptCard previewField = new();
    private readonly PromptLabel previewNote = new("Bara färdigmarkerade bilder visas här. Videon kopierar du i videogranskningen.", TextStep.Small13, UiRole.Muted);

    private PromptStatus status => footer.Status;
    private bool? narrow;
    private bool arranging;

    private static TextBox TextArea(string name, string accessibleName, bool readOnly) => new()
    {
        Name = name, AccessibleName = accessibleName, Multiline = true, ReadOnly = readOnly,
        ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
        AcceptsTab = false, WordWrap = true, HideSelection = false, MaxLength = PromptWorkspace.MaximumTextCharacters,
    };
    private static UiComboBox Choice(string name, string accessibleName, string[] items)
    {
        var choice = new UiComboBox { Name = name, AccessibleName = accessibleName };
        choice.Items.AddRange(items.Cast<object>().ToArray());
        return choice;
    }
    private UiButton ActionButton(string name, string label, Func<Task> action, ButtonRole role = ButtonRole.Secondary, UiIcon icon = UiIcon.None, bool compact = false)
    {
        var button = new UiButton { Name = name, Text = label, AccessibleName = label, Role = role, Icon = icon, Compact = compact, AutoSize = false };
        button.Click += async (_, _) =>
        {
            try { await action(); }
            catch (Exception)
            { if (!disposed && !closing) SetStatus("Åtgärden kunde inte slutföras. Kontrollera filerna och försök igen.", StatusKind.Error); }
        };
        return button;
    }

    private void BuildParts()
    {
        draftField = new UiField(draft, 13);
        originalField = Ui.Role(new UiField(original, 13), UiRole.Sunken);
        imagesField = new UiField(images, 0);
        previewField.Controls.Add(Ui.Role(preview, UiRole.Surface));
        regenerate = ActionButton("regenerateDraft", "Skapa nytt förslag från originalet…", RegenerateDraftAsync, icon: UiIcon.Refresh, compact: true);
        transcribeButton = ActionButton("transcribe", "Transkribera", StartTranscriptionAsync, ButtonRole.Strong, UiIcon.TextLines);
        installModel = ActionButton("installModel", "Installera lokal modell…", InstallModelAsync, ButtonRole.Strong, UiIcon.Download);
        configureExternal = ActionButton("configureExternal", "Konfigurera extern tjänst…", () =>
        {
            if (TranscriptionServices.ConfigureExternal(this)) SetStatus("Extern tjänst konfigurerad. Godkänn ljudöverföring före varje jobb.", StatusKind.Info);
            return Task.CompletedTask;
        }, icon: UiIcon.Settings);
        up = ActionButton("imageUp", "Flytta upp", () => { MoveImage(-1); return Task.CompletedTask; }, icon: UiIcon.ArrowUp, compact: true);
        down = ActionButton("imageDown", "Flytta ned", () => { MoveImage(1); return Task.CompletedTask; }, icon: UiIcon.ArrowDown, compact: true);
        modelStatus.Show("Lokal modell installerad", StatusKind.Done);
        consentCard.Controls.Add(consent);

        // Status and delivery stay visible at the bottom, like the other review windows.
        footer = new(ActionButton("copyText", "Kopiera text", () => CopyAsync(true, false), ButtonRole.Quiet),
            ActionButton("copyImages", "Kopiera bilder", () => CopyAsync(false, true)),
            ActionButton("copyCombined", "Kopiera prompt och bilder", () => CopyAsync(true, true), ButtonRole.Primary, UiIcon.Copy)) { TabIndex = 2 };
        footer.Status.Name = "jobStatus";
        footer.Note.Text = "Du klistrar in och skickar själv i Claude eller Codex.";

        body.Controls.AddRange([promptHeading, promptNote, draftField, regenerate, originalHeading, originalNote, staleWarning, originalField,
            languageLabel, language, providerLabel, provider, transcribeButton, installModel, configureExternal, cancel, modelStatus, consentCard, sources,
            imagesHeading, imagesCard, imagesNote, imagesField, up, down, previewField, previewNote]);
        Controls.Add(body); Controls.Add(footer); Controls.Add(band);
        body.SizeChanged += (_, _) => Arrange();
    }

    /// <summary>Moves the picture parts into the box of the narrow window, or back beside the text.</summary>
    private void SetShape(bool value)
    {
        if (narrow == value) return;
        narrow = value;
        var focused = ActiveControl;
        Control home = value ? imagesCard : body;
        foreach (var control in new Control[] { imagesNote, up, down, previewField }) if (control.Parent != home) home.Controls.Add(control);
        // In the box the pictures stand without a frame of their own.
        Control frame = value ? imagesCard : imagesField;
        if (images.Parent != frame) frame.Controls.Add(images);
        imagesField.Visible = !value;
        imagesCard.Visible = value;
        imagesHeading.Visible = promptNote.Visible = originalNote.Visible = previewNote.Visible = !value;
        promptHeading.Step = value ? TextStep.Section22 : TextStep.Title28;
        Ui.Role(imagesNote, value ? UiRole.Default : UiRole.Muted);
        imagesNote.Lead = value ? "Bilder." : "";
        images.InRow = value;
        footer.ShowNote = !value;
        footer.Status.Strong = !value;
        if (value) { band.Trailing = null; appearance.OnBand(false); body.Controls.Add(appearance); }
        else { body.Controls.Remove(appearance); band.Trailing = appearance; appearance.OnBand(true); }
        // The tab order follows the order on the screen.
        Control[] order = value
            ? [draftField, regenerate, imagesCard, originalField, language, provider, installModel, transcribeButton, configureExternal, cancel, consentCard, appearance]
            : [draftField, regenerate, originalField, language, provider, installModel, transcribeButton, configureExternal, cancel, consentCard, imagesField, up, down];
        for (var i = 0; i < order.Length; i++) order[i].TabIndex = i;
        images.TabIndex = 0;
        if (theme.SelectedIndex >= 0) Palette.Apply(this, (ThemeChoice)theme.SelectedIndex);
        if (focused is { Visible: true, Enabled: true } && focused != ActiveControl) ActiveControl = focused;
    }

    private protected override void Arrange()
    {
        // The parts are complete once the footer stands in the window.
        if (arranging || disposed || footer is null || body.Width <= 0) return;
        arranging = true;
        body.SuspendLayout();
        try
        {
            SetShape(body.Width < S(WideFrom));
            draft.Font = UiFonts.Pixels(TextWeight.Regular, S(narrow == true ? 15 : 16));
            original.Font = UiFonts.Pixels(TextWeight.Regular, S(15));
            var origin = body.AutoScrollPosition.Y;
            var height = Place(body.Width, 0);
            if (height > body.Height) height = Place(body.Width - SystemInformation.VerticalScrollBarWidth, 0);
            body.AutoScrollMinSize = new(0, height);
            // Children stand relative to the scrolled view.
            if (origin != 0) foreach (Control control in body.Controls) control.Top += body.AutoScrollPosition.Y;
        }
        finally { body.ResumeLayout(); arranging = false; }
    }

    private int Place(int width, int top) => narrow == true ? PlaceNarrow(width, top + S(16)) : PlaceWide(width, top + S(18));

    private int PlaceWide(int width, int top)
    {
        int side = S(20), column = S(336), left = width - side * 2 - S(28) - column;
        // The prompt takes the height that is left over, and three quarters of what a tall window adds.
        var rest = PlaceText(side, top, left, 0, S(116));
        var spare = body.Height - S(18) - rest;
        var extra = Math.Max(0, spare - S(250));
        var bottom = PlaceText(side, top, left, Math.Max(S(150), spare - extra / 4), S(116) + extra / 4);
        return Math.Max(bottom, PlacePictures(width - side - column, top, column)) + S(18);
    }

    private int PlaceText(int x, int y, int width, int draftHeight, int originalHeight)
    {
        y = PlaceHeading(promptHeading, promptNote, x, y, width, regenerate) + S(8);
        draftField.Bounds = new(x, y, width, draftHeight);
        y = PlaceHeading(originalHeading, originalNote, x, y + draftHeight + S(20), width) + S(8);
        y = PlaceOriginal(x, y, width, originalHeight) + S(9);
        return PlaceTranscription(x, y, width, S(190), S(186), S(10));
    }

    private int PlaceHeading(PromptLabel heading, PromptLabel? note, int x, int y, int width, UiButton? button = null)
    {
        var size = heading.SizeFor();
        var right = x + width;
        var height = heading.Row;
        if (button is not null)
        {
            var wanted = button.GetPreferredSize(Size.Empty);
            height = Math.Max(height, wanted.Height);
            button.Bounds = new(right - wanted.Width, y + (height - wanted.Height) / 2, wanted.Width, wanted.Height);
            right = button.Left - S(12);
        }
        heading.Bounds = new(x, y + (height - size.Height) / 2, size.Width, size.Height);
        if (note is null) return y + height;
        var words = note.SizeFor();
        note.Visible = heading.Right + S(12) + words.Width <= right;
        // Both texts stand on the same baseline.
        note.Bounds = new(heading.Right + S(12), heading.Bottom - words.Height - (size.Height - words.Height) / 6, words.Width, words.Height);
        return y + height;
    }

    private int PlaceOriginal(int x, int y, int width, int height)
    {
        if (stale)
        {
            var size = staleWarning.GetPreferredSize(new(width, 0));
            staleWarning.Bounds = new(x, y, width, size.Height);
            y += size.Height + S(8);
        }
        originalField.Bounds = new(x, y, width, height);
        return y + height;
    }

    /// <summary>Lists, buttons, consent and sources. The buttons continue on the next line when the row is full.</summary>
    private int PlaceTranscription(int x, int y, int width, int languageWidth, int providerWidth, int gap)
    {
        var label = languageLabel.SizeFor().Height;
        languageLabel.Bounds = new(x, y, languageWidth, label);
        providerLabel.Bounds = new(x + languageWidth + gap, y, providerWidth, label);
        y += label + S(4);
        language.Bounds = new(x, y, languageWidth, language.Height);
        provider.Bounds = new(x + languageWidth + gap, y, providerWidth, provider.Height);
        var next = provider.Right + gap;
        var high = S(44);
        foreach (var control in new (Control Control, bool Shown)[] { (installModel, ModelMissing), (transcribeButton, true), (configureExternal, External), (cancel, busy), (modelStatus, ShowsModel) })
        {
            if (!control.Shown) continue;
            var size = control.Control.GetPreferredSize(Size.Empty);
            if (next > x && next + size.Width > x + width) { next = x; y += high + S(12); }
            control.Control.Bounds = new(next, y + (high - size.Height) / 2, size.Width, size.Height);
            next += size.Width + (narrow == true ? S(8) : gap);
        }
        y += high + S(narrow == true ? 12 : 8);
        if (External) y = PlaceConsent(x, y, width) + S(12);
        var text = sources.SizeFor(width);
        sources.Bounds = new(x, y, width, text.Height);
        return y + text.Height;
    }

    private int PlaceConsent(int x, int y, int width)
    {
        var inset = S(11);
        var size = consent.GetPreferredSize(new(width - inset * 2, 0));
        consentCard.Bounds = new(x, y, width, size.Height + inset * 2);
        consent.Bounds = new(inset, inset, width - inset * 2, size.Height);
        return consentCard.Bottom;
    }

    private int PlacePictures(int x, int y, int width)
    {
        y = PlaceHeading(imagesHeading, null, x, y, width) + S(8);
        var note = imagesNote.SizeFor(width).Height;
        imagesNote.Bounds = new(x, y, width, note);
        y += note + S(8);
        var explanation = previewNote.SizeFor(width).Height;
        int buttons = S(36), full = images.Items.Count * images.ItemHeight + S(2), picture = PreviewHeight(width);
        // A long list and the preview share the height that the window has.
        var room = body.Height - S(18) - y - S(8) - buttons - S(12) - S(8) - explanation;
        var list = Math.Max(S(142), Math.Min(full, room - picture));
        if (list < full) picture = Math.Max(S(120), Math.Min(picture, room - list));
        imagesField.Bounds = new(x, y, width, list);
        y = PlaceMoves(x, y + list + S(8), false) + S(12);
        if (PlacePreview(x, y, width, picture)) y += picture + S(8);
        previewNote.Bounds = new(x, y, width, explanation);
        return y + explanation;
    }

    private int PreviewHeight(int width) => preview.Image is { } picture ? Math.Clamp((int)Math.Round((double)width * picture.Height / picture.Width), S(120), S(240)) : width * 9 / 16;

    /// <summary>Returns false when there is no picture to show.</summary>
    private bool PlacePreview(int x, int y, int width, int height)
    {
        var shown = images.Items.Count > 0;
        previewField.Visible = shown;
        previewField.Bounds = new(x, y, width, height);
        preview.Bounds = new(S(1), S(1), width - S(1) * 2, height - S(1) * 2);
        return shown;
    }

    private int PlaceMoves(int x, int y, bool stacked)
    {
        Size first = up.GetPreferredSize(Size.Empty), second = down.GetPreferredSize(Size.Empty);
        if (stacked) second.Width = first.Width = Math.Max(first.Width, second.Width);
        up.Bounds = new(new(x, y), first);
        down.Bounds = new(stacked ? new(x, y + first.Height + S(8)) : new(x + first.Width + S(8), y), second);
        return down.Bottom;
    }

    private int PlaceNarrow(int width, int y)
    {
        int x = S(20), inner = width - x * 2;
        y = PlaceHeading(promptHeading, null, x, y, inner, regenerate) + S(8);
        // A tall window gives the prompt what the other parts leave.
        var above = y;
        draftField.Bounds = new(x, y, inner, S(182));
        y = PlaceBelowPrompt(x, draftField.Bottom + S(16), inner);
        var spare = body.Height - y - S(16);
        if (spare <= 0) return y + S(16);
        draftField.Height += spare;
        return PlaceBelowPrompt(x, above + draftField.Height + S(16), inner) + S(16);
    }

    private int PlaceBelowPrompt(int x, int y, int width)
    {
        y = PlacePictureCard(x, y, width) + S(16);
        y = PlaceHeading(originalHeading, null, x, y, width) + S(12);
        y = PlaceOriginal(x, y, width, S(116)) + S(12);
        var half = (width - S(12)) / 2;
        y = PlaceTranscription(x, y, width, half, half, S(12));
        var size = appearance.PreferredSize;
        appearance.Bounds = new(new(x, y + S(12)), size);
        return appearance.Bottom;
    }

    private int PlacePictureCard(int x, int y, int width)
    {
        int left = S(14), inner = width - left * 2, top = S(12);
        var note = imagesNote.SizeFor().Height;
        imagesNote.Bounds = new(left, top, inner, note);
        top += note + S(6);
        images.Bounds = new(S(2), top, width - S(4), images.RowHeight(width - S(4)));
        top += images.Height + S(8);
        var bottom = PlaceMoves(left, top, true);
        if (PlacePreview(left + inner - S(160), top, S(160), S(90))) bottom = Math.Max(bottom, previewField.Bottom);
        imagesCard.Bounds = new(x, y, width, bottom + S(12));
        return imagesCard.Bottom;
    }
}
