namespace ValveResourceFormat.UI.Controls;

/// <summary>Line of a <see cref="LineListControl"/>.</summary>
/// <param name="Text">Text at the left, which is cut when the line is too narrow. A path is cut in the middle.</param>
/// <param name="EndText">Text at the right end, which always shows in full and stands out less. Empty for none.</param>
/// <param name="IsSoft">Whether <paramref name="Text"/> stands out less too.</param>
public sealed record ListLine(string Text, string EndText = "", bool IsSoft = false);
