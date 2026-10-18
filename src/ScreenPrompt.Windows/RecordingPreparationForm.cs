namespace ScreenPrompt;

public sealed class RecordingPreparationForm : Form
{
    private bool mayClose;
    private readonly Action cancel;
    private readonly Label text = Ui.Role(new Label { Text = "Förbereder inspelningen…", Dock = DockStyle.Top, AutoSize = true, Padding = new(0, 0, 0, 12) }, UiRole.Heading);
    protected override bool ShowWithoutActivation => true;
    public RecordingPreparationForm(Action cancel)
    {
        this.cancel = cancel;
        Text = "ScreenPrompt"; ClientSize = new(420, 150); FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.CenterScreen; Padding = new(22, 20, 22, 16);
        var progress = new ProgressBar { Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = 8, MarqueeAnimationSpeed = 40 };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var button = Ui.Button("Avbryt", RequestCancel);
        button.Margin = Padding.Empty;
        footer.Controls.Add(button);
        Controls.Add(footer); Controls.Add(progress); Controls.Add(text);
        Palette.Apply(this, AppSettings.Load().Theme);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RecordingWindows.ExcludeFromCapture(Handle); }
    private void RequestCancel() { text.Text = "Avbryter…"; cancel(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    { if (!mayClose) { e.Cancel = true; RequestCancel(); } base.OnFormClosing(e); }
    public void Complete() { mayClose = true; Close(); }
}
