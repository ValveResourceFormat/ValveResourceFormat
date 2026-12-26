using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class ButtonTest
    {
        private readonly Fonts Fonts = new();

        /// <summary>Builds buttons, and returns all rectangles behind the background of the window.</summary>
        private DrawRect[] Draw(Action<Ui> build, int width = 500, float scale = 1)
        {
            var window = new UiWindow(Fonts, build);
            window.Build(new Size(width, 500), scale, TimeSpan.Zero);
            return [.. window.DrawList.Rects[1..]];
        }

        private static DrawRect[] GetGlyphs(DrawRect[] rects) => [.. rects.Where(rect => rect.Texture == TextureKind.Glyph)];

        private static DrawRect[] GetBoxes(DrawRect[] rects) => [.. rects.Where(rect => rect.Texture == TextureKind.None)];

        [Test]
        [Arguments(1f, 5, 1, 3)]
        [Arguments(1.5f, 8, 2, 5)]
        [Arguments(2f, 10, 2, 6)]
        public async Task FrameAndFocusOutlineFollowTheScale(float scale, float radius, float lineWidth, float outlineWidth)
        {
            var boxes = GetBoxes(Draw(ui =>
            {
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.Button("Text");
                ui.Button("Neighbour");
            }, scale: scale));

            var fill = boxes[0];
            var line = boxes[1];
            var neighbour = boxes[2];

            // Over the neighbours
            var outline = boxes[^1];

            await Assert.That(boxes.Length).IsEqualTo(5);
            await Assert.That(fill.Radii).IsEqualTo(new Vector4(radius));
            await Assert.That(fill.LineWidth).IsEqualTo(0);
            await Assert.That(line.Place).IsEqualTo(fill.Place);
            await Assert.That(line.Radii).IsEqualTo(fill.Radii);
            await Assert.That(line.LineWidth).IsEqualTo(lineWidth);
            await Assert.That(outline.Place).IsEqualTo(fill.Place + new Vector4(-outlineWidth, -outlineWidth, outlineWidth, outlineWidth));
            await Assert.That(outline.LineWidth).IsEqualTo(outlineWidth);
            await Assert.That(outline.Radii).IsEqualTo(new Vector4(radius + outlineWidth));
            await Assert.That(outline.TopLeftColor >> 24).IsEqualTo(128u);
            await Assert.That(line.TopLeftColor).IsEqualTo(GetPixel(Theme.Current.FocusedFrameLine));

            // The outline takes no space
            await Assert.That(neighbour.Place.Y).IsEqualTo(fill.Place.W);
        }

        [Test]
        [Arguments("Remove")]
        [Arguments("rock&roll_01.vfx")]
        public async Task ButtonIsAsWideAsItsText(string text)
        {
            var label = GetGlyphs(Draw(ui => ui.Label(text)));
            var rects = Draw(ui => ui.Button(text));
            var glyphs = GetGlyphs(rects);
            var box = rects[0].Place;

            // Every character is drawn, also an ampersand
            await Assert.That(glyphs.Length).IsEqualTo(text.Length);
            await Assert.That(glyphs.Select(glyph => glyph.TextureOrigin).SequenceEqual(label.Select(glyph => glyph.TextureOrigin))).IsTrue();

            var left = glyphs[0].Place.X - box.X;
            var right = box.Z - glyphs[^1].Place.Z;
            await Assert.That(MathF.Abs(left - right)).IsLessThanOrEqualTo(2);
        }

        [Test]
        public async Task LongTextIsCutInsideOfTheFrame()
        {
            const string Text = "Reload shaders";
            var whole = GetGlyphs(Draw(ui => ui.Button(Text)));

            // The frame alone is 16 wide
            for (var width = 16; width < 90; width++)
            {
                var rects = Draw(ui => ui.Button(Text), width);
                var glyphs = GetGlyphs(rects);

                await Assert.That(rects[0].Place.Z).IsLessThanOrEqualTo(width);
                await Assert.That(glyphs.All(glyph => glyph.Place.X >= 0 && glyph.Place.Z < width)).IsTrue();
                await Assert.That(glyphs.Length).IsLessThan(whole.Length + 3);
            }

            // The last three glyphs are the dots
            var cut = GetGlyphs(Draw(ui => ui.Button(Text), 80));
            await Assert.That(cut.TakeLast(3).Select(glyph => glyph.Place.Y).Distinct().Count()).IsEqualTo(1);
            await Assert.That(cut[^1].Place.Y).IsGreaterThan(cut[0].Place.Y);

            // The button is 80 wide, and the text is still in the middle
            await Assert.That(MathF.Abs(cut[0].Place.X - (80 - cut[^1].Place.Z))).IsLessThanOrEqualTo(2);
        }

        [Test]
        public async Task EachStateHasItsOwnColors()
        {
            var looks = new[] { ControlState.Normal, ControlState.Hovered, ControlState.Pressed, ControlState.Disabled };

            var rects = Draw(ui =>
            {
                foreach (var state in looks)
                {
                    using (ui.Item(state.ToString()))
                    {
                        ui.NextLooks(new ControlLook(state));
                        ui.Button("I");
                    }
                }
            });

            var boxes = GetBoxes(rects);
            var fills = boxes.Where(box => box.LineWidth == 0).Select(box => box.TopLeftColor).ToArray();
            var lines = boxes.Where(box => box.LineWidth > 0).Select(box => box.TopLeftColor).ToArray();
            var texts = GetGlyphs(rects).Select(glyph => glyph.TopLeftColor).ToArray();

            var theme = Theme.Current;
            uint[] expectedFills = [GetPixel(theme.Border), GetPixel(theme.HoverAccent), GetPixel(theme.Accent), GetPixel(theme.DisabledButton)];
            uint[] expectedLines = [GetPixel(theme.FrameLine), GetPixel(theme.HoveredFrameLine), GetPixel(theme.PressedFrameLine), GetPixel(theme.DisabledFrameLine)];
            uint[] expectedTexts = [GetPixel(theme.Contrast), GetPixel(theme.Contrast), GetPixel(theme.Contrast), GetPixel(theme.DisabledButtonText)];

            await Assert.That(fills.SequenceEqual(expectedFills)).IsTrue();
            await Assert.That(lines.SequenceEqual(expectedLines)).IsTrue();
            await Assert.That(texts.SequenceEqual(expectedTexts)).IsTrue();
        }

        /// <summary>Gets an opaque color as in <see cref="DrawRect"/>, with red in the lowest byte.</summary>
        private static uint GetPixel(Color color) => color.R | (uint)color.G << 8 | (uint)color.B << 16 | 0xFF000000;

        [Test]
        public async Task TextIsReadableInEachTheme()
        {
            foreach (var theme in new[] { Theme.Dark, Theme.Light })
            {
                await Assert.That(GetContrast(theme.Contrast, theme.Border)).IsGreaterThan(4.5f);
                await Assert.That(GetContrast(theme.Contrast, theme.HoverAccent)).IsGreaterThan(4.5f);
                await Assert.That(GetContrast(theme.DisabledButtonText, theme.DisabledButton)).IsGreaterThan(4.5f);
                await Assert.That(GetContrast(theme.Contrast, theme.AppSoft)).IsGreaterThan(4.5f);
                await Assert.That(GetContrast(theme.ContrastSoft, theme.AppSoft)).IsGreaterThan(4.5f);

                // The limit for lines
                await Assert.That(GetContrast(theme.FocusedFrameLine, theme.AppMiddle)).IsGreaterThan(3f);
            }
        }

        /// <summary>Gets the contrast ratio of the accessibility guidelines for web content, from 1 to 21.</summary>
        private static float GetContrast(Color first, Color second)
        {
            var luminance = GetLuminance(first);
            var other = GetLuminance(second);
            return (MathF.Max(luminance, other) + 0.05f) / (MathF.Min(luminance, other) + 0.05f);
        }

        private static float GetLuminance(Color color) => 0.2126f * ToLinear(color.R) + 0.7152f * ToLinear(color.G) + 0.0722f * ToLinear(color.B);

        private static float ToLinear(byte channel)
        {
            var value = channel / 255f;
            return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
        }
    }
}
