namespace ValveResourceFormat.UI.Core;

/// <summary>Direction and wrapping of the children in an element.</summary>
internal enum Arrangement
{
    /// <summary>Children from top to bottom.</summary>
    Column,

    /// <summary>Children from left to right.</summary>
    Row,

    /// <summary>Children from left to right, wrapping to the next line when the row is full.</summary>
    WrappingRow,

    /// <summary>Column of rows with labels of the same width, see <see cref="LayoutStyle.IsLabel"/>.</summary>
    Form,

    /// <summary>Children over each other at the same place, with the last one in front.</summary>
    Stack,
}
