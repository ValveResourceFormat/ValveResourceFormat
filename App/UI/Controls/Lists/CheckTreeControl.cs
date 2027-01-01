using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Group with a tree of check boxes.</summary>
public static class CheckTreeControl
{
    /// <summary>
    /// Shows a tree in a <see cref="GroupControl.Group"/>, as high as its rows. Without rows, the group doesn't show. Inside of another group, only the name stands above.
    /// Each row is on or off, also one with others below. The view applies a change with <see cref="CheckItems.Check"/>, which also changes all items below.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name above the rows.</param>
    /// <param name="rows">Rows of the tree, which the view keeps.</param>
    /// <param name="checkedPaths">Paths of the checked items.</param>
    /// <returns>Path and new state of the item that the user has changed, or null.</returns>
    public static (string Path, bool IsChecked)? CheckTree(this Ui ui, string name, CheckRows rows, ImmutableHashSet<string> checkedPaths, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => CheckRowsControl.Add(ui, Role.Tree, name, rows, checkedPaths, largestRowCount: null, file, line);

    /// <summary>Shows a tree in a <see cref="GroupControl.Group"/>, as high as its rows. Without rows, the group doesn't show. Inside of another group, only the name stands above.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name above the rows.</param>
    /// <param name="rows">Rows of the tree, which the view keeps.</param>
    /// <param name="checkedPaths">Paths of the checked items, replaced as a whole after each change by the user.</param>
    public static void CheckTree(this Ui ui, string name, CheckRows rows, IValue<ImmutableHashSet<string>> checkedPaths, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => CheckRowsControl.Add(ui, Role.Tree, name, rows, checkedPaths, largestRowCount: null, file, line);
}
