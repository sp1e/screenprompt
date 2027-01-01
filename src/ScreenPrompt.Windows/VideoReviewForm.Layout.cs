namespace ScreenPrompt;

public sealed partial class VideoReviewForm
{
    /// <summary>Widths in 96 DPI: the window for two columns, the footer for one row of buttons with words, the left column for the play row with
    /// Ångra and Gör om, and a panel for its columns.</summary>
    private const int TwoColumns = 1190, OneRow = 868, PlayRow = 888, PanelColumns = 800;

    // The body scrolls between the band and the footer when the window is lower than its content.
    private readonly Panel scroll = new() { AutoScroll = true, Margin = Padding.Empty };
    private readonly Panel body = new() { Margin = Padding.Empty };
    private readonly ReviewPanel footer = new(ReviewPanel.Shape.Footer);
    private readonly ReviewPanel bookmarkPanel = new(ReviewPanel.Shape.Plain);
    private readonly Panel[] pages = [new(), new(), new(), new()];
    private readonly Panel rangeFields = new();
    private readonly FlowLayoutPanel themeBar = new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
    private readonly ReviewLabel themeBarLabel = new("Utseende", TextStep.Strong14);
    private readonly ReviewLabel narrowThemeLabel = new("Utseende", TextStep.Strong14);
    private readonly ReviewLabel currentLabel = new("Originaltid, sekunder", TextStep.Strong14);
    private readonly ReviewLabel previewHelp = new("Stillbild med dina redigeringar. Alla tider gäller originalvideon. Spela upp öppnar den redigerade filen i din videospelare.", TextStep.Small14, UiRole.Muted);
    private readonly ReviewLabel bookmarkHeading = Heading("Markerade tidpunkter", "Bilder markerade under inspelningen");
    private readonly ReviewLabel trimHeading = Heading("Trimma början och slutet");
    private readonly ReviewLabel rangeHeading = Heading("Markerat tidsintervall");
    private readonly ReviewLabel cutsHeading = Heading("Borttaget");
    private readonly ReviewLabel coverHeading = Heading("Täck över under markerat intervall");
    private readonly ReviewLabel nowHelp = new("Nu hämtar tiden från den aktuella bildrutan.", TextStep.Small14, UiRole.Muted);
    private readonly ReviewLabel videoAudioHeading = Heading("Ljud i videon");
    private readonly ReviewLabel transcribeAudioHeading = Heading("Ljud till transkribering");
    private readonly ReviewLabel videoAudioHelp = new("Separata ljudval kräver inspelade källfiler. Grundmixen följer inspelningens ljudreglage.", TextStep.Small14, UiRole.Muted);
    private readonly ReviewLabel transcribeAudioHelp = new("Transkript och prompt transkriberar valda källor och klipp lokalt. Ett befintligt transkript ändras först när du kör ett nytt jobb.", TextStep.Small14, UiRole.Muted);
    private readonly ReviewLabel exportHelp = new("Ett sparat projekt innehåller originalvideo och källjud för fortsatt redigering. Kopierad eller sparad video innehåller dina färdiga redigeringar.", TextStep.Small14, UiRole.Muted);
    private readonly Dictionary<Control, ReviewLabel> fieldLabels = [];
    private UiButton playVideo = null!, frameButton = null!, copyVideo = null!, openPrompt = null!, saveVideo = null!, saveProject = null!, addCut = null!, addCover = null!;
    private UiField currentField = null!, trimStartField = null!, trimEndField = null!, rangeStartField = null!, rangeEndField = null!, bookmarkFrame = null!, cutsFrame = null!, coversFrame = null!;
    private UiField[] coverFields = [];
    private bool built, arranging, scrolls;

    private int S(int value) => Ui.Scale(this, value);
    private static ReviewLabel Heading(string text, string? spoken = null) => new(text, TextStep.Heading18) { AccessibleName = spoken };

    // ---- Building ----------------------------------------------------------------------------------------------

    private void BuildLayout()
    {
        playVideo = ActionButton("Spela upp", () => StartOperationAsync("Förbereder uppspelning…", PlayVideoAsync), icon: UiIcon.Play, description: "Öppnar den redigerade videon i din videospelare");
        frameButton = ActionButton("Bildruta till bildeditor", () => StartOperationAsync("Hämtar markerad bildruta…", OpenFrameAsync), ButtonRole.Strong, UiIcon.Image);
        copyVideo = ActionButton("Kopiera video", () => StartOperationAsync("Renderar video för urklipp…", CopyVideoAsync), icon: UiIcon.Copy, description: "Kortkommando Ctrl+C");
        openPrompt = ActionButton("Transkript och prompt…", () => { OpenPrompt(); return Task.CompletedTask; }, ButtonRole.Primary, UiIcon.ArrowRight);
        openPrompt.IconAfterText = true;
        saveVideo = ActionButton("Spara video…", SaveVideoAsync, icon: UiIcon.Film);
        saveProject = ActionButton("Spara projekt…", SaveProjectAsync, icon: UiIcon.Save, description: "Sparar originalmaterial och redigeringar, Ctrl+S");
        saveProject.Hint = "Ctrl+S";
        addCut = InlineButton("Ta bort markerat mittavsnitt", AddCut, UiIcon.Scissors, ButtonRole.Strong, compact: false);
        addCover = InlineButton("Lägg till svart övertäckning", AddCover, UiIcon.Cover, ButtonRole.Strong, compact: false);
        BuildFields();

        themeBar.Controls.AddRange([themeBarLabel, themes]);
        BuildPages();
        // The order of adding is also the order of the Tab key.
        body.Controls.AddRange([timing, undoButton, redoButton, preview, playVideo, currentLabel, currentField, frameButton, timeline, tabs, editPanel, bookmarkPanel, previewHelp, narrowThemeLabel, narrowThemes]);
        scroll.Controls.Add(body);
        footer.Controls.AddRange([message, cancelOperation, copyVideo, openPrompt]);
        Controls.AddRange([band, scroll, footer]);
        tabs.SelectedIndexChanged += (_, _) => Arrange();
        built = true;
    }

    private void BuildFields()
    {
        currentField = Named(current, "Originaltid, sekunder", currentLabel);
        trimStartField = Named(trimStart, "Behåll från"); trimEndField = Named(trimEnd, "Behåll till");
        rangeStartField = Named(rangeStart, "Från"); rangeEndField = Named(rangeEnd, "Till");
        // The button takes the place of the arrows. Up and down on the keyboard still step the time.
        rangeStartField.Arrows = rangeEndField.Arrows = false;
        rangeStartField.Attach("Nu", () => rangeStart.Value = current.Value, "Sätt från till bildrutans tid");
        rangeEndField.Attach("Nu", () => rangeEnd.Value = current.Value, "Sätt till till bildrutans tid");
        coverFields = [Named(coverX, "X"), Named(coverY, "Y"), Named(coverWidth, "Bredd"), Named(coverHeight, "Höjd")];
        bookmarkFrame = new(bookmarks, 0); cutsFrame = new(cuts, 0); coversFrame = new(covers, 0);
    }
    private UiField Named(NumericUpDown inner, string label, ReviewLabel? own = null)
    {
        var field = new UiField(inner) { Margin = Padding.Empty };
        fieldLabels[field] = own ?? new(label, TextStep.Strong14);
        return field;
    }

    private void BuildPages()
    {
        rangeFields.Controls.AddRange([fieldLabels[rangeStartField], rangeStartField, fieldLabels[rangeEndField], rangeEndField]);
        pages[0].Controls.AddRange([trimHeading, fieldLabels[trimStartField], trimStartField, fieldLabels[trimEndField], trimEndField, rangeHeading, rangeFields, nowHelp, addCut, cutsHeading, cutsFrame, cutsEmpty, restoreCut]);
        pages[1].Controls.Add(coverHeading);
        foreach (var field in coverFields) pages[1].Controls.AddRange([fieldLabels[field], field]);
        pages[1].Controls.AddRange([rectangleStatus, addCover, coversFrame, coversEmpty, removeCover]);
        pages[2].Controls.AddRange([videoAudioHeading, microphone, systemAudio, videoAudioHelp, transcribeAudioHeading, transcribeMicrophone, transcribeSystem, transcribeAudioHelp]);
        pages[3].Controls.AddRange([saveVideo, saveProject, exportHelp]);
        for (var i = 0; i < pages.Length; i++) { pages[i].Visible = i == 0; pages[i].AccessibleName = tabs.Items[i].Text; pages[i].AccessibleRole = AccessibleRole.PropertyPage; editPanel.Controls.Add(pages[i]); }
        bookmarkPanel.Controls.AddRange([bookmarkHeading, bookmarkFrame, bookmarksEmpty, openBookmark]);
    }

    // ---- The window --------------------------------------------------------------------------------------------

    private void SetWindowSize()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        SetSmallestSize(area);
        var frame = SizeFromClientSize(Size.Empty);
        ClientSize = new(Math.Min(S(1280), area.Width - frame.Width), Math.Min(S(983), area.Height - frame.Height));
    }
    private void SetSmallestSize(Size area)
    {
        var smallest = SizeFromClientSize(new(S(640), S(480)));
        MinimumSize = new(Math.Min(smallest.Width, area.Width), Math.Min(smallest.Height, area.Height));
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        SetSmallestSize(Screen.FromControl(this).WorkingArea.Size);
        Arrange();
    }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

    private void Arrange()
    {
        if (!built || arranging || disposed || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        arranging = true;
        body.SuspendLayout(); footer.SuspendLayout();
        try
        {
            var width = ClientSize.Width;
            ArrangeBand(width);
            var low = ArrangeFooter(width);
            footer.Bounds = new(0, ClientSize.Height - low, width, low);
            var view = new Size(width, Math.Max(1, ClientSize.Height - low - band.Height));
            scroll.Bounds = new(0, band.Height, view.Width, view.Height);
            // A scroll bar makes the content narrower, so the last answer is tried first.
            var needed = ArrangeBody(BodyWidth(view.Width), view.Height);
            if (needed > view.Height != scrolls) { scrolls = !scrolls; needed = ArrangeBody(BodyWidth(view.Width), view.Height); }
            body.Bounds = new(scroll.AutoScrollPosition, new(BodyWidth(view.Width), Math.Max(needed, scrolls ? view.Height + 1 : view.Height)));
        }
        finally { body.ResumeLayout(); footer.ResumeLayout(); arranging = false; }
    }
    private int BodyWidth(int view) => scrolls ? view - SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi) : view;

    private void ArrangeBand(int width)
    {
        band.Bounds = new(0, 0, width, S(64));
        themeBarLabel.Size = new(themeBarLabel.NaturalWidth, S(20));
        themeBarLabel.Margin = new(0, S(10), S(8), 0);
        themes.Width = narrowThemes.Width = S(158);
        var inBand = width >= S(OneRow + 40);
        if (inBand == (band.Trailing is not null)) return;
        band.Trailing = inBand ? themeBar : null;
        // A control outside the window has missed the theme changes.
        if (inBand) ApplyColors(themeBar);
    }
    /// <summary>Gives parts that have moved or changed surface the colors of the window, which Palette.Refresh sees no reason to do.</summary>
    private void ApplyColors(Control moved) { if (IsHandleCreated) Palette.Apply(moved, AppSettings.Load().Theme); }

    private int ArrangeFooter(int width)
    {
        int side = S(20), gap = S(12), right = width - side;
        var narrow = width < S(OneRow);
        copyVideo.Text = narrow ? "" : "Kopiera video";
        copyVideo.Hint = narrow ? null : "Ctrl+C";
        tips.SetToolTip(copyVideo, narrow ? "Kopiera video (Ctrl+C)" : null);
        UiButton[] shown = busy ? [cancelOperation] : [openPrompt, copyVideo];
        foreach (var button in shown) { var size = button.GetPreferredSize(Size.Empty); right -= size.Width; button.Bounds = new(right, 0, size.Width, size.Height); right -= gap; }
        var room = Math.Max(1, right - side - S(4));
        var text = message.GetPreferredSize(new(room, 0));
        var height = Math.Max(S(76), text.Height + S(24));
        foreach (var button in shown) button.Top = (height - button.Height) / 2;
        message.Bounds = new(side, (height - text.Height) / 2, room, text.Height);
        return height;
    }

    // ---- The body ----------------------------------------------------------------------------------------------

    private int ArrangeBody(int width, int height)
    {
        int side = S(20), top = S(14);
        var wide = width >= S(TwoColumns);
        var left = width - side * 2 - (wide ? S(332) : 0);
        var oneRow = left >= S(PlayRow);
        FitFonts();
        var y = oneRow ? Place(timing, side, top, left) : ArrangeCompactInfo(side, left);
        timing.Lead = oneRow ? FileName : null;
        y += S(12);
        var panel = ArrangePages(left);
        // The picture takes the height that the rest leaves, measured with the tallest of the two editing panels so that a change of tab does not move it.
        var stage = wide ? Math.Max(S(240), height - y - new[] { 14, 44, 14, 120, 8, 46, 16 }.Sum(S) - panel.Reference) : S(300);
        preview.Bounds = new(side, y, left, stage);
        var stageTop = y;
        y = ArrangePlayRow(side, preview.Bottom + S(14), left, oneRow) + S(14);
        timeline.Bounds = new(side, y, left, S(120));
        tabs.Bounds = new(side, timeline.Bottom + S(8), left, S(46));
        editPanel.Bounds = new(side, tabs.Bottom, left, Math.Max(panel.Height, wide ? panel.Reference : 0));
        y = editPanel.Bottom;
        narrowThemes.Visible = narrowThemeLabel.Visible = band.Trailing is null;
        if (wide) return Math.Max(y, ArrangeBookmarkColumn(side + left + S(20), stageTop, S(312), y)) + S(16);
        y = ArrangeBookmarkCard(side, y + S(16), left) + S(12);
        y = Place(previewHelp, side, y, left);
        if (band.Trailing is not null) return y + S(16);
        narrowThemeLabel.Bounds = new(side, y + S(24), narrowThemeLabel.NaturalWidth, S(20));
        narrowThemes.Location = new(narrowThemeLabel.Right + S(8), y + S(12));
        return narrowThemes.Bottom + S(16);
    }

    // Native fields and rows draw with their own font, so it follows the window's scale here.
    private void FitFonts()
    {
        var font = Ui.FontFor(this, TextStep.Body16);
        foreach (var inner in new[] { current, trimStart, trimEnd, rangeStart, rangeEnd, coverX, coverY, coverWidth, coverHeight })
            if (!ReferenceEquals(inner.Font, font)) inner.Font = font;
    }

    /// <summary>Places a text and returns where the next thing begins.</summary>
    private static int Place(ReviewLabel text, int x, int y, int width)
    {
        text.Bounds = new(x, y, width, text.HeightFor(width));
        return text.Bottom;
    }
    private static Size PlaceButton(UiButton button, int x, int y, int limit = int.MaxValue)
    {
        var size = button.GetPreferredSize(Size.Empty);
        button.Bounds = new(x, y, Math.Min(size.Width, limit), size.Height);
        return button.Size;
    }

    private int ArrangeCompactInfo(int x, int width)
    {
        undoButton.Text = redoButton.Text = "";
        tips.SetToolTip(undoButton, "Ångra (Ctrl+Z)"); tips.SetToolTip(redoButton, "Gör om (Ctrl+Y)");
        var y = S(12);
        undoButton.Bounds = new(x + width - S(92), y, S(44), S(44));
        redoButton.Bounds = new(x + width - S(44), y, S(44), S(44));
        var room = width - S(104);
        var text = timing.HeightFor(room);
        timing.Bounds = new(x, y + Math.Max(0, (S(44) - text) / 2), room, text);
        return Math.Max(redoButton.Bottom, timing.Bottom);
    }

    private int ArrangePlayRow(int x, int y, int width, bool oneRow)
    {
        var right = x + width;
        frameButton.Icon = oneRow ? UiIcon.Image : UiIcon.None;
        var frame = frameButton.GetPreferredSize(Size.Empty);
        frameButton.Bounds = new(right - frame.Width, y, frame.Width, frame.Height);
        if (oneRow)
        {
            undoButton.Text = "Ångra"; redoButton.Text = "Gör om";
            tips.SetToolTip(undoButton, "Ctrl+Z"); tips.SetToolTip(redoButton, "Ctrl+Y");
            var redo = redoButton.GetPreferredSize(Size.Empty); var undo = undoButton.GetPreferredSize(Size.Empty);
            // Buttons without an edge have air of their own at the sides.
            redoButton.Bounds = new(frameButton.Left - S(4) - redo.Width, y, redo.Width, redo.Height);
            undoButton.Bounds = new(redoButton.Left - S(4) - undo.Width, y, undo.Width, undo.Height);
        }
        // Twice the distance to the field, so that the text is read with the time and not with the button.
        var next = x + PlaceButton(playVideo, x, y).Width + S(16);
        var label = oneRow ? currentLabel.NaturalWidth : S(84);
        var height = currentLabel.HeightFor(label);
        currentLabel.Bounds = new(next, y + (S(44) - height) / 2, label, height);
        currentField.Bounds = new(currentLabel.Right + S(8), y, S(116), S(44));
        return y + S(44);
    }

    private int ArrangeBookmarkColumn(int x, int y, int width, int bottom)
    {
        ShapeBookmarks(ReviewPanel.Shape.Plain);
        var help = previewHelp.HeightFor(width);
        // The list keeps at least two rows and scrolls when the pictures are more than the column holds.
        var room = bottom - y - S(12 + 16 + 44 + 16) - bookmarkHeading.HeightFor(width) - help;
        var end = ArrangeBookmarks(0, 0, width, S(12), Math.Max(S(142), room));
        bookmarkPanel.Bounds = new(x, y, width, end);
        return Place(previewHelp, x, y + end + S(16), width);
    }
    private int ArrangeBookmarkCard(int x, int y, int width)
    {
        ShapeBookmarks(ReviewPanel.Shape.Card);
        bookmarkPanel.Bounds = new(x, y, width, ArrangeBookmarks(S(18), S(16), width - S(36), S(10), S(70) * 4 + S(1) * 2) + S(18));
        return bookmarkPanel.Bottom;
    }
    private void ShapeBookmarks(ReviewPanel.Shape shape)
    {
        if (bookmarkPanel.Edges == shape) return;
        bookmarkPanel.Edges = shape;
        ApplyColors(bookmarkPanel);
    }
    private int ArrangeBookmarks(int x, int y, int width, int gap, int limit)
    {
        y = Place(bookmarkHeading, x, y, width) + gap;
        y = PlaceList(bookmarks, bookmarkFrame, bookmarksEmpty, x, y, width, 70, limit) + S(16);
        openBookmark.Bounds = new(x, y, bookmarkPanel.Edges == ReviewPanel.Shape.Plain ? width : Math.Min(width, openBookmark.GetPreferredSize(Size.Empty).Width), S(44));
        return openBookmark.Bottom;
    }

    /// <summary>A list as high as its rows up to a limit, or the boxed text in its place.</summary>
    private int PlaceList(ListBox list, UiField frame, Label empty, int x, int y, int width, int row, int limit)
    {
        var height = Math.Min(limit, list.Items.Count * S(row) + S(1) * 2);
        frame.Bounds = new(x, y, width, Math.Max(S(row), height));
        var text = ((ReviewLabel)empty).HeightFor(width);
        empty.Bounds = new(x, y, width, text);
        return y + (list.Items.Count == 0 ? text : frame.Height);
    }

    // ---- The four panels ---------------------------------------------------------------------------------------

    private (int Height, int Reference) ArrangePages(int width)
    {
        var chosen = tabs.SelectedIndex;
        tabs.SetItem(0, tabs.Items[0] with { Count = Project.Cuts.Count == 0 ? null : Project.Cuts.Count });
        tabs.SetItem(1, tabs.Items[1] with { Count = Project.Redactions.Count == 0 ? null : Project.Redactions.Count });
        // Från and Till belong to both editing panels and follow the one that is shown.
        var owner = pages[chosen == 1 ? 1 : 0];
        if (rangeFields.Parent != owner)
        {
            owner.Controls.Add(rangeFields);
            // The Tab key reaches the times where they stand: after the first heading's fields, or first.
            rangeFields.TabIndex = chosen == 1 ? 0 : rangeHeading.TabIndex;
        }
        var inner = width - S(36);
        var columns = inner >= S(PanelColumns);
        int cut = ArrangeCutPage(S(18), inner, columns), cover = ArrangeCoverPage(S(18), inner, columns);
        var heights = new[] { cut, cover, ArrangeAudioPage(S(18), inner), ArrangeExportPage(S(18), inner) };
        for (var i = 0; i < pages.Length; i++)
        {
            // The page is a rectangle, so it ends above the panel's rounded corners. The last control is further up than that.
            pages[i].Bounds = new(S(1), 0, width - S(1) * 2, heights[i] - S(6));
            pages[i].Visible = i == chosen;
        }
        return (heights[chosen], Math.Max(cut, cover));
    }

    private int PlaceField(UiField field, int x, int y, int width)
    {
        fieldLabels[field].Bounds = new(x, y, width, S(20));
        field.Bounds = new(x, y + S(23), width, S(44));
        return field.Bottom;
    }
    private void PlaceRange(int x, int y, int each, bool mine)
    {
        if (!mine) return;
        rangeFields.Bounds = new(x, y, each * 2 + S(12), S(67));
        PlaceField(rangeStartField, 0, 0, each); PlaceField(rangeEndField, each + S(12), 0, each);
    }

    private int ArrangeCutPage(int x, int inner, bool columns)
    {
        int top = S(16), head = S(33), second = columns ? x + S(276) : x;
        Place(trimHeading, x, top, columns ? S(252) : inner);
        PlaceField(trimStartField, x, top + head, S(116));
        var y = PlaceField(trimEndField, x + S(128), top + head, S(116));
        var middle = columns ? Math.Max(S(283), (inner - S(300)) / 2) : inner;
        var row = columns ? top : y + S(20);
        Place(rangeHeading, second, row, middle);
        PlaceRange(second, row + head, columns ? S(128) : S(132), tabs.SelectedIndex != 1);
        y = Place(nowHelp, second, row + head + S(67 + 6), middle) + S(10);
        y += PlaceButton(addCut, second, y).Height;
        var third = columns ? second + middle + S(24) : x;
        var room = columns ? x + inner - third : inner;
        row = columns ? top : y + S(20);
        var bottom = Place(cutsHeading, third, row, room);
        bottom = PlaceList(cuts, cutsFrame, cutsEmpty, third, columns ? row + head : bottom + S(10), room, 40, columns ? S(102) : S(162)) + S(8);
        bottom += PlaceButton(restoreCut, third, bottom, room).Height;
        return Math.Max(y, bottom) + S(16);
    }

    private int ArrangeCoverPage(int x, int inner, bool columns)
    {
        int top = S(16), gap = S(10), y = top + S(33), each = columns ? S(128) : S(132);
        Place(coverHeading, x, top, inner);
        PlaceRange(x, y, each, tabs.SelectedIndex == 1);
        var left = columns ? x + each * 2 + S(12 + 24) : x;
        if (!columns) y += S(67 + 12);
        var part = (x + inner - left - gap * 3) / 4;
        for (var i = 0; i < coverFields.Length; i++) PlaceField(coverFields[i], left + i * (part + gap), y, part);
        y += S(67);
        if (!columns)
        {
            y = Place(rectangleStatus, x, y + S(8), inner) + S(12);
            y += PlaceButton(addCover, x, y).Height + S(16);
            y = PlaceList(covers, coversFrame, coversEmpty, x, y, inner, 40, S(162)) + S(8);
            return y + PlaceButton(removeCover, x, y, inner).Height + S(16);
        }
        var button = addCover.GetPreferredSize(Size.Empty).Width;
        Place(rectangleStatus, x, y + S(8), Math.Max(button, each * 2 + S(12)));
        var bottom = Math.Max(rectangleStatus.Bottom + S(8), y + S(35));
        bottom += PlaceButton(addCover, x, bottom).Height;
        var list = Math.Max(left, x + button + S(16));
        var remove = removeCover.GetPreferredSize(Size.Empty).Width;
        PlaceButton(removeCover, x + inner - remove, y + S(11));
        var end = PlaceList(covers, coversFrame, coversEmpty, list, y + S(8), x + inner - remove - S(12) - list, 40, S(71));
        // The text before a rectangle is chosen is the longest. Its height is always kept, so that a selection does not move the picture.
        var spare = Ui.Measure(DrawRectangle, Ui.FontFor(this, TextStep.Small14), rectangleStatus.Width).Height + Ui.Drop(Ui.FontFor(this, TextStep.Small14)) - rectangleStatus.Height;
        return Math.Max(bottom + Math.Max(0, spare), end) + S(16);
    }

    private int ArrangeAudioPage(int x, int inner)
    {
        var columns = inner >= S(600);
        var width = columns ? (inner - S(24)) / 2 : inner;
        var first = ArrangeAudio(x, S(16), width, videoAudioHeading, microphone, systemAudio, videoAudioHelp);
        var second = ArrangeAudio(columns ? x + width + S(24) : x, columns ? S(16) : first + S(20), width, transcribeAudioHeading, transcribeMicrophone, transcribeSystem, transcribeAudioHelp);
        return Math.Max(first, second) + S(16);
    }
    private int ArrangeAudio(int x, int y, int width, ReviewLabel heading, CheckBox one, CheckBox two, ReviewLabel help)
    {
        y = Place(heading, x, y, width) + S(6);
        // The box is drawn inside its focus ring, so the control starts a little to the left of the text above.
        foreach (var box in new[] { one, two }) { box.Bounds = new(x - S(5), y, width + S(5), S(36)); y += S(36); }
        return Place(help, x, y + S(4), width);
    }

    private int ArrangeExportPage(int x, int inner)
    {
        var y = S(18);
        var next = x + PlaceButton(saveVideo, x, y).Width + S(10);
        PlaceButton(saveProject, next, y);
        return Place(exportHelp, x, y + S(44 + 12), Math.Min(inner, S(640))) + S(16);
    }
}
