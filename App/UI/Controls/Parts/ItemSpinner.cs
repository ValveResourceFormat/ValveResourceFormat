using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Ring in place of an icon while something loads. A quarter of the ring stands out, and goes around.</summary>
internal sealed class ItemSpinner : Control
{
    /// <summary>Width of the line, in pixels at 100% scale.</summary>
    private const int LineWidth = 2;

    private EndlessMotion Turn = new(TimeSpan.FromSeconds(0.8));

    /// <summary>Adds a spinner to the current control, in a place with the size of an icon.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="style">Layout options without a size.</param>
    public static void Add(Ui ui, in LayoutStyle style = default, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<ItemSpinner>(Role.Icon, string.Empty, file, line, style with
        {
            Width = Sizing.Fixed(Theme.IconSize),
            Height = Sizing.Fixed(Theme.IconSize),
            Padding = new Edges(Theme.SmallSpacing),
        });

    public override void Animate(Ui ui) => Turn.Update(ui, this);

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        painter.Border(ContentPlace, theme.SpinnerRing, LineWidth, radius: Theme.IconSize / 2);
        painter.Arc(ContentPlace, theme.Accent, LineWidth, start: Turn.Position, length: 0.25f);
    }
}
