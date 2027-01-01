using ValveResourceFormat.App.Drawing;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Body group of a model that the user can switch between several choices.</summary>
/// <param name="Title">Name of the group with a colon.</param>
/// <param name="Choices">Names of the choices.</param>
/// <param name="Chosen">Index of the drawn choice, or -1 when none is drawn.</param>
internal sealed record ModelBodyGroup(string Title, IReadOnlyList<string> Choices, ViewerValue<int> Chosen);
