namespace ValveResourceFormat.UI.Controls;

/// <summary>Creates columns whose cells all have the same kind of value.</summary>
public static class TableColumn
{
    /// <summary>Creates a column with whole numbers without separators, which sorts by the number.</summary>
    /// <param name="title">Text of the header.</param>
    /// <param name="getNumber">Function that reads the number of an item. Called on any thread.</param>
    /// <param name="digits">Number of digits that fit into the column, unless the header is wider.</param>
    public static TableColumn<T> CreateNumber<T>(string title, Func<T, long> getNumber, int digits) => new(title, (item, ref text) => text.AppendFormatted(getNumber(item)))
    {
        UsualText = new string('0', digits),
        Comparison = (first, second) => getNumber(first).CompareTo(getNumber(second)),
    };
}
