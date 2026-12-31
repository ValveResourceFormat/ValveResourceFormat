namespace ValveResourceFormat.UI.Text;

/// <summary>Place inside of a long line from which a <see cref="LineReader"/> can start.</summary>
/// <param name="Start">Index of a character in the text of the <see cref="TextBlock"/>.</param>
/// <param name="Cell">Cell of the character in the line.</param>
internal readonly record struct LinePart(int Start, long Cell);
