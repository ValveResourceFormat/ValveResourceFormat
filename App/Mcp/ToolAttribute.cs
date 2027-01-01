#if DEBUG
namespace ValveResourceFormat.App.Mcp;

/// <summary>Marks a method as a tool, named like the method in snake_case.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>Each parameter is an argument and needs a <see cref="System.ComponentModel.DescriptionAttribute"/>.</item>
/// <item>A <see cref="System.ComponentModel.DataAnnotations.RangeAttribute"/> limits the value of an argument.</item>
/// <item>A default value makes an argument optional. So does a type such as <c>int?</c>, also before required arguments.</item>
/// <item>A concurrent method, or one returning a task, runs on the thread pool. Any other runs on the UI thread.</item>
/// <item>The return value is serialized as the JSON reply.</item>
/// </list>
/// </remarks>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ToolAttribute(string description) : Attribute
{
    public string Description => description;

    /// <summary>Type of viewer that the tool needs, for the list of get_info. Null for a tool that takes any tab or none.</summary>
    public Type? Viewer { get; init; }

    /// <summary>Whether the tool runs beside other calls instead of waiting for them.</summary>
    public bool Concurrent { get; init; }
}
#endif
