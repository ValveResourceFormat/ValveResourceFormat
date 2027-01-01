using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests from the event of SDL to the number that the view gets from a field or slider.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class NumberTest : IDisposable
    {
        /// <summary>Number that writes down each call of a control.</summary>
        private sealed class Owner(List<string> results) : IValue<float>
        {
            public float Value { get; set; }

            public void Set(float value)
            {
                Value = value;
                results.Add(string.Create(CultureInfo.InvariantCulture, $"{value}"));
            }

            public void SetHeld(bool isHeld)
            {
                var state = isHeld ? "held" : "free";
                results.Add(state);
            }
        }

        /// <summary>State of the view, with the limits and steps of some settings.</summary>
        private sealed class Numbers
        {
            public float CameraFov = 90;
            public float ViewmodelFov = 64;
            public int TextureSize = 10240;
            public int FontSize = 10;

            /// <summary>Whether the view disables all controls.</summary>
            public bool IsDisabled;

            /// <summary>Whether each character typed into the first field counts at once.</summary>
            public bool FollowsTyping;

            /// <summary>Whether the view leaves out the controls of the volume.</summary>
            public bool IsSilent;
        }

        /// <summary>Dialog that asks for a number.</summary>
        private sealed class Question() : Dialog<string>("Question")
        {
            private int Number = 10;

            public override void Build(Ui ui) => ui.NumberField("Asked", ref Number, 8, 24);

            public override void BuildButtons(Ui ui)
            {
                if (ui.Button("OK", isDefault: true))
                {
                    Close(Number.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(800, 600));

        /// <summary>Changes of the numbers, in order.</summary>
        private readonly List<string> Results = [];

        private readonly Owner Volume;

        private readonly Numbers View = new();

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        public NumberTest() => Volume = new Owner(Results) { Value = 0.5f };

        public void Dispose() => TestApp.Dispose();

        /// <summary>Shows the page without the rest of the app.</summary>
        private void Show()
        {
            TestApp.App.Windows[0].BuildContent = Build;
            TestApp.RunFrame();
        }

        private void Build(Ui ui)
        {
            using (ui.Disable(View.IsDisabled))
            using (ui.Scroll("Page"))
            {
                AddResult(ui.NumberField("Camera", ref View.CameraFov, 1, 170, decimals: 6, View.FollowsTyping), View.CameraFov);
                AddResult(ui.NumberField("Viewmodel", ref View.ViewmodelFov, 50, 70, decimals: 6), View.ViewmodelFov);
                AddResult(ui.NumberField("Texture", ref View.TextureSize, 16, 10240, step: 64), View.TextureSize);
                AddResult(ui.NumberField("Font", ref View.FontSize, 8, 24), View.FontSize);

                if (!View.IsSilent)
                {
                    ui.Slider("Volume", Volume, 0, 1, keyStep: 0.05);
                    ui.NumberField("Level", Volume, 0, 1);
                }

                ui.Button("Button");
                ui.Add<TestBox>(Role.Icon, "Box", nameof(NumberTest), 1).SetSize(50, 1000);
            }
        }

        private void AddResult(bool isChanged, float number)
        {
            if (isChanged)
            {
                Results.Add(number.ToString(CultureInfo.InvariantCulture));
            }
        }

        private ControlEntry Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Dialog);

        /// <summary>Presses keys such as "Up", or types any other text.</summary>
        private void Play(string keys)
        {
            foreach (var key in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse<SDL_Keycode>($"SDLK_{key.ToUpperInvariant()}", out var code) && key.Length > 1)
                {
                    Input.Type(code);
                }
                else
                {
                    Input.SendText(key);
                }
            }

            TestApp.RunFrame();
        }

        private async Task AssertResults(string expected)
        {
            await Assert.That(string.Join(' ', Results)).IsEqualTo(expected);
            Results.Clear();
        }

        /// <summary>Focuses a field, which selects the whole text, and plays keys.</summary>
        [Test]
        [Arguments("Camera", "64,5 Return", "64.5", "64.5")]
        [Arguments("Camera", "1e2 Return Return", "100", "100")]
        [Arguments("Camera", "500 Return", "170", "170")]
        [Arguments("Camera", "90.1 Return", "90.1", "90.1")]
        [Arguments("Camera", "NaN Return", "", "90")]
        [Arguments("Camera", "Infinity Return", "", "90")]
        [Arguments("Camera", "Backspace Return", "", "90")]
        [Arguments("Camera", "End Backspace Backspace 90 Tab", "", "90")]
        [Arguments("Camera", "Home 1 End Backspace Return", "19", "19")]
        [Arguments("Camera", "100 Tab", "100", "100")]
        [Arguments("Camera", "100 Escape", "", "100")]
        [Arguments("Camera", "Up Up Down PageUp", "91 92 91", "91")]
        [Arguments("Camera", "120 Up", "121", "121")]
        [Arguments("Viewmodel", "Up Up Up", "64.1 64.2 64.3", "64.3")]
        [Arguments("Texture", "96 Return", "128", "128")]
        [Arguments("Texture", "160 Return", "128", "128")]
        [Arguments("Texture", "1 Return Up Up Down Down", "16 64 128 64 16", "16")]
        [Arguments("Texture", "64.5 Return", "", "10240")]
        [Arguments("Texture", "1,000 Return", "", "10240")]
        [Arguments("Font", "007 Return", "8", "8")]
        public async Task KeysChangeTheNumber(string field, string keys, string expected, string expectedText)
        {
            Show();
            TestApp.Focus(field);
            Play(keys);
            await AssertResults(expected);
            await Assert.That(Find(field).Value).IsEqualTo(expectedText);
        }

        [Test]
        public async Task NumberOutsideOfTheLimitsStaysUntilTheUserChangesIt()
        {
            View.ViewmodelFov = 80;
            View.CameraFov = 90.12345678f;
            View.TextureSize = 100;
            Show();

            Play("Tab Tab Tab Tab Tab");
            await AssertResults("");
            await Assert.That(View.ViewmodelFov).IsEqualTo(80);
            await Assert.That(View.TextureSize).IsEqualTo(100);

            // A drag back to the start restores the number as well
            var place = Drag("Viewmodel", 30);
            Input.MoveTo(place);
            Input.Release(SDLButton.SDL_BUTTON_MIDDLE);
            TestApp.RunFrame();
            await AssertResults("70 80");
        }

        /// <summary>Holds the middle button on a field, and moves the pointer to the right.</summary>
        /// <returns>Point of the press.</returns>
        private Point Drag(string field, int distance)
        {
            var place = Find(field).Bounds;
            var start = new Point(place.X + place.Width / 2, place.Y + place.Height / 2);
            Input.MoveTo(start);
            Input.Press(SDLButton.SDL_BUTTON_MIDDLE);
            Input.MoveTo(start with { X = start.X + distance });
            TestApp.RunFrame();
            return start;
        }

        [Test]
        [Arguments("Camera", 100, "146")]
        [Arguments("Camera", 1000, "170")]
        [Arguments("Viewmodel", 16, "65.1")]
        [Arguments("Texture", -150, "5120")]
        [Arguments("Font", 100, "15")]
        public async Task MiddleButtonDragsUntilEscape(string field, int distance, string expected)
        {
            Show();
            var before = Find(field).Value;
            Drag(field, distance);
            await AssertResults(expected);
            await Assert.That(Find(field).IsFocused).IsFalse();

            Play("Escape");
            await AssertResults(before!);

            // Nothing moves until the next press
            Input.MoveTo(Point.Empty);
            TestApp.RunFrame();
            await AssertResults("");
        }

        [Test]
        [Arguments("page")]
        [Arguments("tab")]
        [Arguments("app")]
        [Arguments("window")]
        [Arguments("menu")]
        public async Task TypedNumberCountsBeforeTheFieldGoesAway(string closes)
        {
            TestApp.ShowMainPage();
            var tab = TestApp.OpenTab("a", Build);
            TestApp.OpenTab("b");
            TestApp.Run(() => TestApp.App.ActiveTabs.Select(tab));
            TestApp.Click("Camera");
            Play("End Backspace Backspace 50");
            await AssertResults("");

            switch (closes)
            {
                case "page":
                    Input.Type(SDLK_TAB, SDL_Keymod.SDL_KMOD_LCTRL);
                    break;
                case "tab":
                    Input.Type(SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
                    break;
                case "app":
                    TestApp.Post(TestApp.App.Closing.RequestClose);
                    break;
                case "window":
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                    break;
                default:
                    TestApp.Click("File");
                    break;
            }

            TestApp.RunFrame();
            TestApp.RunFrame();
            await AssertResults("50");
        }

        [Test]
        [Arguments("shortcut")]
        [Arguments("item")]
        [Arguments("access key")]
        public async Task CommandGetsTheTypedNumberAndTheFieldKeepsTheFocus(string way)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.TitleBar())
                using (ui.TitleRow())
                using (ui.MenuBar("Menu bar"))
                {
                    if (ui.MenuItem("Save", AppIcons.Icons["Open"], new(Key.S, Ctrl: true), accessKey: 'S'))
                    {
                        Results.Add(string.Create(CultureInfo.InvariantCulture, $"saved {View.CameraFov}"));
                    }
                }

                Build(ui);
            };
            TestApp.RunFrame();
            TestApp.Click("Camera");
            Play("End Backspace Backspace 50");

            switch (way)
            {
                case "shortcut":
                    Input.Type(SDLK_S, SDL_Keymod.SDL_KMOD_LCTRL);
                    break;
                case "access key":
                    Input.Type(SDLK_S, SDL_Keymod.SDL_KMOD_LALT);
                    break;
                default:
                    TestApp.Click("Save");
                    break;
            }

            TestApp.RunFrame();
            await AssertResults("50 saved 50");
            await Assert.That(Find("Camera").IsFocused).IsTrue();
        }

        [Test]
        [Arguments("100", "24")]
        [Arguments("99999999999", "24")]
        [Arguments("4O", null)]
        public async Task EnterClosesADialogWithTheTypedNumber(string typed, string? expected)
        {
            string? answer = null;
            TestApp.ShowMainPage();
            TestApp.Post(() => TestApp.App.Jobs.Start("Ask", async job => answer = await new Question().Ask(Content, job)));
            TestApp.RunUntil(() => Content.TopDialog != null);
            TestApp.RunFrame();
            TestApp.RunFrame();
            Play($"{typed} Return");
            TestApp.RunFrames();

            if (expected != null)
            {
                TestApp.RunUntil(() => answer != null);
            }

            await Assert.That(answer).IsEqualTo(expected);
            await Assert.That(Content.TopDialog == null).IsEqualTo(expected != null);
        }

        [Test]
        public async Task DisabledFieldDropsWhatWasTyped()
        {
            Show();
            TestApp.Click("Camera");
            Play("5");
            TestApp.Run(() => (View.IsDisabled, View.CameraFov) = (true, 30));
            await Assert.That(Find("Camera").Value).IsEqualTo("30");
            await AssertResults("");
            await Assert.That(View.CameraFov).IsEqualTo(30);
        }

        /// <summary>The clipboard of another program can take long to answer.</summary>
        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task PasteAfterTheFocusHasLeftIsDropped(bool followsTyping)
        {
            View.FollowsTyping = followsTyping;
            Show();
            TestApp.Click("Camera");
            var field = TestApp.Find("Camera");
            TestApp.Click("Button");
            TestApp.Window.AddInput(new InputEvent { Kind = InputKind.KeyPressed, Key = Key.V, Modifiers = KeyModifiers.Ctrl, PasteTarget = field, Text = "50" });
            TestApp.RunFrame();

            await Assert.That(Find("Camera").Value).IsEqualTo("90");
            await AssertResults("");
        }

        [Test]
        [Arguments("0.5", "held free")]
        [Arguments("0.75", "held 0.75 free")]
        public async Task OwnerHearsOfASliderThatAutomationSets(string value, string expected)
        {
            Show();
            TestApp.Run(() => Content.Act(Find("Volume"), ControlAction.Set, value));
            await AssertResults(expected);
        }

        [Test]
        [Arguments(ControlAction.Set, "0.74", 2)]
        [Arguments(ControlAction.Set, "1", 3)]
        [Arguments(ControlAction.Increment, null, 3)]
        public async Task FrameSliderRoundsDownAndEndsAtTheLastFrame(ControlAction action, string? value, int expected)
        {
            var frame = 3;
            TestApp.App.Windows[0].BuildContent = ui => ui.FrameSlider("Frame", ref frame, 4);
            TestApp.RunFrame();
            TestApp.Run(() => Content.Act(Find("Frame"), action, value));
            await Assert.That(frame).IsEqualTo(expected);
        }

        [Test]
        public async Task SliderWithoutSpaceLeavesTheInputToTheField()
        {
            TestApp.Window.RequestFrame(new Size(65, 200), 1);
            TestApp.App.Windows[0].BuildContent = ui => ui.SliderWithField("Number", Volume, 0, 1);
            TestApp.RunFrame();

            var slider = TestApp.FindEntry("Number", Role.Slider).Control.Place;
            Input.MoveTo(new Point(slider.X, slider.Y + slider.Height / 2));
            Input.Press();
            Input.MoveTo(new Point(slider.X + 50, slider.Y));
            Input.Release();
            TestApp.Type(SDLK_TAB);

            await AssertResults("");
            await Assert.That(TestApp.FindEntry("Number", Role.NumberField).IsFocused).IsTrue();
        }

        /// <summary>The middle button drags the field, with and without the focus.</summary>
        [Test]
        [Arguments("Volume", false, "release")]
        [Arguments("Volume", false, "window")]
        [Arguments("Volume", false, "tab")]
        [Arguments("Volume", false, "disabled")]
        [Arguments("Volume", false, "left out")]
        [Arguments("Level", false, "release")]
        [Arguments("Level", false, "window")]
        [Arguments("Level", false, "tab")]
        [Arguments("Level", false, "disabled")]
        [Arguments("Level", false, "left out")]
        [Arguments("Level", true, "tab")]
        public async Task OwnerHearsHoweverTheDragEnds(string name, bool isFocused, string way)
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("a", Build);
            var place = Find(name).Bounds;
            var button = name == "Level" ? SDLButton.SDL_BUTTON_MIDDLE : SDLButton.SDL_BUTTON_LEFT;

            if (isFocused)
            {
                TestApp.Click(name);
            }

            Input.MoveTo(new Point(place.Right - 1, place.Y));
            Input.Press(button);
            Input.MoveTo(new Point(place.Right + 500, place.Y));
            TestApp.RunFrame();
            await AssertResults("held 1");

            switch (way)
            {
                case "release":
                    Input.Release(button);
                    break;
                case "window":
                    Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                    break;
                case "tab":
                    Input.Type(SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
                    break;
                case "left out":
                    TestApp.Post(() => View.IsSilent = true);
                    break;
                default:
                    TestApp.Post(() => View.IsDisabled = true);
                    break;
            }

            TestApp.RunFrame();
            Input.MoveTo(new Point(place.X, place.Y));
            TestApp.Type(SDLK_ESCAPE);
            await AssertResults("free");
        }
    }
}
