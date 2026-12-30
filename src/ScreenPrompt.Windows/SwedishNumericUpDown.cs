namespace ScreenPrompt;

/// <summary>Number field that shows and reads a decimal comma whatever the Windows region; a typed point also works.</summary>
public sealed class SwedishNumericUpDown : NumericUpDown
{
    private static readonly System.Globalization.CultureInfo Swedish = System.Globalization.CultureInfo.GetCultureInfo("sv-SE");

    protected override void UpdateEditText() => Text = Value.ToString("F" + DecimalPlaces, Swedish);

    protected override void ValidateEditText()
    {
        // The base parser uses the current culture, where en-GB reads "1,5" as 15.
        if (UserEdit && decimal.TryParse(Text.Trim().Replace('.', ','), System.Globalization.NumberStyles.Number, Swedish, out var typed))
            Value = Math.Clamp(typed, Minimum, Maximum);
        UserEdit = false;
        UpdateEditText();
    }

    public override void UpButton() { if (UserEdit) ValidateEditText(); base.UpButton(); }
    public override void DownButton() { if (UserEdit) ValidateEditText(); base.DownButton(); }
}
