namespace Source2Viewer.UI.Core;

/// <summary>How the children of an element follow each other.</summary>
internal enum Arrangement
{
    /// <summary>Children follow each other from top to bottom.</summary>
    Column,

    /// <summary>Children follow each other from left to right.</summary>
    Row,

    /// <summary>Children follow each other from left to right, and go on in a next line when the row is full.</summary>
    WrappingRow,

    /// <summary>A column whose rows give their labels the same width, see <see cref="LayoutStyle.IsLabel"/>.</summary>
    Form,
}
