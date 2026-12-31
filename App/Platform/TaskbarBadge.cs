using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Platform;

/// <summary>Small icon over the icon of the app in the taskbar.</summary>
/// <param name="Icon">Icon to show.</param>
/// <param name="Description">Text for screen readers, or null for none.</param>
internal readonly record struct TaskbarBadge(Icon Icon, string? Description);
