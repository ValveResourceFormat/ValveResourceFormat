namespace ValveResourceFormat.UI.Syntax;

/// <summary>Block of lines that can fold, so that only the first line shows.</summary>
/// <param name="Start">Index of the first line.</param>
/// <param name="End">Index of the last line, which is behind the first one.</param>
internal readonly record struct TextFold(int Start, int End)
{
    public bool Contains(int line) => line >= Start && line <= End;
}
