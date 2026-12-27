namespace ValveResourceFormat.UI.Core;

/// <summary>Sizes and position of a <see cref="LayoutElement"/> on the horizontal or vertical axis, in pixels.</summary>
internal struct LayoutAxis
{
    private readonly bool Grows;
    private readonly bool FitsContent;
    private readonly int LowerLimit;
    private readonly int UpperLimit;

    /// <summary>Padding at the left or top.</summary>
    public int PaddingStart { get; }

    /// <summary>Sum of the padding on both sides.</summary>
    public int Padding { get; private set; }

    public Alignment Alignment { get; }

    /// <summary>Whether children that are too large are clipped, and don't count for <see cref="SmallestSize"/>.</summary>
    public bool Clips { get; }

    /// <summary>Whether the children don't change <see cref="Size"/>, and shrink before being clipped.</summary>
    public bool IgnoresContent { get; }

    /// <summary>Size of the element. Equals the content size until the container was sized.</summary>
    public int Size { get; set; }

    /// <summary>Size that the element never shrinks below, even when the container is too small.</summary>
    public int SmallestSize { get; private set; }

    /// <summary>Size up to which the element grows. Equals the content size when nothing inside can grow.</summary>
    public int LargestSize { get; private set; }

    /// <summary>Left or top edge in the window.</summary>
    public int Position { get; set; }

    /// <summary>Space for the content, negative when the padding alone is too large.</summary>
    public readonly int InnerSize => Size - Padding;

    public LayoutAxis(Sizing sizing, int paddingStart, int paddingEnd, Alignment alignment, bool clips, bool ignoresContent, Scale scale)
    {
        Grows = sizing.Grows;
        FitsContent = sizing.FitsContent;
        LowerLimit = scale.ToPixels(sizing.Smallest);
        UpperLimit = sizing.Largest is { } largest ? scale.ToPixels(largest) : int.MaxValue;
        PaddingStart = scale.ToPixels(paddingStart);
        Padding = PaddingStart + scale.ToPixels(paddingEnd);
        Alignment = alignment;
        Clips = clips || ignoresContent;
        IgnoresContent = ignoresContent;
    }

    /// <summary>Sets the sizes from the content sizes, and adds the padding.</summary>
    /// <param name="size">Size that shows all of the content.</param>
    /// <param name="smallestSize">Size that the content never shrinks below.</param>
    /// <param name="largestSize">Size up to which the content grows. A sum of several unlimited sizes can exceed <see cref="int.MaxValue"/>.</param>
    public void SetContent(int size, int smallestSize, long largestSize)
    {
        var wantedSize = IgnoresContent ? 0 : size;
        Size = Limit(wantedSize + Padding);

        // Clipped content doesn't have to fit
        var smallestContent = Clips ? 0 : smallestSize;
        SmallestSize = Limit(smallestContent + Padding);
        LargestSize = Grows ? UpperLimit : Limit(largestSize + Padding);

        if (FitsContent)
        {
            LargestSize = Size;
        }
    }

    /// <summary>Replaces the size from the content. The element never grows, but still shrinks to <see cref="SmallestSize"/>.</summary>
    public void SetWanted(int size)
    {
        Size = Math.Max(size, SmallestSize);
        LargestSize = Size;
    }

    /// <summary>Adds padding at the right or bottom. Call before <see cref="SetContent"/>.</summary>
    public void AddPadding(int size) => Padding += size;

    /// <summary>Sets a size that neither grows nor shrinks.</summary>
    public void SetFixed(int size)
    {
        Size = size;
        SmallestSize = size;
        LargestSize = size;
    }

    private readonly int Limit(long size) => (int)Math.Min(Math.Max(size, LowerLimit), UpperLimit);
}
