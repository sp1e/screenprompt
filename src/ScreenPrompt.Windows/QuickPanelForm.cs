using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>What the panel shows when it opens. Captured once; the panel is rebuilt on every open.</summary>
public readonly record struct QuickPanelState(bool Recording, bool Busy, bool CaptureHotkey, bool RecordHotkey);

/// <summary>Small panel above the notification-area icon, opened with a left click.</summary>
public sealed class QuickPanelForm : Form
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private const int ContentWidth = 260;
    private readonly Point anchor;
    private readonly Palette colors;
    private readonly bool hideFromCapture;
    private bool closing;

    public QuickPanelForm(QuickPanelState state, Point anchor, Action capture, Action record, Action openVideo, Action openHome)
    {
        this.anchor = anchor;
        var theme = AppSettings.Load().Theme;
        colors = Palette.For(theme);
        hideFromCapture = state.Recording || state.Busy;
        Text = "ScreenPrompt"; AccessibleName = "ScreenPrompt snabbpanel";
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new(1);
        var body = Ui.Role(new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(16, 14, 16, 10) }, UiRole.Surface);
        body.Controls.Add(Ui.Text("ScreenPrompt", UiRole.Heading, margin: new(0, 0, 0, 2)));
        var summary = state.Busy ? "Inspelningen startar eller färdigställs." : state.Recording ? "Inspelning pågår." : "Ta en skärmbild eller spela in skärmen.";
        var summaryLabel = Ui.Text(summary, state.Recording ? UiRole.Danger : UiRole.Muted, ContentWidth, new(0, 0, 0, 10));
        summaryLabel.Font = Ui.Body;
        body.Controls.Add(summaryLabel);
        var captureButton = Wide(Ui.Button(state.Recording ? "Ta bild" : "Ny skärmbild", () => Run(capture),
            state.Recording ? ButtonRole.Secondary : ButtonRole.Primary, state.CaptureHotkey ? "Ctrl+Alt+Shift+S" : null));
        var recordButton = Wide(Ui.Button(state.Recording ? "Stoppa och granska" : "Spela in…", () => Run(record),
            state.Recording ? ButtonRole.Primary : ButtonRole.Secondary, state.RecordHotkey ? "Ctrl+Alt+Shift+R" : null));
        captureButton.Enabled = recordButton.Enabled = !state.Busy;
        var videoButton = Wide(Ui.Button("Öppna video…", () => Run(openVideo)));
        videoButton.Enabled = !state.Recording && !state.Busy;
        UiButton[] buttons = [captureButton, recordButton, videoButton, Wide(Ui.Button("Öppna ScreenPrompt", () => Run(openHome), ButtonRole.Quiet))];
        // Shortcut hints differ in length; give every button the widest one's width.
        int widest = buttons.Max(b => b.GetPreferredSize(Size.Empty).Width);
        foreach (var button in buttons) button.MinimumSize = new(widest, 0);
        body.Controls.AddRange(buttons);
        Controls.Add(body);
        Palette.Apply(this, theme);
        // Windows 11 rounds the corners; older builds ignore the attribute.
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        // A focused button wins over AcceptButton, so Enter follows the highlighted button only if it has focus.
        AcceptButton = state.Recording ? recordButton : captureButton;
        if (!state.Busy) ActiveControl = state.Recording ? recordButton : captureButton;
    }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } // CS_DROPSHADOW
    }

    private UiButton Wide(UiButton button)
    {
        button.MinimumSize = new(Ui.Scale(this, ContentWidth), 0);
        button.Margin = new(0, 0, 0, 6);
        return button;
    }

    // Close first so a capture never photographs the panel, then run the action from the message loop.
    private void Run(Action action)
    {
        if (closing) return;
        closing = true; // Hiding deactivates the panel; closing it there would drop the queued action.
        Hide();
        BeginInvoke(new Action(() => { Close(); action(); }));
    }

    // Same as the recording bar: the panel must not end up in the recording it controls.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (hideFromCapture) RecordingWindows.ExcludeFromCapture(Handle);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!DiagnosticMode) PlaceNear(anchor);
    }

    private void PlaceNear(Point point)
    {
        PerformLayout();
        Location = Place(point, Size, Screen.FromPoint(point).WorkingArea, Ui.Scale(this, 12));
    }

    /// <summary>Top-left corner for a panel of the given size: centred above the click, kept inside the working area.
    /// A click on the taskbar lies outside that area, so the panel ends up along the taskbar's edge.</summary>
    public static Point Place(Point point, Size panel, Rectangle area, int gap)
    {
        int left = area.Left + gap, top = area.Top + gap;
        return new(Math.Clamp(point.X - panel.Width / 2, left, Math.Max(left, area.Right - panel.Width - gap)),
            Math.Clamp(point.Y - panel.Height - gap, top, Math.Max(top, area.Bottom - panel.Height - gap)));
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!DiagnosticMode && !closing) Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        closing = !e.Cancel;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(colors.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
