namespace ValveResourceFormat.UI.Core;

/// <summary>Width or height of an element, at 100% scale. The default is the size of the content, without limits.</summary>
/// <param name="Grows">Whether the element grows into the free space of the container.</param>
/// <param name="Smallest">Lower limit of the size.</param>
/// <param name="Largest">Upper limit of the size, or null for none.</param>
/// <param name="FitsContent">Whether the element stays as small as the content, also when something inside can grow.</param>
/// <param name="Share">Part of the container that the element takes, from 0 to 1, or null. Only for the width in an <see cref="Arrangement.Row"/> and the height in an <see cref="Arrangement.Column"/>.</param>
internal readonly record struct Sizing(bool Grows, int Smallest = 0, int? Largest = null, bool FitsContent = false, double? Share = null)
{
    public static Sizing Grow { get; } = new(Grows: true);

    public static Sizing Fixed(int size) => new(Grows: false, size, size);
}
