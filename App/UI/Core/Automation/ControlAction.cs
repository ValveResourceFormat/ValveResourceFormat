namespace ValveResourceFormat.UI.Core;

/// <summary>Action of <see cref="UiWindow.Act"/>, for automation and screen readers.</summary>
public enum ControlAction
{
    /// <summary>Clicks a button, also the one in a row of a table, or the title of a group.</summary>
    Press,

    /// <summary>Changes the value, or checks or unchecks a row with a check box.</summary>
    Set,

    /// <summary>Raises a number by a step.</summary>
    Increment,

    /// <summary>Lowers a number by a step.</summary>
    Decrement,

    /// <summary>Submits the text of a field, like Enter.</summary>
    Submit,

    /// <summary>Selects a tab, a row of a list or dropdown, or a line of a text.</summary>
    Select,

    /// <summary>Adds a row of a table to the selection, or removes the row, as a click with Ctrl.</summary>
    Toggle,

    /// <summary>Copies the selection of a text, or the line of the caret.</summary>
    Copy,

    /// <summary>Selects a row and does the same as a double click.</summary>
    Open,

    /// <summary>Opens a group, or shows the rows below a row of a tree.</summary>
    Expand,

    /// <summary>Folds a group, or hides the rows below a row of a tree.</summary>
    Collapse,

    /// <summary>Closes a tab.</summary>
    Close,

    /// <summary>Opens the context menu of a tab, or of a row.</summary>
    Menu,

    /// <summary>Moves the keyboard focus to the control.</summary>
    Focus,

    /// <summary>Scrolls all areas around the control until the control shows, or a list until a row shows.</summary>
    ScrollIntoView,

    /// <summary>Scrolls an area up by a line.</summary>
    LineUp,

    /// <summary>Scrolls an area down by a line.</summary>
    LineDown,

    /// <summary>Scrolls an area up by its height.</summary>
    PageUp,

    /// <summary>Scrolls an area down by its height.</summary>
    PageDown,
}
