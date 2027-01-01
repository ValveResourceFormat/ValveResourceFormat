using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the controls that only rows of a sidebar have.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class PropertyRowTest : IDisposable
    {
        /// <summary>Number of a viewer, which the test limits after the choices of the user.</summary>
        private sealed class ViewerNumber : IValue<float>
        {
            public float Value { get; set; } = 0.5f;

            public bool IsPending { get; set; }

            public void Set(float value) => Value = value;
        }

        /// <summary>Button that repeats, for a test that disables it.</summary>
        private sealed class StepButton
        {
            /// <summary>Number of presses and repeats.</summary>
            public int Count;

            public bool IsDisabled;
        }

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(400, 300));

        private readonly ViewerNumber Number = new();

        private readonly StepButton Step = new();

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        public PropertyRowTest()
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.PropertyRow("Number"))
                {
                    ui.SliderWithField("", Number, 0, 1);
                }

                using (ui.Disable(Step.IsDisabled))
                {
                    if (ui.IconButton("Step", AppIcons.Icons["AudioPlay"], repeats: true))
                    {
                        Step.Count++;
                    }
                }

                ui.Button("Button");
            };

            TestApp.RunFrame(Time);
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Types a number into the field.</summary>
        private void Type(string number)
        {
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Number", Role.NumberField), ControlAction.Focus));
            TestApp.Input.Type(SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Input.SendText(number);
            TestApp.Type(SDLK_RETURN);
        }

        [Test]
        [Arguments("5", 5, 5)]
        [Arguments("5", 1, 1)]
        [Arguments("-3", 1, 1)]
        public async Task OnlyANumberThatTheViewerKeepsWidensTheSlider(string typed, float highest, double expected)
        {
            Type(typed);

            // Another choice before the viewer limits the first one
            TestApp.Run(() => Number.IsPending = true);
            Type(typed + "0");

            TestApp.Run(() =>
            {
                Number.Value = Math.Clamp(Number.Value, 0, highest);
                Number.IsPending = false;
            });

            Type("0.5");

            var range = TestApp.FindEntry("Number", Role.Slider).Number!.Value;
            await Assert.That(range).IsEqualTo(new NumberInRange(0.5, 0, expected, IsWhole: false));
        }

        private void Wait(double seconds)
        {
            Time += TimeSpan.FromSeconds(seconds);
            TestApp.RunFrame(Time);
        }

        [Test]
        [Arguments("release")]
        [Arguments("window")]
        [Arguments("disabled")]
        public async Task HeldButtonRepeatsUntilTheMouseIsLost(string way)
        {
            TestApp.Input.MoveTo(TestApp.Find("Step"));
            TestApp.Input.Press();
            Wait(0);
            await Assert.That(Step.Count).IsEqualTo(1);

            // The platform has a delay of 0.25 and an interval of 0.05 seconds. Half an interval more precedes the first repeat.
            Wait(0.26);
            await Assert.That(Step.Count).IsEqualTo(1);
            Wait(0.02);
            await Assert.That(Step.Count).IsEqualTo(2);

            // Pauses while the pointer is on another control
            TestApp.Input.MoveTo(TestApp.Find("Button"));
            Wait(0.06);
            await Assert.That(Step.Count).IsEqualTo(2);
            TestApp.Input.MoveTo(TestApp.Find("Step"));
            Wait(0.06);
            await Assert.That(Step.Count).IsEqualTo(3);

            switch (way)
            {
                case "release":
                    TestApp.Input.Release();
                    break;
                case "window":
                    TestApp.Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                    break;
                default:
                    TestApp.Post(() => Step.IsDisabled = true);
                    break;
            }

            Wait(0.01);
            Wait(0.06);
            Wait(0.06);
            await Assert.That(Step.Count).IsEqualTo(3);
        }
    }
}
