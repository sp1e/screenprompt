using System.ComponentModel;

namespace ScreenPrompt;

/// <summary>Tooltip in the app's own colors: dark on light windows and light on dark ones.</summary>
public sealed class PromptToolTip : ToolTip
{
    public PromptToolTip()
    {
        OwnerDraw = true;
        Popup += (_, e) =>
        {
            if (e.AssociatedControl is not { } control) return;
            var text = Ui.Measure(GetToolTip(control) ?? "", Ui.FontFor(control, TextStep.Small14));
            e.ToolTipSize = new(text.Width + Ui.Scale(control, 22), text.Height + Ui.Scale(control, 14));
        };
        Draw += (_, e) => Paint(e.Graphics, e.Bounds, e.AssociatedControl!, e.ToolTipText ?? "");
    }

    internal static void Paint(Graphics g, Rectangle bounds, Control control, string text)
    {
        var p = (control as IThemed)?.Colors ?? Palette.For(AppSettings.Load().Theme);
        Ui.Fill(g, bounds, p.Foreground);
        Ui.DrawText(g, text, Ui.FontFor(control, TextStep.Small14), bounds, p.Background, HorizontalAlignment.Center);
    }
}
