namespace ValveResourceFormat.App.Viewers;

/// <summary>How a flat picture shows a cube map. The values are those of the shader, and the names are items of a dropdown.</summary>
internal enum CubemapProjection
{
    /// <summary>A single face.</summary>
    None,

    /// <summary>A panorama, four faces wide and two high.</summary>
    Equirectangular,

    /// <summary>All faces unfolded as a cross, four faces wide and three high.</summary>
    Cubic,
}
