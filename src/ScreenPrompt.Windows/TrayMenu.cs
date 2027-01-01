namespace ScreenPrompt;

/// <summary>One row in the icon's menu: icon, text and shortcut. The row draws itself in the owner's colors.</summary>
internal sealed class TrayMenuItem : ToolStripMenuItem
{
    private readonly string? hint;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public UiIcon Icon { get; set; }

    public TrayMenuItem(string text, UiIcon icon, Action action, string? hint = null) : base(text)
    {
        Icon = icon; this.hint = hint;
        // Screen readers read the shortcut after the name.
        if (hint is not null) ShortcutKeyDisplayString = hint;
        Click += (_, _) => action();
    }

    private Control Host => Owner!;
    private int S(int value) => Ui.Scale(Host, value);
    public override Size GetPreferredSize(Size constrainingSize)
    {
        if (Owner is null) return base.GetPreferredSize(constrainingSize);
        var key = hint is null ? 0 : KeyCap.Measure(Host, hint).Width + S(24);
        var natural = S(12 + 20 + 12 + 12) + Ui.Measure(Text ?? "", Ui.FontFor(Host, TextStep.Body16)).Width + key;
        return new(Math.Max(S(398), natural), S(42));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Owner is not TrayMenu menu) { base.OnPaint(e); return; }
        var g = e.Graphics; var p = menu.Colors;
        var box = new Rectangle(Point.Empty, Size);
        Ui.Fill(g, box, p.Surface);
        if (Selected && Enabled) Ui.FillRounded(g, box, S(4), p.Sunken);
        var ink = Enabled ? p.Foreground : p.Disabled;
        UiIcons.Draw(g, Icon, new(S(12), (Height - S(20)) / 2, S(20), S(20)), Enabled ? p.Muted : p.Disabled);
        var key = hint is null ? Size.Empty : KeyCap.Measure(menu, hint);
        Ui.DrawText(g, Text ?? "", Ui.FontFor(menu, TextStep.Body16), new(S(44), 0, Math.Max(1, Width - S(56) - key.Width), Height), ink);
        if (hint is not null) KeyCap.Draw(g, menu, hint, new(Width - S(12) - key.Width, (Height - key.Height) / 2, key.Width, key.Height), ink);
    }
}

/// <summary>The menu of the icon in the notification area.</summary>
internal sealed class TrayMenu : ContextMenuStrip
{
    private const string StartupText = "Starta med Windows";
    private readonly ToolTip tip = new() { OwnerDraw = true };
    private readonly string? startupBlocked;
    private bool tipShown;
    internal Palette Colors { get; private set; } = Palette.For(ThemeChoice.Light);
    public TrayMenuItem Startup { get; }
    private TrayMenuItem? record;

    public TrayMenu(string? startupBlocked, Action startup)
    {
        this.startupBlocked = startupBlocked;
        ShowImageMargin = ShowCheckMargin = false; ShowItemToolTips = false;
        AccessibleName = "ScreenPrompt";
        Startup = new(StartupText, UiIcon.Power, startup) { AccessibleDescription = startupBlocked };
        tip.Popup += (_, e) => e.ToolTipSize = TipSize();
        tip.Draw += (_, e) => DrawTip(e.Graphics, e.Bounds);
    }

    public TrayMenuItem Add(string text, UiIcon icon, Action action, string? hint = null)
    {
        var item = new TrayMenuItem(text, icon, action, hint);
        Items.Add(item);
        return item;
    }

    /// <summary>The row that starts a recording, or ends the one that runs.</summary>
    public void AddRecording(Action action, string? hint) { record = Add("", UiIcon.Record, action, hint); ShowRecording(false); }
    private void ShowRecording(bool running)
    {
        if (record is null) return;
        record.Text = running ? "Stoppa och granska" : "Spela in…";
        record.Icon = running ? UiIcon.Stop : UiIcon.Record;
    }

    /// <summary>Shows the current state. An existing registration can still be turned off when a new one is blocked.</summary>
    public void Refresh(bool startupOn, ThemeChoice theme, bool recording = false)
    {
        ShowRecording(recording);
        Startup.Checked = startupOn;
        Startup.Enabled = startupBlocked is null || startupOn;
        Startup.Text = Startup.Enabled ? StartupText : StartupText + " (spärrad i OneDrive)";
        Startup.Icon = startupOn ? UiIcon.Check : UiIcon.Power;
        Colors = Palette.For(theme);
        Palette.Apply(this, theme);
        BackColor = Colors.Surface;
        // The menu computes its own padding, so the space around the rows is their margin.
        var edge = Ui.Scale(this, 6);
        for (var i = 0; i < Items.Count; i++)
            Items[i].Margin = new(edge, i == 0 || Items[i] is ToolStripSeparator ? edge : 0, edge, i == Items.Count - 1 || Items[i] is ToolStripSeparator ? edge : 0);
    }

    // Windows' own measure counts text columns that these rows do not have.
    public override Size GetPreferredSize(Size proposedSize)
    {
        var sizes = Items.Cast<ToolStripItem>().Select(item => (item is ToolStripSeparator ? new Size(0, item.GetPreferredSize(Size.Empty).Height) : item.GetPreferredSize(Size.Empty)) + item.Margin.Size).ToArray();
        return sizes.Length == 0 ? base.GetPreferredSize(proposedSize) : new(sizes.Max(size => size.Width), sizes.Sum(size => size.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Colors.WindowBorder);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnMouseMove(MouseEventArgs mea)
    {
        base.OnMouseMove(mea);
        var wanted = startupBlocked is not null && GetItemAt(mea.Location) == Startup;
        if (wanted == tipShown) return;
        tipShown = wanted;
        if (wanted) tip.Show(startupBlocked, this, Startup.Bounds.Left, Startup.Bounds.Bottom + Ui.Scale(this, 4)); else tip.Hide(this);
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e) { tipShown = false; tip.Hide(this); base.OnClosed(e); }

    internal Size TipSize()
    {
        var inside = Ui.Scale(this, 380);
        return new(inside + Ui.Scale(this, 24), Ui.Measure(startupBlocked ?? "", Ui.FontFor(this, TextStep.Small14), inside).Height + Ui.Scale(this, 20));
    }
    internal void DrawTip(Graphics g, Rectangle bounds)
    {
        Ui.Fill(g, bounds, Colors.Foreground);
        Ui.DrawParagraph(g, startupBlocked ?? "", Ui.FontFor(this, TextStep.Small14), Rectangle.Inflate(bounds, -Ui.Scale(this, 12), -Ui.Scale(this, 10)), Colors.Background);
    }
    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
}
