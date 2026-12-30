namespace ScreenPrompt;

/// <summary>A window with a fixed width whose height follows its content. The content is the first control.</summary>
public abstract class UiFittedForm : Form
{
    private readonly int width;
    private UiStack? content;
    private WayBand? band;

    /// <summary>The width is given at 100 %.</summary>
    private protected UiFittedForm(int width) { this.width = width; AutoScaleMode = AutoScaleMode.None; }

    private protected void Fill(UiStack stack, WayBand? above = null)
    {
        content = stack; band = above;
        stack.AutoSize = false; stack.Dock = DockStyle.Fill;
        Controls.Add(stack);
        if (above is not null) Controls.Add(above);
        Fit();
    }

    private void Fit()
    {
        if (content is null) return;
        var inside = Ui.Scale(this, width);
        var size = new Size(inside, content.GetPreferredSize(new(inside - Padding.Horizontal, 0)).Height + (band?.Height ?? 0) + Padding.Vertical);
        if (ClientSize != size) ClientSize = size;
    }

    // Before the layout, so that the controls are placed in the new size.
    protected override void OnLayout(LayoutEventArgs levent) { Fit(); base.OnLayout(levent); }
}
