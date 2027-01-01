using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Active filter or option of a search beside the path.</summary>
/// <param name="Id">Text that stays the same while the value changes.</param>
/// <param name="Text">Text to show.</param>
/// <param name="Remove">Callback that returns the request without the filter.</param>
/// <param name="Icon">Icon in front of the text, or null for none.</param>
internal sealed record SearchChip(string Id, string Text, Func<SearchRequest, SearchRequest> Remove, Icon? Icon = null);
