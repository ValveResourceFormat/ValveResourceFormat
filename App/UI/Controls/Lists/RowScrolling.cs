namespace ValveResourceFormat.UI.Controls;

/// <summary>Where a table scrolls for new rows of the same content.</summary>
public enum RowScrolling
{
    /// <summary>Stays where it is, such as for rows that arrive one after another.</summary>
    None,

    /// <summary>Scrolls to the focused row while a row is selected.</summary>
    ToFocused,

    /// <summary>Scrolls to the first row, such as for another filter. That row gets the focus when no selected item is left.</summary>
    ToStart,
}
