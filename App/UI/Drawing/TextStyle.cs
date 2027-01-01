using System.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Colors and font of a token.</summary>
/// <param name="Color">Color of all characters but emoji.</param>
/// <param name="Font">Font for code.</param>
/// <param name="Background">Color behind the characters, or null for none.</param>
internal readonly record struct TextStyle(Color Color, TextFont Font = TextFont.Code, Color? Background = null);
