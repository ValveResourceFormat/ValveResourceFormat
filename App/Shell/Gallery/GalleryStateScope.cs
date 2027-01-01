#if DEBUG
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Open scopes of a <see cref="GalleryState"/>. Always write <c>using (state.Open(ui))</c> with braces.</summary>
internal readonly ref struct GalleryStateScope
{
    private readonly Scope Item;
    private readonly Scope Column;
    private readonly Scope Disabled;

    /// <param name="item">Outer scope.</param>
    /// <param name="column">Scope with the name of the state, or the default value for none.</param>
    /// <param name="disabled">Inner scope.</param>
    public GalleryStateScope(Scope item, Scope column, Scope disabled)
    {
        Item = item;
        Column = column;
        Disabled = disabled;
    }

    public void Dispose()
    {
        Disabled.Dispose();
        Column.Dispose();
        Item.Dispose();
    }
}
#endif
