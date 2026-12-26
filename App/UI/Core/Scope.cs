namespace ValveResourceFormat.UI.Core;

/// <summary>Open container, item or page, which is closed by disposing. Always write <c>using (ui.Row())</c> with braces.</summary>
public readonly ref struct Scope
{
    private readonly Ui Ui;
    private readonly int Depth;

    /// <param name="ui">Builder that opened the scope.</param>
    /// <param name="depth">Number of open scopes, including the new one.</param>
    internal Scope(Ui ui, int depth)
    {
        Ui = ui;
        Depth = depth;
    }

    public void Dispose() => Ui.Close(Depth);
}
