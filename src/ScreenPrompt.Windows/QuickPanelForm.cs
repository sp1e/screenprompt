using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>What the panel shows when it opens. Captured once; the panel is rebuilt on every open.</summary>
/// <param name="Progress">Word beside the current stop, such as the recorded time.</param>
/// <param name="ReviewOpen">A review is open, so that the band can lead to it.</param>
public readonly record struct QuickPanelState(bool Recording, bool Busy, bool CaptureHotkey, bool RecordHotkey, string? Progress = null, bool ReviewOpen = false);

/// <summary>Small panel above the notification-area icon, opened with a left click.</summary>
public sealed class QuickPanelForm : UiFittedForm
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool DiagnosticMode { get; set; }
    protected override bool ShowWithoutActivation => DiagnosticMode;
    private readonly Point anchor;
    private readonly Palette colors;
    private readonly bool hideFromCapture;
    private bool closing;

    public QuickPanelForm(QuickPanelState state, Point anchor, Action capture, Action record, Action openVideo, Action openHome, Action<WayStop>? goTo = null) : base(412)
    {
        this.anchor = anchor;
        var theme = AppSettings.Load().Theme;
        colors = Palette.For(theme);
        hideFromCapture = state.Recording || state.Busy;
        Text = "ScreenPrompt"; AccessibleName = "ScreenPrompt snabbpanel";
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
        StartPosition = FormStartPosition.Manual; Padding = new(1);
        // The buttons start and end where the band's first node and last word do.
        var body = Ui.Role(new UiStack(gap: 10) { Edges = new(12, 16, 12, 12) }, UiRole.Surface);
        body.Add(Heading(state));
        var captureButton = Wide(state.Recording ? "Ta bild" : "Ny skärmbild", state.Recording ? UiIcon.Camera : UiIcon.Region, capture,
            state.Recording ? ButtonRole.Secondary : ButtonRole.Primary, state.CaptureHotkey ? "F1" : null);
        var recordButton = Wide(state.Recording ? "Stoppa och granska" : "Spela in…", state.Recording ? UiIcon.Stop : UiIcon.Record, record,
            state.Recording ? ButtonRole.Primary : ButtonRole.Secondary, state.RecordHotkey ? GlobalHotkey.RecordText : null);
        captureButton.Enabled = recordButton.Enabled = !state.Busy;
        var videoButton = Wide("Öppna video…", UiIcon.Film, openVideo, ButtonRole.Secondary);
        videoButton.Enabled = !state.Recording && !state.Busy;
        foreach (var button in new[] { captureButton, recordButton, videoButton, Wide("Öppna ScreenPrompt", UiIcon.Window, openHome, ButtonRole.Quiet) })
            body.Add(button, fill: true);
        Fill(body, Band(state, goTo));
        Palette.Apply(this, theme);
        // Windows 11 rounds the corners; older builds ignore the attribute.
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        // A focused button wins over AcceptButton, so Enter follows the highlighted button only if it has focus.
        AcceptButton = state.Recording ? recordButton : captureButton;
        if (!state.Busy) ActiveControl = state.Recording ? recordButton : captureButton;
    }

    /// <summary>What goes on right now. The buttons below say what can be done about it.</summary>
    private static Control Heading(QuickPanelState state)
    {
        if (!state.Busy) return Ui.Text(state.Recording ? "Inspelning pågår" : "Vad vill du göra?", UiRole.Heading);
        var ring = new UiStatus { Margin = Padding.Empty };
        ring.Show("", StatusKind.Busy); ring.AccessibleName = "Pågår";
        // A recording that is about to end still counts as a recording.
        return UiStack.Row(0, ring, Ui.Text(state.Recording ? "Inspelningen färdigställs" : "Inspelningen startar", UiRole.Heading));
    }

    private WayBand Band(QuickPanelState state, Action<WayStop>? goTo)
    {
        var band = new WayBand { Compact = true, Recording = state.Recording && !state.Busy, TabIndex = 1 };
        band.SetStatus(WayStop.Record, state.Progress);
        // While a recording runs, the next stop is reached by stopping it.
        band.SetStopEnabled(WayStop.Review, goTo is not null && !state.Busy && (state.Recording || state.ReviewOpen));
        band.SetStopEnabled(WayStop.HandOver, goTo is not null && !state.Busy && !state.Recording && state.ReviewOpen);
        band.StopSelected += (_, e) => Run(() => goTo?.Invoke(e.Stop));
        return band;
    }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } // CS_DROPSHADOW
    }

    private UiButton Wide(string text, UiIcon icon, Action action, ButtonRole role, string? hint = null)
    {
        var button = Ui.Button(text, () => Run(action), role, hint);
        button.Icon = icon; button.TextAlign = ContentAlignment.MiddleLeft; button.MinimumSize = new(0, Ui.Scale(this, 48));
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
        using var pen = new Pen(colors.WindowBorder);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
