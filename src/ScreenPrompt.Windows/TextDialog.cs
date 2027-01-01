using ScreenPrompt.Media;

namespace ScreenPrompt;

/// <summary>Asks for a text of several lines, for a marking in a picture or a ready prompt.</summary>
public sealed class TextDialog : PromptScaledForm
{
    private readonly LimitedTextBox input = new() { AccessibleName = "Text", TabIndex = 0 };
    private readonly PromptLabel fullNotice = new("", TextStep.Strong14, UiRole.Danger) { Icon = UiIcon.Warning };
    private readonly PromptLabel description;
    private readonly UiField field;
    private readonly UiButton ok;
    private readonly UiButton cancel;
    private TextDialog(string title, string description, string accept, string initial, int maximumLength)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        this.description = new(description, TextStep.Body16);
        input.AccessibleDescription = description;
        input.MaxLength = maximumLength;
        input.Text = initial;
        input.Full += () => ShowNotice($"Fältet är fullt. Det rymmer högst {maximumLength.ToString("#,0", System.Globalization.CultureInfo.GetCultureInfo("sv-SE"))} tecken, och resten av texten kom inte med.");
        // A line break that does not fit is dropped whole, so a full field can hold one character less.
        input.TextChanged += (_, _) => { if (input.TextLength < maximumLength - 1) ShowNotice(""); };
        field = new UiField(input, 13) { TabIndex = 0 };
        cancel = new UiButton { Text = "Avbryt", AccessibleName = "Avbryt", Hint = "Esc", DialogResult = DialogResult.Cancel, AutoSize = false, TabIndex = 1 };
        ok = new UiButton { Text = accept, AccessibleName = accept, Role = ButtonRole.Primary, Icon = UiIcon.Check, Hint = "Enter", DialogResult = DialogResult.OK, AutoSize = false, TabIndex = 2 };
        Controls.AddRange([this.description, field, fullNotice, cancel, ok]);
        AcceptButton = ok;
        CancelButton = cancel;
        SetSizes(new(620, 330), new(440, 260));
        Palette.Apply(this, AppSettings.Load().Theme);
        Arrange();
    }

    private void ShowNotice(string text)
    {
        if (fullNotice.Text == text) return;
        fullNotice.Text = text;
        field.Error = text.Length > 0;
        Arrange();
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

    private protected override void Arrange()
    {
        if (ok is null || ClientSize.Width <= 0) return;
        int side = S(24), width = ClientSize.Width - side * 2, y = S(20);
        var text = description.SizeFor(width);
        description.Bounds = new(side, y, width, text.Height);
        y += text.Height + S(10);
        Size accept = ok.GetPreferredSize(Size.Empty), safe = cancel.GetPreferredSize(Size.Empty);
        var bottom = ClientSize.Height - S(20) - accept.Height;
        ok.Bounds = new(side + width - accept.Width, bottom, accept.Width, accept.Height);
        cancel.Bounds = new(ok.Left - S(10) - safe.Width, bottom, safe.Width, safe.Height);
        bottom -= S(16);
        var full = fullNotice.Text.Length > 0;
        fullNotice.Visible = full;
        if (full)
        {
            var notice = fullNotice.SizeFor(width);
            fullNotice.Bounds = new(side, bottom - notice.Height, width, notice.Height);
            bottom -= notice.Height + S(10);
        }
        input.Font = UiFonts.Pixels(TextWeight.Regular, S(16));
        field.Bounds = new(side, y, width, Math.Max(S(60), bottom - y));
    }

    public static string? Ask(IWin32Window? owner, string title, string description, string accept = "Använd text", string initial = "", int maximumLength = PromptWorkspace.MaximumTextCharacters)
    {
        using var dialog = new TextDialog(title, description, accept, initial, maximumLength);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.input.Text : null;
    }

    // Windows cuts typed and pasted text at MaxLength without a word; EN_MAXTEXT is its only signal.
    private sealed class LimitedTextBox : PromptTextArea
    {
        // Enter accepts the dialog, and Ctrl+Enter makes a new line.
        public LimitedTextBox() => AcceptsReturn = false;
        private const int ReflectedCommand = 0x2111;
        private const int MaximumTextReached = 0x0501;
        public event Action? Full;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == ReflectedCommand && ((m.WParam.ToInt64() >> 16) & 0xFFFF) == MaximumTextReached) Full?.Invoke();
        }
    }
}
