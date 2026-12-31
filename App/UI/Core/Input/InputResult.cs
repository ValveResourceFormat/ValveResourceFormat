namespace ValveResourceFormat.UI.Core;

/// <summary>Result of an input that the <see cref="InputRouter"/> has handled.</summary>
/// <param name="Control">Control that may have a result for the next build, or null.</param>
/// <param name="IsRepeated">Whether the control only returns a change, and the input has to be handled again after the build.</param>
internal readonly record struct InputResult(Control? Control, bool IsRepeated = false);
