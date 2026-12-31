using System.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Color and font of a token.</summary>
/// <param name="Color">Color of all characters but emoji.</param>
/// <param name="Font">Font for code.</param>
internal readonly record struct TextStyle(Color Color, TextFont Font = TextFont.Code);
