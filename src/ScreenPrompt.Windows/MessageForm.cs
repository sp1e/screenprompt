using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>A named answer. The result is what the caller gets back.</summary>
public sealed record MessageChoice(string Text, DialogResult Result, ButtonRole Role = ButtonRole.Secondary, UiIcon Icon = UiIcon.None, bool IconAfterText = false, string? Hint = null);

/// <summary>What the window says. Question is the heading, Explanation the text below it.</summary>
public sealed record MessageText(string Question, string? Explanation = null)
{
    /// <summary>Text in the title bar.</summary>
    public string Title { get; init; } = "ScreenPrompt";
    /// <summary>File or folder in a box of its own, where it can be selected and copied.</summary>
    public string? Path { get; init; }
    /// <summary>Text after the path.</summary>
    public string? PathNote { get; init; }
    /// <summary>Answers below each other in full width, for three or more. Answers that do not fit in a row are always stacked.</summary>
    public bool Stacked { get; init; }
    /// <summary>Answer that has the focus, when it is another than the safe one. Esc still gives the safe answer.</summary>
    public DialogResult? Preferred { get; init; }
    /// <summary>Keeps the window out of screenshots and recordings.</summary>
    public bool ExcludeFromCapture { get; init; }
}

/// <summary>The app's own message window. The safe answer has the focus and is what Esc and the close button give.</summary>
public sealed class MessageForm : Form
{
    private const int TextWidth = 452, MaximumWidth = 572, ButtonWidth = 96, PathInset = 10;
    private readonly MessageText message;
    private readonly MessageChoice safe;
    private readonly List<Control> texts = [];
    private readonly List<UiButton> buttons = [];
    private readonly UiButton safeButton;
    private TextBox? path;
    private UiField? pathBox;
    private bool arranging;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    internal IReadOnlyList<UiButton> Buttons => buttons;

    /// <summary>Asks a question and returns the chosen answer's result. The owner may be null.</summary>
    public static DialogResult Ask(IWin32Window? owner, MessageText message, MessageChoice safe, params MessageChoice[] others)
    {
        using var form = new MessageForm(message, safe, others);
        var parent = Usable(owner);
        form.StartPosition = parent is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        form.ShowInTaskbar = parent is null;
        form.TopMost = parent is Form { TopMost: true };
        return parent is null ? form.ShowDialog() : form.ShowDialog(parent);
    }
    public static DialogResult Ask(IWin32Window? owner, string question, string? explanation, MessageChoice safe, params MessageChoice[] others) =>
        Ask(owner, new MessageText(question, explanation), safe, others);

    /// <summary>Tells something that needs no decision.</summary>
    public static void Tell(IWin32Window? owner, MessageText message, string button = "OK") =>
        Ask(owner, message, new MessageChoice(button, DialogResult.OK, ButtonRole.Primary));
    public static void Tell(IWin32Window? owner, string heading, string? explanation = null, string button = "OK") =>
        Tell(owner, new MessageText(heading, explanation), button);

    // An owner that is closed or hidden would hide the question with it.
    private static IWin32Window? Usable(IWin32Window? owner) => owner is Control control && (control.IsDisposed || !control.IsHandleCreated || !control.Visible) ? null : owner;

    public MessageForm(MessageText message, MessageChoice safe, params MessageChoice[] others)
    {
        ArgumentNullException.ThrowIfNull(message); ArgumentNullException.ThrowIfNull(safe);
        this.message = message; this.safe = safe;
        Text = message.Title; AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        AccessibleRole = AccessibleRole.Dialog; AccessibleName = message.Question; AccessibleDescription = message.Explanation;
        KeyPreview = true; DialogResult = DialogResult.None;
        Ui.Role(this, UiRole.Surface);

        AddText(message.Question, UiRole.Section);
        if (message.Explanation is { Length: > 0 } explanation) AddText(explanation, UiRole.Default);
        if (message.Path is { Length: > 0 } file) AddPath(file);
        if (message.PathNote is { Length: > 0 } note) AddText(note, UiRole.Default);

        // In a row the safe answer stands first, stacked it stands last.
        foreach (var choice in others) AddButton(choice);
        safeButton = AddButton(safe, message.Stacked ? buttons.Count : 0);
        CancelButton = safeButton;
        // CancelButton gives its button the result Cancel when it has none of its own.
        safeButton.DialogResult = safe.Result;
        for (var i = 0; i < buttons.Count; i++) buttons[i].TabIndex = i;
        if (path is not null) path.TabIndex = buttons.Count;
        Palette.Apply(this, AppSettings.Load().Theme);
        ActiveControl = FirstChoice;
        Arrange();
    }

    private UiButton FirstChoice => buttons.FirstOrDefault(button => button.DialogResult == message.Preferred) ?? safeButton;

    private void AddText(string text, UiRole role) { var label = Ui.Text(text, role); label.AutoSize = false; texts.Add(label); Controls.Add(label); }

    private void AddPath(string file)
    {
        path = new TextBox { Text = file, ReadOnly = true, Multiline = true, Font = Ui.Small, AccessibleName = "Sökväg" };
        pathBox = new UiField(path, PathInset);
        texts.Add(pathBox); Controls.Add(pathBox);
    }

    private UiButton AddButton(MessageChoice choice, int at = -1)
    {
        var button = new UiButton { Text = choice.Text, AccessibleName = choice.Text, Role = choice.Role, Icon = choice.Icon, IconAfterText = choice.IconAfterText, Hint = choice.Hint, DialogResult = choice.Result };
        // A modal window closes on DialogResult. The click also closes a window that was opened with Show.
        button.Click += (_, _) => { if (!Modal) { DialogResult = choice.Result; Close(); } };
        buttons.Insert(at < 0 ? buttons.Count : at, button); Controls.Add(button);
        return button;
    }

    private void Arrange()
    {
        if (arranging) return;
        arranging = true;
        SuspendLayout();
        int side = Ui.Scale(this, 24), gap = Ui.Scale(this, 10), width = Ui.Scale(this, TextWidth), limit = Ui.Scale(this, MaximumWidth);
        foreach (var button in buttons)
        {
            var wanted = button.GetPreferredSize(Size.Empty);
            button.Size = wanted with { Width = Math.Max(wanted.Width, Ui.Scale(this, ButtonWidth)) };
        }
        var row = buttons.Sum(button => button.Width) + gap * (buttons.Count - 1);
        var stacked = message.Stacked || row > limit;
        if (!stacked) width = Math.Max(width, row);
        var y = Ui.Scale(this, 22);
        foreach (var text in texts) y = PlaceText(text, side, y, width);
        y += Ui.Scale(this, 14);
        var x = side + width - row;
        foreach (var button in buttons)
        {
            if (stacked) { button.Bounds = new(side, y, width, button.Height); y += button.Height + Ui.Scale(this, 8); }
            else { button.Location = new(x, y); x += button.Width + gap; }
        }
        ClientSize = new(width + side * 2, (stacked ? y - Ui.Scale(this, 8) : y + buttons[0].Height) + Ui.Scale(this, 20));
        ResumeLayout();
        arranging = false;
    }

    private int PlaceText(Control text, int side, int y, int width)
    {
        if (text == pathBox)
        {
            // The field places the text inside its margin and its frame.
            int inset = Ui.Scale(this, PathInset) + Ui.Scale(this, 1);
            // Broken like the text box breaks it, with a few pixels for the box's own margins.
            var lines = TextRenderer.MeasureText(path!.Text, path.Font, new(width - inset * 2 - Ui.Scale(this, 6), int.MaxValue), TextFormatFlags.TextBoxControl | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height + Ui.Scale(this, 6);
            text.Bounds = new(side, y + Ui.Scale(this, 4), width, lines + inset * 2);
            return text.Bottom + Ui.Scale(this, 12);
        }
        var size = text.GetPreferredSize(new(width + Ui.Scale(this, 6), 0));
        text.Bounds = new(side - Ui.Scale(this, 3), y, width + Ui.Scale(this, 6), size.Height);
        return text.Bottom + Ui.Scale(this, 8);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (message.ExcludeFromCapture) RecordingWindows.ExcludeFromCapture(Handle);
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); Arrange(); }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        FirstChoice.Select();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The close button gives the safe answer, also when that answer is OK or No.
        if (!buttons.Any(button => button.DialogResult == DialogResult) || DialogResult == DialogResult.None) DialogResult = safe.Result;
        base.OnFormClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Windows' own message boxes copy their text with Ctrl+C.
        if (e.KeyData != (Keys.Control | Keys.C) || path is { Focused: true, SelectionLength: > 0 }) return;
        e.Handled = e.SuppressKeyPress = true;
        try { Clipboard.SetText(PlainText); }
        catch (System.Runtime.InteropServices.ExternalException error) { System.Diagnostics.Debug.WriteLine("Meddelandet kunde inte kopieras: " + error.Message); }
    }

    internal string PlainText => string.Join("\r\n\r\n", new[] { message.Title, message.Question, message.Explanation, message.Path, message.PathNote, string.Join("   ", buttons.Select(b => b.Text)) }.Where(part => part is { Length: > 0 }));
}
