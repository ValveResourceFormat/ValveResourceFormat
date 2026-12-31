namespace ValveResourceFormat.UI.Syntax;

/// <summary>Place between two tokens from which a <see cref="Lexer"/> can start.</summary>
/// <param name="Position">Index of the next character.</param>
/// <param name="Region">Number of the region around the place, counted from 1 in <see cref="SyntaxLanguage.Regions"/>, or 0 outside.</param>
/// <param name="Context">Value that the language defines, such as whether the place is inside of a tag.</param>
internal readonly record struct LexerCheckpoint(int Position, byte Region, byte Context);
