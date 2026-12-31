using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button at one end of a <see cref="TabBarBackground"/> that scrolls the tabs.</summary>
internal sealed class TabArrowButton : PressableControl
{
    // Sizes in pixels at 100% scale
    private const int Size = 20;
    private const int Padding = 6;

    /// <summary>Layout of all buttons in the bar.</summary>
    public static readonly LayoutStyle Style = new()
    {
        Width = Sizing.Fixed(Size),
        Height = Sizing.Fixed(Size),
        Padding = new Edges(Padding),
    };

    private bool PointsRight;

    /// <summary>Whether there are more tabs in the direction of the arrow, from the last layout. An arrow without any is disabled.</summary>
    public bool CanScroll
    {
        get;
        set
        {
            field = value;
            IsEnabled = value;
        }
    }

    protected override ReadOnlySpan<char> HiddenText => Name;

    public override bool TakesFocus => false;

    /// <summary>Adds an arrow button to the bar.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation and the tooltip.</param>
    /// <param name="pointsRight">Whether the arrow points to the right.</param>
    /// <param name="isKept">Whether the button also shows while all tabs fit.</param>
    public static TabArrowButton Add(Ui ui, string name, bool pointsRight, bool isKept, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<TabArrowButton>(Role.Button, name, file, line, Style with { ShowsWhenSiblingSlides = !isKept });

        button.PointsRight = pointsRight;
        button.IsEnabled = button.CanScroll;
        return button;
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;
        var color = Look.State == ControlState.Disabled ? theme.DisabledButtonText : theme.Contrast;

        painter.ButtonFrame(Place, Look);
        painter.Triangle(ContentPlace, PointsRight, color);
    }
}
