namespace ValveResourceFormat.App.Viewers;

/// <summary>Camera entities of a map for a dropdown, whose first item stands for no camera.</summary>
/// <param name="names">Names of the cameras, which can repeat.</param>
/// <param name="transforms">Transform of each camera.</param>
internal sealed class MapCameraList(IReadOnlyList<string> names, IReadOnlyList<Matrix4x4> transforms)
{
    private readonly Matrix4x4[] Transforms = [.. transforms];

    /// <summary>Texts of the dropdown.</summary>
    public IReadOnlyList<string> Items { get; } = ["Set view to camera…", .. names];

    public bool IsEmpty => Transforms.Length == 0;

    /// <summary>Gets the transform of a camera.</summary>
    /// <param name="index">Index in <see cref="Items"/>, from 1.</param>
    public Matrix4x4 GetTransform(int index) => Transforms[index - 1];
}
