namespace ValveResourceFormat.App.Main;

/// <summary>State of the content of a <see cref="Tab"/>.</summary>
internal enum TabState
{
    /// <summary>The content is still loading, or nobody has asked for it yet.</summary>
    Loading,

    Ready,

    /// <summary>The tab shows <see cref="Tab.Error"/> in place of the content.</summary>
    Failed,
}
