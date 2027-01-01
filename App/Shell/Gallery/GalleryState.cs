#if DEBUG
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>State in which a <see cref="GalleryPage"/> shows a control, beside the other states.</summary>
/// <param name="name">Name of the state.</param>
/// <param name="look">Look that the control always has, or null for the one that follows the input.</param>
/// <param name="isDisabled">Whether the control is disabled.</param>
internal sealed class GalleryState(string name, ControlLook? look = null, bool isDisabled = false)
{
    /// <summary>Largest width of a control that grows, in pixels at 100% scale. All states then fit into a wide window beside each other.</summary>
    public const int Width = 150;

    /// <summary>Largest width of a control that is too narrow for the content, in pixels at 100% scale.</summary>
    public const int NarrowWidth = 50;

    public static readonly GalleryState Normal = new("Normal");
    public static readonly GalleryState Focused = new("Focused", new(ControlState.Normal, HasFocusRing: true));
    private static readonly GalleryState Hovered = new("Hovered", new(ControlState.Hovered));
    private static readonly GalleryState Pressed = new("Pressed", new(ControlState.Pressed));
    private static readonly GalleryState Disabled = new("Disabled", isDisabled: true);

    /// <summary>States that don't follow the input, in the order of each page.</summary>
    public static readonly GalleryState[] Fixed = [Hovered, Pressed, Focused, Disabled];

    /// <summary>The usual state, and then the <see cref="Fixed"/> ones.</summary>
    public static readonly GalleryState[] All = [Normal, .. Fixed];

    /// <summary>States of a control that is never disabled.</summary>
    public static readonly GalleryState[] Enabled = [Normal, Hovered, Pressed, Focused];

    /// <summary>States of a control that looks the same under the pointer and while pressed, such as a slider.</summary>
    public static readonly GalleryState[] WithoutPointer = [Normal, Focused, Disabled];

    public string Name => name;

    /// <summary>Opens a scope whose first control shows the state.</summary>
    public GalleryStateScope Open(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var item = ui.Item(this, file, line);
        var disabled = Disable(ui);
        ApplyTo(ui);
        return new GalleryStateScope(item, default, disabled);
    }

    /// <summary>Opens a column below the name of the state, whose first control shows the state. For a control without a text.</summary>
    public GalleryStateScope OpenNamed(Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var item = ui.Item(this, file, line);
        ui.NextMaxWidth(Width);
        var column = ui.Column(name, file: file, line: line);
        var disabled = Disable(ui);
        ApplyTo(ui);
        return new GalleryStateScope(item, column, disabled);
    }

    /// <summary>Makes the next control show the state too, inside of an open scope.</summary>
    public void ApplyTo(Ui ui)
    {
        if (look != null)
        {
            ui.NextLooks(look.Value);
        }
    }

    private Scope Disable(Ui ui) => ui.Disable(isDisabled, "Tooltip that says why");
}
#endif
