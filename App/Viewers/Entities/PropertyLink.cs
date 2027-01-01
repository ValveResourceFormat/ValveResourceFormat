namespace ValveResourceFormat.App.Viewers;

/// <summary>Target of the value in an <see cref="EntityProperty"/>. An empty value leads nowhere.</summary>
internal enum PropertyLink
{
    None,

    /// <summary>All entities that the text names, or else the file with that path.</summary>
    EntitiesOrFile,

    File,
}
