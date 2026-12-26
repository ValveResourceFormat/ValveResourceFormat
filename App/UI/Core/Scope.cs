namespace Source2Viewer.UI.Core;

/// <summary>A part of a screen that is open until it is disposed, such as a row. Always write <c>using (ui.Row())</c> with braces.</summary>
public readonly ref struct Scope
{
    private readonly Ui Ui;
    private readonly int Depth;

    /// <param name="ui">The builder that opened the scope.</param>
    /// <param name="depth">How many scopes are open, this one included.</param>
    internal Scope(Ui ui, int depth)
    {
        Ui = ui;
        Depth = depth;
    }

    public void Dispose() => Ui.Close(Depth);
}
