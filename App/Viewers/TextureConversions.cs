using System.Collections.Immutable;
using System.Linq;
using ValveResourceFormat.TextureDecoders;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Flags of <see cref="TextureCodec"/> as the items of a list, without combined ones.</summary>
internal static class TextureConversions
{
    private static readonly TextureCodec[] Flags = [.. Enum.GetValues<TextureCodec>().Where(IsListed)];

    /// <summary>Names of the flags in the order of their values.</summary>
    public static readonly CheckItems Items = new(Flags.Select(static flag => flag.ToString()));

    private static bool IsListed(TextureCodec flag) => BitOperations.IsPow2((int)flag) && flag != TextureCodec.Auto;

    public static ImmutableHashSet<string> GetNames(TextureCodec flags)
        => [.. Flags.Where(flag => flags.HasFlag(flag)).Select(static flag => flag.ToString())];

    public static TextureCodec GetFlags(ImmutableHashSet<string> names)
    {
        var flags = TextureCodec.None;

        foreach (var name in names)
        {
            flags |= Enum.Parse<TextureCodec>(name);
        }

        return flags;
    }
}
