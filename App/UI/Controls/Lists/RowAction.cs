namespace ValveResourceFormat.UI.Controls;

/// <summary>Action of the user on a row of a list.</summary>
public enum RowAction
{
    None,

    /// <summary>
    /// Clicked the row, also the selected one, or stopped on the row with a key. A held key reports only the last row.
    /// Also for any other change of the selected rows in a table, such as adding or removing one.
    /// </summary>
    Selected,

    /// <summary>Closed a row of a tree around the selected one, which has selected the closed row.</summary>
    Folded,

    /// <summary>Double-clicked a row without children, or pressed Enter.</summary>
    Opened,
}
