using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Label with an <see cref="ItemText"/> inside. A cut text shows whole in the tooltip.</summary>
internal sealed class TextPart : Control
{
    private string Text = string.Empty;

    public override string Value => Text;

    protected override ReadOnlySpan<char> HiddenText => IsCut ? Text : default;

    /// <summary>Adds a label as the current container, for the <see cref="ItemText"/> and what is beside it.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="text">Text that the <see cref="ItemText"/> shows.</param>
    /// <param name="style">Layout options of the label.</param>
    /// <param name="file">Source file of the view that builds the label.</param>
    /// <param name="line">Line of the view that builds the label.</param>
    public static Scope Open(Ui ui, string name, string text, in LayoutStyle style, string file, int line)
    {
        var part = ui.Add<TextPart>(Role.Label, name, file, line, style);
        part.Text = text;
        return ui.Enter(part, file, line);
    }
}
