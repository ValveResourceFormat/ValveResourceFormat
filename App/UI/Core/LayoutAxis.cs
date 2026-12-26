namespace Source2Viewer.UI.Core;

/// <summary>Everything of a <see cref="LayoutElement"/> that it has once for its width and once for its height, in pixels.</summary>
internal struct LayoutAxis
{
    private readonly bool Grows;
    private readonly int LowerLimit;
    private readonly int UpperLimit;

    /// <summary>Space before the content, at the left or top.</summary>
    public int PaddingStart { get; }

    /// <summary>Space around the content, on both sides together.</summary>
    public int Padding { get; }

    /// <summary>Place of the children in space that they don't need.</summary>
    public Alignment Alignment { get; }

    /// <summary>Whether children that are too large are cut and keep their size.</summary>
    public bool Clips { get; }

    /// <summary>Size of the element, which is that of its content until its container was sized.</summary>
    public int Size { get; set; }

    /// <summary>Size that the element never gets below, although its container has less space.</summary>
    public int SmallestSize { get; private set; }

    /// <summary>Size up to which the element grows when its container has space left. Without growing content it is that of the content.</summary>
    public int LargestSize { get; private set; }

    /// <summary>Place of the left or upper edge in the window.</summary>
    public int Position { get; set; }

    /// <summary>Space for the content. Negative when the padding alone is too large.</summary>
    public readonly int InnerSize => Size - Padding;

    public LayoutAxis(Sizing sizing, int paddingStart, int paddingEnd, Alignment alignment, bool clips, Scale scale)
    {
        Grows = sizing.Grows;
        LowerLimit = scale.ToPixels(sizing.Smallest);
        UpperLimit = sizing.Largest is { } largest ? scale.ToPixels(largest) : int.MaxValue;
        PaddingStart = scale.ToPixels(paddingStart);
        Padding = PaddingStart + scale.ToPixels(paddingEnd);
        Alignment = alignment;
        Clips = clips;
    }

    /// <summary>Sets the sizes from those of the content.</summary>
    /// <param name="size">Size that shows all of the content.</param>
    /// <param name="smallestSize">Size that the content never gets below.</param>
    /// <param name="largestSize">Size up to which the content grows. It may be the sum of several sizes without a limit.</param>
    public void SetContent(int size, int smallestSize, long largestSize)
    {
        Size = Limit(size + Padding);

        // Whatever is cut doesn't have to fit
        SmallestSize = Limit(Clips ? Padding : smallestSize + Padding);
        LargestSize = Grows ? UpperLimit : Limit(largestSize + Padding);
    }

    /// <summary>Gives the element this size, which it keeps.</summary>
    public void SetFixed(int size)
    {
        Size = size;
        SmallestSize = size;
        LargestSize = size;
    }

    private readonly int Limit(long size) => (int)Math.Min(Math.Max(size, LowerLimit), UpperLimit);
}
