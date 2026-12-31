namespace ValveResourceFormat.UI.Text;

/// <summary>Place between two characters of a <see cref="TextDocument"/>.</summary>
/// <param name="Line">Index of the line.</param>
/// <param name="Column">Index in the line of the character behind the place, or the length of the line.</param>
internal readonly record struct TextPlace(int Line, int Column)
{
    public static bool operator <(TextPlace left, TextPlace right) => (left.Line, left.Column).CompareTo((right.Line, right.Column)) < 0;

    public static bool operator >(TextPlace left, TextPlace right) => right < left;
}
