using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button with a plus behind the last tab of a <see cref="TabBarBackground"/>. At the end of the bar when the tabs don't fit.</summary>
internal sealed class TabPlusButton : PressableControl
{
    private TabBarBackground Bar => (TabBarBackground)Parent!;

    protected override ReadOnlySpan<char> HiddenText => Name;

    // Closing the last tab moves the button to the left
    public override bool MovesUnderPointer => true;

    /// <summary>Place that moves together with the tabs in a transition.</summary>
    public override Rectangle PicturePlace => Place with { X = Bar.Strip!.Pictures.ButtonLeft };

    /// <summary>Adds the button to the bar, behind the tabs and arrow buttons.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation and the tooltip.</param>
    public static TabPlusButton Add(Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<TabPlusButton>(Role.Button, name, file, line, TabArrowButton.Style);

    public override void Draw(Painter painter)
    {
        var color = Theme.Current.Contrast;

        // An even width lies in the middle of the button
        var lineWidth = painter.LineWidth * 2;
        var edge = (ContentPlace.Width - lineWidth) / 2;

        painter.ButtonFrame(Place, Look);
        painter.Box(ContentPlace with { Y = ContentPlace.Y + edge, Height = lineWidth }, color);
        painter.Box(ContentPlace with { X = ContentPlace.X + edge, Width = lineWidth }, color);
    }
}
