using System.Globalization;
using System.Runtime.CompilerServices;

namespace ValveResourceFormat.App.Files;

internal static class HumanReadableByteSizeFormatter
{
    /// <inheritdoc cref="Append"/>
    public static string Format(long value)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        Append(value, ref text);
        return text.ToStringAndClear();
    }

    /// <summary>Writes a size with at most two decimals, such as "1.21 KiB".</summary>
    /// <param name="value">Size in bytes.</param>
    /// <param name="text">Text that the size is appended to, with the invariant culture.</param>
    // https://stackoverflow.com/a/11124118
    public static void Append(long value, ref DefaultInterpolatedStringHandler text)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);

        string suffix;
        double readable;

        switch (value)
        {
            case >= 0x1000000000000000:
                suffix = " EiB";
                readable = value >> 50;
                break;
            case >= 0x4000000000000:
                suffix = " PiB";
                readable = value >> 40;
                break;
            case >= 0x10000000000:
                suffix = " TiB";
                readable = value >> 30;
                break;
            case >= 0x40000000:
                suffix = " GiB";
                readable = value >> 20;
                break;
            case >= 0x100000:
                suffix = " MiB";
                readable = value >> 10;
                break;
            case >= 0x400:
                suffix = " KiB";
                readable = value;
                break;
            default:
                text.AppendFormatted(value);
                text.AppendLiteral(" B");
                return;
        }

        text.AppendFormatted(readable / 1024, "0.##");
        text.AppendLiteral(suffix);
    }
}
