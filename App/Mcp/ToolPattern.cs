#if DEBUG
using System.Text.RegularExpressions;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Regular expressions in the arguments of the tools. They ignore case.</summary>
internal static class ToolPattern
{
    /// <summary>Compiles a regular expression, or returns null without a pattern.</summary>
    /// <param name="pattern">Pattern that the caller gave, or null.</param>
    /// <param name="argument">Name of the tool argument, for the error message.</param>
    public static Regex? Create(string? pattern, string argument)
    {
        if (pattern == null)
        {
            return null;
        }

        try
        {
            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (RegexParseException e)
        {
            throw new ArgumentException($"'{argument}' is a regular expression, not a wildcard. {e.Message}");
        }
    }

    /// <summary>Whether a text matches, where a missing text counts as empty. Without a pattern, every text matches.</summary>
    public static bool Matches(Regex? pattern, string? text) => pattern == null || pattern.IsMatch(text ?? string.Empty);
}
#endif
