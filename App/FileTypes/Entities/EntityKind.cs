namespace ValveResourceFormat.App.FileTypes;

/// <summary>Entities that a list includes.</summary>
internal enum EntityKind
{
    Everything,

    /// <summary>Entities with the property "model", also an empty one.</summary>
    Mesh,

    /// <summary>All entities without the property "model".</summary>
    Point,
}
