using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Field for a color as six hexadecimal digits.</summary>
public static class HexColorFieldControl
{
    private sealed class State : TextField
    {
        /// <summary>Color that <see cref="Digits"/> shows.</summary>
        private Color ShownColor;

        /// <summary>Digits of <see cref="ShownColor"/>. The text differs only while the user types.</summary>
        private string Digits = string.Empty;

        /// <summary>Changes the color to the typed one. Any other text changes nothing.</summary>
        /// <returns>Whether the color has changed.</returns>
        public bool Update(Ui ui, ref Color color)
        {
            if (IsChanged && TryParse(Text, out var typed) && typed != color)
            {
                color = typed;
                ShownColor = typed;
                Digits = Format(typed);
                return true;
            }

            var isOutdated = Digits.Length == 0 || ShownColor != color;

            if (isOutdated)
            {
                ShownColor = color;
                Digits = Format(color);
            }

            if (Text != Digits && (isOutdated || !IsFocused))
            {
                SetText(ui, Digits);
            }

            return false;
        }
    }

    /// <summary>Formats a color as six digits in upper case, without the alpha.</summary>
    internal static string Format(Color color) => string.Create(CultureInfo.InvariantCulture, $"{color.R:X2}{color.G:X2}{color.B:X2}");

    /// <summary>Reads exactly six digits, with or without "#" in front.</summary>
    private static bool TryParse(string text, out Color color)
    {
        var digits = text.AsSpan().Trim().TrimStart('#');
        var isNumber = int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number);

        color = Color.FromArgb(byte.MaxValue, Color.FromArgb(number));
        return isNumber && digits.Length == 6;
    }

    /// <summary>Shows a field for a color, which takes a share of the free width. Each typed character counts at once.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row that has a name.</param>
    /// <param name="color">Opaque color of the field, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the color.</returns>
    public static bool HexColorField(this Ui ui, string name, ref Color color, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = TextFieldControl.Add<State>(ui, Role.TextField, name, placeholder: string.Empty, TextSize.Normal, file, line);
        var isChanged = field.Update(ui, ref color);

        field.ScrollToPointer(ui);
        return isChanged;
    }
}
