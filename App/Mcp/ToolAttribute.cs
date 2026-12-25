#if DEBUG
namespace Source2Viewer.Mcp;

/// <summary>
/// Marks a method as a tool named after it in snake_case. Its parameters are the arguments: each needs a
/// <see cref="System.ComponentModel.DescriptionAttribute"/>, a
/// <see cref="System.ComponentModel.DataAnnotations.RangeAttribute"/> bounds it, and a default makes it optional.
/// A method returning a task, or a concurrent one, runs on the thread pool. The rest run on the UI thread.
/// The return value is serialized as the JSON reply.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ToolAttribute(string description) : Attribute
{
    public string Description => description;

    /// <summary>The tool answers while another call runs, instead of waiting for it.</summary>
    public bool Concurrent { get; init; }
}
#endif
