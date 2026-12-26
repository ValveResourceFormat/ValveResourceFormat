namespace Source2Viewer.UI.Core;

/// <summary>Width or height of an element, at 100% scale. The default is the size of its content, without limits.</summary>
/// <param name="Grows">Whether the element shares the space that its container has left.</param>
/// <param name="Smallest">Size that the element never gets below.</param>
/// <param name="Largest">Size that the element never gets above, or null without a limit.</param>
internal readonly record struct Sizing(bool Grows, int Smallest = 0, int? Largest = null)
{
    public static Sizing Grow { get; } = new(Grows: true);

    public static Sizing Fixed(int size) => new(Grows: false, size, size);
}
