namespace ValveResourceFormat.UI.Controls;

/// <summary>Row of <see cref="CheckRows"/>. A path in a tree joins the names of the groups around and of the item. In a list it is the text.</summary>
public sealed class CheckItem
{
    internal string Path { get; }

    /// <summary>Text of the row, which is the last name in the path.</summary>
    internal string Text { get; }

    /// <summary>Items directly below, in the order of the rows.</summary>
    internal List<CheckItem> Children { get; } = [];

    internal CheckItem(string path, string text)
    {
        Path = path;
        Text = text;
    }
}
