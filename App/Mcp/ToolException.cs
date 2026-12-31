#if DEBUG
namespace ValveResourceFormat.App.Mcp;

/// <summary>A failure worded for the caller.</summary>
#pragma warning disable CA1032 // Implement standard exception constructors
internal sealed class ToolException(string message) : Exception(message)
#pragma warning restore CA1032 // Implement standard exception constructors
{
    /// <summary>Formats the types and messages of an exception and all inner ones.</summary>
    public static string Describe(Exception exception)
    {
        var description = $"{exception.GetType().Name}: {exception.Message}";

        if (exception.InnerException == null)
        {
            return description;
        }

        return $"{description} ---> {Describe(exception.InnerException)}";
    }
}
#endif
