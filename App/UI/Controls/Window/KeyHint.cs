using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Keys or mouse action with what they do, for <c>ui.KeyHints</c>.</summary>
/// <param name="Keys">Text of the keys for automation, such as "Ctrl+F".</param>
/// <param name="Description">Text behind the pictures.</param>
/// <param name="Pictures">Pictures of the keys, from left to right. Each one only once.</param>
public sealed record KeyHint(string Keys, string Description, params Icon[] Pictures);
