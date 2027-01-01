using System.Drawing;
using System.Text;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.CompiledShader;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Parameter of a material, with a row in the sidebar.</summary>
/// <param name="Name">Name that the row shows.</param>
/// <param name="IsEnabled">Whether the shader of the renderer has the parameter. Else a change would show nothing.</param>
internal abstract record MaterialParameter(string Name, bool IsEnabled)
{
    /// <summary>Number with a slider.</summary>
    /// <param name="Min">Number at the left end of the slider.</param>
    /// <param name="Max">Number at the right end of the slider.</param>
    public sealed record Number(string Name, bool IsEnabled, ViewerValue<float> Value, float Min, float Max) : MaterialParameter(Name, IsEnabled);

    /// <summary>Whole number with a field.</summary>
    /// <param name="Min">Lowest number that the user can set.</param>
    /// <param name="Max">Highest number that the user can set.</param>
    public sealed record Integer(string Name, bool IsEnabled, ViewerValue<int> Value, int Min, int Max) : MaterialParameter(Name, IsEnabled);

    /// <summary>Whole number that is 0 or 1.</summary>
    public sealed record Flag(string Name, bool IsEnabled, ViewerValue<bool> Value) : MaterialParameter(Name, IsEnabled);

    /// <summary>Vector with a field for each component.</summary>
    /// <param name="Count">Number of components that show, from 1 to 4.</param>
    public sealed record Vector(string Name, bool IsEnabled, ViewerValue<Vector4> Value, int Count) : MaterialParameter(Name, IsEnabled);

    /// <summary>Vector with a color in the first three components.</summary>
    public sealed record Tint(string Name, bool IsEnabled, ViewerValue<Vector4> Value) : MaterialParameter(Name, IsEnabled);

    /// <summary>Gets the name for the sidebar, without the prefix and with spaces between the words.</summary>
    /// <param name="name">Name in the shader.</param>
    public static string GetDisplayName(string name)
    {
        if (name.StartsWith("F_", StringComparison.Ordinal))
        {
            return name[2..].Replace('_', ' ');
        }

        name = VfxVariableDescription.GetNameWithoutTypePrefix(name) ?? name;
        var words = new StringBuilder(name.Length);

        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1]))
            {
                words.Append(' ');
            }

            var letter = name[i] == '_' ? ' ' : name[i];
            words.Append(letter);
        }

        return words.ToString().Trim();
    }

    /// <summary>Gets the range of a slider. Limits that no slider can use give 0 to 1.</summary>
    /// <param name="min">Lowest number in the shader files.</param>
    /// <param name="max">Highest number in the shader files.</param>
    public static (float Min, float Max) GetSliderRange(float min, float max)
    {
        var hasNoLimits = min == -VfxVariableDescription.FloatInf && max == VfxVariableDescription.FloatInf;
        var isUsable = min < max && float.IsFinite(max - min);
        return hasNoLimits || !isUsable ? (0f, 1f) : (min, max);
    }

    /// <summary>Gets the opaque color of the first three components, each cut off and limited to 0 to 255.</summary>
    public static Color ToColor(Vector4 value)
    {
        var channels = Vector4.Clamp(value * byte.MaxValue, Vector4.Zero, new Vector4(byte.MaxValue));
        return Color.FromArgb((int)channels.X, (int)channels.Y, (int)channels.Z);
    }

    /// <summary>Gets a color as numbers from 0 to 1, without the alpha.</summary>
    public static Vector3 ToVector(Color color) => new Vector3(color.R, color.G, color.B) / byte.MaxValue;
}
