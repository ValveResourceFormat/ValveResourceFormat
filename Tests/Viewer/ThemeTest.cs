using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Tests.Viewer
{
    public class ThemeTest
    {
        /// <summary>Smallest contrast ratio of readable text, from the accessibility guidelines of the web.</summary>
        private const double ReadableContrast = 4.5;

        private static double GetLuminance(Color color)
        {
            static double ToLinear(byte channel)
            {
                var value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * ToLinear(color.R) + 0.7152 * ToLinear(color.G) + 0.0722 * ToLinear(color.B);
        }

        private static double GetContrast(Color first, Color second)
        {
            var (darker, lighter) = (GetLuminance(first), GetLuminance(second));

            if (darker > lighter)
            {
                (darker, lighter) = (lighter, darker);
            }

            return (lighter + 0.05) / (darker + 0.05);
        }

        /// <summary>Converts an opaque color of a rectangle, with red in the lowest byte.</summary>
        private static Color ToColor(uint color) => Color.FromArgb((byte)color, (byte)(color >> 8), (byte)(color >> 16));

        [Test]
        [NotInParallel(nameof(Theme))]
        public async Task WindowHasTheColorsOfTheCurrentTheme()
        {
            var button = new Rectangle(0, 0, 10, 10);
            var window = new UiWindow(new Fonts(), ui =>
            {
                ui.TitleBar(40, button, button, button);
                ui.Label("H");
            });

            var before = Theme.Current;

            try
            {
                foreach (var theme in new[] { Theme.Dark, Theme.Light })
                {
                    Theme.Current = theme;
                    window.Build(new Size(100, 100), 1, TimeSpan.Zero);

                    var colors = window.DrawList.Rects.ToArray().Select(rect => ToColor(rect.TopLeftColor)).ToArray();
                    Color[] expected = [theme.AppMiddle, theme.App, theme.ControlBoxHighlight, theme.Accent, theme.ControlBoxHighlightCloseButton, theme.Contrast];

                    await Assert.That(string.Join(' ', colors.Select(color => color.ToArgb()))).IsEqualTo(string.Join(' ', expected.Select(color => color.ToArgb())));
                }
            }
            finally
            {
                Theme.Current = before;
            }
        }

        [Test]
        public async Task TextIsReadableOnEachBackground()
        {
            foreach (var theme in new[] { Theme.Dark, Theme.Light })
            {
                await Assert.That(GetContrast(theme.Contrast, theme.App)).IsGreaterThan(ReadableContrast);
                await Assert.That(GetContrast(theme.Contrast, theme.AppMiddle)).IsGreaterThan(ReadableContrast);
            }
        }
    }
}
