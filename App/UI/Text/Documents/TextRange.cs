namespace ValveResourceFormat.UI.Text;

/// <summary>Part of a <see cref="TextDocument"/> between two places.</summary>
internal readonly record struct TextRange(TextPlace Start, TextPlace End);
