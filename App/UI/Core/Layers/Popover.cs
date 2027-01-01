using System.Drawing;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Controls in a frame beside the button that has opened them, until Escape or a press outside. Opens at once, without a job.</summary>
/// <param name="opener">Button that has opened the popover.</param>
/// <param name="build">Callback that builds the controls.</param>
internal sealed class Popover(Control opener, Action<Ui> build) : Dialog(opener.Name)
{
    public override bool KeepsWindowOpen => false;

    public Control Opener => opener;

    /// <summary>Whether the last build of the content had the button, in a state that the user can press.</summary>
    public bool HasOpener(Ui ui) => ui.IsBuilt(opener) && opener is { IsEnabled: true, IsHidden: false, IsBlocked: false };

    /// <summary>Whether the frame contains a position in pixels of the window.</summary>
    public bool Contains(Point position) => Frame != null && Frame.Place.Contains(position);

    public override void Build(Ui ui) => build(ui);

    private protected override void BuildContent(Ui ui) => Build(ui);

    public override void BuildButtons(Ui ui)
    {
    }

    public override void Cancel() => IsClosed = true;

    /// <summary>Closes the popover, and passes an error to the page of the button.</summary>
    private protected override void Fail(Exception error)
    {
        Cancel();
        opener.Page!.TryHandle(error);
    }

    /// <summary>Lays out the popover below the button, or above where there is more space.</summary>
    /// <inheritdoc/>
    internal override void CalculateLayout(Rectangle area, Scale scale)
    {
        var anchor = Rectangle.Inflate(opener.Place, 0, scale.ToPixels(Theme.SmallSpacing));
        Layout.CalculatePopup(new Size(area.Right, area.Bottom), anchor);
    }
}
