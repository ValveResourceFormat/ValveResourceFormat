using System.Runtime.CompilerServices;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Appends the text of an item in one column. Must not allocate, because each frame calls this for the visible rows.</summary>
public delegate void AppendCell<in T>(T item, ref DefaultInterpolatedStringHandler text);
