using System.Globalization;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Dialog that asks for the number of a line.</summary>
/// <param name="current">Number of the current line, counted from 1.</param>
/// <param name="count">Number of lines.</param>
internal sealed class GoToLineDialog(int current, int count) : Dialog<int?>("Go To Line")
{
    private readonly string Label = string.Create(CultureInfo.InvariantCulture, $"Line number (1 - {count}):");

    private string Text = current.ToString(CultureInfo.InvariantCulture);

    public override void Build(Ui ui)
    {
        using (ui.Row(Label))
        {
            ui.TextField("", ref Text);
        }
    }

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("OK", isDefault: true))
        {
            // Any other text goes to the start of the current line
            var number = EditedNumber.TryParse(Text, isWhole: true, out var line) ? line : current;
            Close((int)Math.Clamp(number, 1, count));
        }

        if (ui.Button("Cancel"))
        {
            Cancel();
        }
    }
}
