namespace ScreenPrompt;

public sealed class RecordingPreparationForm : Form
{
    private bool mayClose;
    private readonly Action cancel;
    private readonly Label text = new() { Text = "Förbereder inspelningen…", Dock = DockStyle.Top, AutoSize = true, Padding = new(0, 0, 0, 12) };
    protected override bool ShowWithoutActivation => true;
    public RecordingPreparationForm(Action cancel)
    {
        this.cancel = cancel;
        Text = "ScreenPrompt"; ClientSize = new(410, 140); FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.CenterScreen; Padding = new(20);
        var progress = new ProgressBar { Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = 12 };
        var button = new Button { Text = "Avbryt", Dock = DockStyle.Bottom, Height = 35 };
        button.Click += (_, _) => RequestCancel();
        Controls.Add(button); Controls.Add(progress); Controls.Add(text);
        Palette.Apply(this, AppSettings.Load().Theme);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RecordingWindows.ExcludeFromCapture(Handle); }
    private void RequestCancel() { text.Text = "Avbryter…"; cancel(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    { if (!mayClose) { e.Cancel = true; RequestCancel(); } base.OnFormClosing(e); }
    public void Complete() { mayClose = true; Close(); }
}
