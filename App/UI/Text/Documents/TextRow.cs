namespace ValveResourceFormat.UI.Text;

/// <summary>Row on the screen, with a line of a <see cref="TextDocument"/> or a part of a line that wraps.</summary>
/// <param name="Line">Index of the line.</param>
/// <param name="Start">Index in the line of the first character.</param>
/// <param name="End">Index behind the last character.</param>
/// <param name="FirstCell">Cell of the first character in the line.</param>
/// <param name="Indentation">Number of free cells before the first character, in a row that goes on with a line.</param>
internal readonly record struct TextRow(int Line, int Start, int End, long FirstCell = 0, int Indentation = 0)
{
    /// <summary>Gets the place on the screen of a cell of the line, counted from the left end of the row.</summary>
    public long ToScreen(long cell) => cell - FirstCell + Indentation;

    /// <summary>Gets the place in the line of a place on the screen. Both are in cells.</summary>
    public double ToLine(double cell) => cell + FirstCell - Indentation;
}
