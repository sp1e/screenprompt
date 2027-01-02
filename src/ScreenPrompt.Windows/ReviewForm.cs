using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>The frame that the three review windows share: the quiet band at the top, the low footer with the status and the buttons,
/// and the appearance list in the band or, without room there, last among the contents. The window itself only fills the space between.</summary>
public abstract class ReviewForm : PromptScaledForm
{
    private readonly int inset;
    private protected readonly WayBand band;
    private protected readonly PromptAppearance appearance;
    private protected readonly PromptToolTip tips = new();
    private protected PromptFooter footer = null!;
    /// <summary>The line at the left of the footer.</summary>
    private protected UiStatus message = null!;

    /// <param name="inset">Distance from the window's edge to the contents, which the band and the footer follow.</param>
    private protected ReviewForm(WayStop current, int inset)
    {
        this.inset = inset;
        band = new() { Quiet = true, Inset = inset, Current = current };
        appearance = new(text => message.Show(text, StatusKind.Error));
        tips.SetToolTip(appearance.List, "Utseende");
    }

    /// <summary>Puts the parts in the window, from the top: band, the bar above the contents, contents and footer. Tab follows the same order.</summary>
    private protected void BuildFrame(Control content, UiButton[] buttons, Control? above = null)
    {
        footer = new(slim: true, buttons) { Inset = inset };
        message = footer.Status;
        Control[] order = above is null ? [band, content, footer] : [band, above, content, footer];
        for (var i = 0; i < order.Length; i++) order[i].TabIndex = i;
        content.Dock = DockStyle.Fill;
        // The part that is added last takes its edge first, and the contents take what is left.
        Controls.AddRange(above is null ? [content, footer, band] : [content, footer, above, band]);
        PlaceAppearance(null);
    }

    /// <summary>Moves the appearance list to the end of these contents, or to the band when there are none.</summary>
    private protected void PlaceAppearance(Control? content)
    {
        var home = content ?? band;
        if (appearance.Parent == home) return;
        var active = ActiveControl == appearance.List;
        if (content is null)
        {
            appearance.Parent?.Controls.Remove(appearance);
            band.Trailing = appearance;
        }
        else
        {
            band.Trailing = null;
            content.Controls.Add(appearance);
            appearance.TabIndex = content.Controls.Count;
        }
        appearance.OnBand(content is null);
        // The quiet band has colors of its own, which only the band can hand on.
        WindowTheme.Repaint(content is null ? band : appearance);
        if (active) ActiveControl = appearance.List;
    }

    // The contents have their new size and are done with their own layout here. Any earlier, a scroll bar for the old contents would stay.
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (footer is not null) Arrange(); }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) tips.Dispose();
    }
}
