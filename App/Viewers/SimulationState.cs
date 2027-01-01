namespace ValveResourceFormat.App.Viewers;

/// <summary>State of the entities of a map.</summary>
internal enum SimulationState
{
    /// <summary>The entities rest as the map loaded them.</summary>
    Stopped,

    /// <summary>The logic of the entities runs.</summary>
    Playing,

    /// <summary>The logic is held where it was.</summary>
    Paused,
}
