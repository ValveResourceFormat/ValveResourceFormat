using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Group with a list of check boxes.</summary>
public static class CheckListControl
{
    /// <summary>Shows a list in a <see cref="GroupControl.Group"/>, as high as its rows up to a limit. Without rows, the group doesn't show. Inside of another group, only the name stands above.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name above the rows.</param>
    /// <param name="rows">Rows of the list, which the view keeps.</param>
    /// <param name="checkedTexts">Texts of the checked rows, replaced as a whole after each change by the user.</param>
    /// <param name="largestRowCount">Number of rows above which the list scrolls.</param>
    public static void CheckList(this Ui ui, string name, CheckRows rows, IValue<ImmutableHashSet<string>> checkedTexts, int largestRowCount = 7, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => CheckRowsControl.Add(ui, Role.ListBox, name, rows, checkedTexts, largestRowCount, file, line);
}
