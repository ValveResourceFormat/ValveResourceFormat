using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of the numbers of a color, and of the ways to cancel the color picker.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class ColorPickerTest : IDisposable
    {
        private readonly TestPlatform Platform = new();

        private readonly TestApp TestApp;

        /// <summary>Colors that the owner of the dialog got, in order.</summary>
        private readonly List<string> Results = [];

        private TestInput Input => TestApp.Input;

        private AppWindow Window => TestApp.App.Windows[0];

        public ColorPickerTest() => TestApp = new TestApp(Platform, new Size(800, 700));

        public void Dispose() => TestApp.Dispose();

        [Test]
        [Arguments("000000", 0.3f, 0f, 0f)]
        [Arguments("FFFFFF", 0.3f, 0f, 1f)]
        [Arguments("808080", 0.3f, 0f, 128 / 255f)]
        [Arguments("FF0000", 0f, 1f, 1f)]
        [Arguments("FF00FF", 5 / 6f, 1f, 1f)]
        [Arguments("0000FF", 4 / 6f, 1f, 1f)]
        [Arguments("336699", 210 / 360f, 2 / 3f, 0.6f)]
        public async Task ColorBecomesHsvAndBack(string digits, float hue, float saturation, float value)
        {
            var color = ColorTranslator.FromHtml($"#{digits}");
            var hsv = HsvColor.FromColor(color, hueOfGray: 0.3f);

            await Assert.That(hsv.Hue).IsEqualTo(hue).Within(0.0001f);
            await Assert.That(hsv.Saturation).IsEqualTo(saturation).Within(0.0001f);
            await Assert.That(hsv.Value).IsEqualTo(value).Within(0.0001f);
            await Assert.That(hsv.ToColor()).IsEqualTo(color);
        }

        [Test]
        public async Task BothEndsOfTheHueAreTheSameRed()
        {
            var start = new HsvColor(0, 0.75f, 0.8f);
            await Assert.That((start with { Hue = 1 }).ToColor()).IsEqualTo(start.ToColor());
        }

        /// <summary>Opens the dialog on 336699.</summary>
        private void Open()
        {
            TestApp.ShowMainPage();

            var dialog = new ColorPickerDialog(TestApp.App, Window, Color.FromArgb(0x33, 0x66, 0x99), color => Results.Add(HexColorFieldControl.Format(color)));
            TestApp.Post(() => TestApp.App.Jobs.Start("Ask", job => dialog.Ask(Window.Content, job)));
            TestApp.RunUntil(() => Window.Content.TopDialog != null);
            TestApp.RunFrames();
        }

        private ControlEntry Find(string name, Role role) => TestApp.FindEntry(name, role);

        private void Press(SDL_Keycode key)
        {
            Input.Type(key);
            TestApp.RunFrames();
        }

        [Test]
        [Arguments("Saturation and value")]
        [Arguments("Hue")]
        [Arguments("S")]
        public async Task EscapeRestoresTheDragAndThenTheDialog(string name)
        {
            Open();
            var place = Find(name, Role.Slider).Bounds;
            Input.MoveTo(place.Location);
            Input.Press();
            Input.MoveTo(new Point(place.Right + 100, place.Bottom + 100));
            TestApp.RunFrames();
            await Assert.That(Results[^1]).IsNotEqualTo("336699");

            Press(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(Results[^1]).IsEqualTo("336699");
            await Assert.That(Window.Content.TopDialog).IsNotNull();

            var count = Results.Count;
            Input.MoveTo(place.Location);
            Press(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(Window.Content.TopDialog).IsNull();
            await Assert.That(Results.Count).IsEqualTo(count);
        }

        [Test]
        public async Task TypedGrayKeepsTheHueUntilTheDialogIsCancelled()
        {
            Open();
            var hue = Find("H", Role.NumberField).Value;
            Window.Content.Act(Find("Hex", Role.TextField), ControlAction.Set, "#808080");
            TestApp.RunFrame();
            await Assert.That(Find("H", Role.NumberField).Value).IsEqualTo(hue);

            // Text that is no color, and a number that the closing field would round
            Window.Content.Act(Find("Hex", Role.TextField), ControlAction.Set, "FFF");
            Window.Content.Act(Find("S", Role.NumberField), ControlAction.Focus);
            TestApp.RunFrame();
            Input.TypeText("0.537");
            Press(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(Results[0]).IsEqualTo("808080");
            await Assert.That(Results[^1]).IsEqualTo("336699");
            await Assert.That(Window.Content.TopDialog).IsNull();
        }

        [Test]
        public async Task CancelledEyedropperRestoresTheColor()
        {
            var picked = new TaskCompletionSource<Color?>();
            Action<Color>? point = null;

            Platform.ChooseColor = (pointed, _) =>
            {
                point = pointed;
                return picked.Task;
            };

            Open();
            var eyedropper = Find("Pick color from screen", Role.Button).Control;
            Input.Click(eyedropper);
            TestApp.RunFrames();

            point!(Color.FromArgb(1, 2, 3));
            TestApp.RunFrames();
            picked.SetResult(null);
            TestApp.RunUntil(() => Results.Count == 2);
            await Assert.That(string.Join(' ', Results)).IsEqualTo("010203 336699");

            // The dialog closes while the user still picks, and the last color comes too late
            picked = new TaskCompletionSource<Color?>();
            Input.Click(eyedropper);
            TestApp.RunFrames();
            Window.Content.TopDialog!.Cancel();
            point!(Color.FromArgb(1, 2, 3));
            TestApp.RunFrames();
            await Assert.That(Results.Count).IsEqualTo(2);
        }
    }
}
