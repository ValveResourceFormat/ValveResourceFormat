namespace ValveResourceFormat.Renderer;

/// <summary>The interaction tags of a shape, with a bit for each tag.</summary>
internal readonly record struct InteractMask(ulong As, ulong Exclude)
{
    // As many as CS2 has interaction layers. Tags past the last bit share it
    private const int MaxTags = 64;
    private const ulong Untagged = 1;

    private static readonly Dictionary<string, int> TagBits = [];

    public InteractMask(string[] interactAs, string[] interactExclude)
        : this(GetBits(interactAs), GetBits(interactExclude))
    {
    }

    public bool IsUntagged => As == 0 || (As & Untagged) != 0;

    public static ulong GetBits(string[] tags)
    {
        var bits = 0ul;

        lock (TagBits)
        {
            foreach (var tag in tags)
            {
                // Older assets tag plain solid geometry CONTENTS_SOLID, which counts as untagged
                if (tag == "CONTENTS_SOLID")
                {
                    bits |= Untagged;
                    continue;
                }

                if (!TagBits.TryGetValue(tag, out var bit))
                {
                    bit = Math.Min(TagBits.Count + 1, MaxTags - 1);
                    TagBits.Add(tag, bit);
                }

                bits |= 1ul << bit;
            }
        }

        return bits;
    }
}
