namespace ValveResourceFormat.UI.Core;

/// <summary>Open container, item or page, which is closed by disposing. Always write <c>using (ui.Row())</c> with braces.</summary>
public readonly ref struct Scope
{
    private readonly Ui Ui;
    private readonly int Depth;

    /// <summary>Number of scopes that disposing closes.</summary>
    private readonly int Count;

    /// <param name="ui">Builder that opened the scope.</param>
    /// <param name="depth">Number of open scopes, including the new one.</param>
    /// <param name="count">Number of scopes to close, which were opened directly one after another.</param>
    internal Scope(Ui ui, int depth, int count = 1)
    {
        Ui = ui;
        Depth = depth;
        Count = count;
    }

    /// <summary>Gets a scope that also closes the ones opened directly before.</summary>
    /// <param name="count">Number of the scopes before.</param>
    internal Scope WithOuter(int count) => new(Ui, Depth, Count + count);

    public void Dispose()
    {
        for (var i = 0; i < Count; i++)
        {
            Ui.Close(Depth - i);
        }
    }
}
