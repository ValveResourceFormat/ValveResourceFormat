#if DEBUG
namespace ValveResourceFormat.App.Mcp;

/// <summary>A failure worded for the caller.</summary>
#pragma warning disable CA1032 // Implement standard exception constructors
internal sealed class ToolException(string message) : Exception(message);
#pragma warning restore CA1032 // Implement standard exception constructors
#endif
