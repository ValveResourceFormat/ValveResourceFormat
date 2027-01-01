using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Texts as the rows of a list.</summary>
/// <param name="texts">Text of each row.</param>
/// <param name="emptyText">Text that shows when there are no rows, or null for none.</param>
/// <param name="getIcon">Function that gets the icon of the row with a text, or null for rows without icons.</param>
public sealed class TextRows(IReadOnlyList<string> texts, string? emptyText = null, Func<string, Icon>? getIcon = null) : ListRows
{
    internal IReadOnlyList<string> Items { get; private set; } = texts;

    /// <summary>Indices of the rows that are headers, or null for none.</summary>
    internal IReadOnlySet<int>? Headers { get; private set; }

    /// <summary>Text of the selected row, or null for none. A text that no row has selects none.</summary>
    public string? SelectedText
    {
        get => Selected < 0 ? null : Items[Selected];
        set => SelectRow(FindText(value));
    }

    internal override int Count => Items.Count;

    public override string? EmptyText => emptyText;

    internal override Icon? GetIcon(int row) => getIcon?.Invoke(Items[row]);

    /// <summary>Replaces the rows, and keeps the selected text selected and in view. Does nothing for the same list, so it can be called in each build.</summary>
    /// <param name="texts">Text of each row. Another list after each change.</param>
    /// <param name="headers">Indices of the rows that are headers of the rows below and can't be selected, or null for none.</param>
    public void Set(IReadOnlyList<string> texts, IReadOnlySet<int>? headers = null)
    {
        if (Items == texts)
        {
            return;
        }

        var selected = SelectedText;
        Items = texts;
        Headers = headers;
        SelectedText = selected;
        ForgetShownRows();
        ShowFocusedRow();
    }

    /// <summary>Finds the first row to select by the whole text, or returns -1.</summary>
    internal int FindText(string? text, StringComparison comparison = StringComparison.Ordinal)
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (CanSelect(i) && Items[i].Equals(text, comparison))
            {
                return i;
            }
        }

        return -1;
    }

    internal override bool CanSelect(int row) => Headers?.Contains(row) != true;

    internal override void AppendText(int row, int column, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(Items[row]);
}
