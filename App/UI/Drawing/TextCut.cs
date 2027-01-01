namespace ValveResourceFormat.UI.Drawing;

/// <summary>Place of the "..." in a text that is too wide.</summary>
internal enum TextCut
{
    End,

    /// <summary>Keeps both ends, for a path.</summary>
    Middle,

    /// <summary>Keeps only the end, for one of several texts with the same start.</summary>
    Start,
}
