namespace ScreenPrompt;

public sealed class RecordingPreparationForm : UiFittedForm
{
    private bool mayClose;
    private readonly Action cancel;
    private readonly Label text = Ui.Text("Förbereder inspelningen…", UiRole.Heading);
    private readonly UiButton cancelButton;
    protected override bool ShowWithoutActivation => true;

    public RecordingPreparationForm(Action cancel) : base(420)
    {
        this.cancel = cancel;
        Text = "ScreenPrompt"; FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        cancelButton = Ui.Button("Avbryt", RequestCancel);
        Fill(new UiStack(gap: 16) { Edges = new(22, 20, 22, 16) }.Add(text)
            .Add(new UiProgress { Value = null, AccessibleName = "Förbereder inspelningen" })
            .Add(new UiStack(StackFlow.Row).Add(cancelButton, push: true)));
        Palette.Apply(this, AppSettings.Load().Theme);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RecordingWindows.ExcludeFromCapture(Handle); }
    internal void RequestCancel() { text.Text = "Avbryter…"; cancelButton.Enabled = false; cancel(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    { if (!mayClose) { e.Cancel = true; RequestCancel(); } base.OnFormClosing(e); }
    public void Complete() { mayClose = true; Close(); }
}
