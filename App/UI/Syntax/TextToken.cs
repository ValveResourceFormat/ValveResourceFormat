namespace ValveResourceFormat.UI.Syntax;

/// <summary>Part of a text with one meaning.</summary>
/// <param name="Start">Index of the first character in the text.</param>
/// <param name="End">Index behind the last character.</param>
/// <param name="Kind">Meaning of the characters.</param>
public readonly record struct TextToken(int Start, int End, TokenKind Kind);
