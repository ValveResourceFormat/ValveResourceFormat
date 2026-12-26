using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    public sealed class ControlFinderTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly ControlFinder Controls;

        /// <summary>Text of the field that the pages of the tests share.</summary>
        private string Text = string.Empty;

        /// <summary>Results of the controls, in order.</summary>
        private readonly List<string> Results = [];

        public ControlFinderTest()
        {
            TestApp = new TestApp(Platform, new Size(400, 300));
            Controls = new ControlFinder(TestApp.App, TestApp.UiThread);
        }

        public void Dispose() => TestApp.Dispose();

        private void Show(Action<Ui> build) => TestApp.App.Windows[0].BuildContent = build;

        /// <summary>Runs frames until the task has ended.</summary>
        private async Task<T> Finish<T>(Task<T> task)
        {
            while (!task.IsCompleted)
            {
                TestApp.App.UiQueue.Sleep(TimeSpan.FromMilliseconds(1));
                TestApp.RunFrame();
            }

            return await task;
        }

        private async Task<string> FinishWithError<T>(Task<T> task)
        {
            var error = await Assert.That(async () => await Finish(task)).Throws<ArgumentException>();
            return error!.Message;
        }

        [Test]
        public async Task ActionThatBreaksATabFailsWithTheErrorOfTheTab()
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("failing", static ui =>
            {
                if (ui.Button("Break"))
                {
                    throw new TimeZoneNotFoundException("broken");
                }
            });

            await Assert.That(async () => await Finish(Controls.Use("Break", ControlAction.Press))).Throws<TimeZoneNotFoundException>();

            // The tab that shows the error can still be closed
            await Finish(Controls.Use("failing", ControlAction.Close));
            await Assert.That(TestApp.App.ActiveTab).IsNull();
        }

        [Test]
        public async Task FillsAFieldPressesAButtonAndWaitsForTheResult()
        {
            var saved = string.Empty;
            var saving = Task.CompletedTask;
            var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task Save()
            {
                await written.Task;
                TestApp.App.UiQueue.Post(_ => saved = Text, null);
            }

            Show(ui =>
            {
                using (ui.Row("File name:"))
                {
                    ui.TextField("", ref Text);
                }

                if (ui.Button("Save"))
                {
                    saving = Save();
                }

                ui.Label($"Saved: {saved}");
            });

            var field = await Finish(Controls.Use("file name", ControlAction.Set, "map.vmap"));
            var button = await Finish(Controls.Use("Save", ControlAction.Press));
            var isSavedAtOnce = saved.Length > 0;
            written.SetResult();

            var label = await Finish(Controls.WaitFor(() => TestApp.App.Windows[0].Content.Describe().Find(control => control.Name == "Saved: map.vmap")));
            await saving;

            await Assert.That(field!.Value).IsEqualTo("map.vmap");
            await Assert.That(button!.Name).IsEqualTo("Save");
            await Assert.That(isSavedAtOnce).IsFalse();
            await Assert.That(label.Role).IsEqualTo(Role.Label);
        }

        [Test]
        public async Task ControlsAreNamedByTheirRowAndGroup()
        {
            Show(ui =>
            {
                using (ui.Column())
                {
                    ui.Label("Two\r\nlines\n");
                    ui.Label("");
                    ui.GroupName = "Outer";

                    using (ui.Form())
                    {
                        using (ui.Row("Volume:"))
                        {
                            ui.TextField("", ref Text);
                            ui.Button("Reset");
                            ui.Button("Volume");
                            ui.Label("Volume");
                            ui.Label("percent");

                            using (ui.Row())
                            {
                                ui.Button("Nested");
                            }
                        }

                        ui.GroupName = "Inner";
                        ui.Button("Inside");
                    }

                    ui.Button("Behind");
                }

                ui.Button("Outside");
            });

            var controls = await Finish(Controls.Find());
            var described = controls.Select(control => $"{control.Group}/{control.Role}/{control.Name}");

            await Assert.That(string.Join('|', described)).IsEqualTo(
                "/Label/Two, lines, |Outer/TextField/Volume|Outer/Button/Volume Reset|Outer/Button/Volume|Outer/Label/percent|Outer/Button/Volume Nested|Inner/Button/Inside|Outer/Button/Behind|/Button/Outside");
        }

        [Test]
        public async Task FindsByNameGroupAndKind()
        {
            Show(ui =>
            {
                ui.Button("Save");

                using (ui.Column())
                {
                    ui.GroupName = "World";
                    ui.Button("Save");
                    ui.TextField("Save", ref Text);
                }
            });

            async Task<string> Find(string? name, string? group = null, Role? role = null)
                => string.Join('|', (await Finish(Controls.Find(name, group, role))).Select(control => $"{control.Group}/{control.Role}"));

            await Assert.That(await Find("SAVE")).IsEqualTo("/Button|World/Button|World/TextField");
            await Assert.That(await Find("Sav")).IsEmpty();
            await Assert.That(await Find(" Save")).IsEmpty();
            await Assert.That(await Find(null, "world")).IsEqualTo("World/Button|World/TextField");
            await Assert.That(await Find("Save", "none")).IsEqualTo("/Button");
            await Assert.That(await Find("Save", "")).IsEmpty();
            await Assert.That(await Find("Save", "World", Role.TextField)).IsEqualTo("World/TextField");
        }

        [Test]
        [Arguments("Nope", null, null, ControlAction.Press, null, "No control named 'Nope'. This tab has: Run, Stop, Gone, Twice, Same, Field.")]
        [Arguments("Run", "Nope", null, ControlAction.Press, null, "No control named 'Run' in group 'Nope'. This tab has: Run, Stop, Gone, Twice, Same, Field.")]
        [Arguments("Run", null, Role.TextField, ControlAction.Press, null, "No control of that kind named 'Run'. This tab has: Run, Stop, Gone, Twice, Same, Field.")]
        [Arguments("TWICE", null, null, ControlAction.Press, null, "'TWICE' is in more than one group: none, World. Pass 'group'.")]
        [Arguments("Same", null, null, ControlAction.Press, null, "'index' must be from 0 to 1 for 'Same', in the order of find_controls.")]
        [Arguments("STOP", null, null, ControlAction.Press, null, "'STOP' is disabled, so a user cannot change it.")]
        [Arguments("Stop", null, null, ControlAction.Focus, null, "'Stop' is disabled, so a user cannot change it.")]
        [Arguments("Gone", null, null, ControlAction.Press, null, "'Gone' is hidden, so a user cannot change it.")]
        [Arguments("Text", null, null, ControlAction.Set, "x", "'Text' is read-only text.")]
        [Arguments("Run", null, null, ControlAction.Set, "x", "'Run' has no action 'set'.")]
        [Arguments("Field", null, null, ControlAction.Press, null, "'Field' has no action 'press'.")]
        [Arguments("Field", null, null, ControlAction.Submit, null, "'Field' has no action 'submit'.")]
        [Arguments("Field", null, null, ControlAction.Set, null, "'value' must be a string for 'Field'.")]
        public async Task ActionThatAUserCannotDoFails(string name, string? group, Role? role, ControlAction action, string? value, string expected)
        {
            Show(ui =>
            {
                AddButton(ui, "Run");

                using (ui.Disable(true))
                {
                    AddButton(ui, "Stop");

                    using (ui.Hide(true))
                    using (ui.Hide(false))
                    {
                        AddButton(ui, "Gone");
                    }
                }

                ui.Label("Text");
                AddButton(ui, "Twice");
                ui.GroupName = "World";

                using (ui.Item("Second"))
                {
                    AddButton(ui, "Twice");
                    AddButton(ui, "Same");
                }

                AddButton(ui, "Same");

                if (ui.TextField("Field", ref Text))
                {
                    Results.Add(Text);
                }
            });

            var error = await FinishWithError(Controls.Use(name, action, value, group, role));

            await Assert.That(error).IsEqualTo(expected);
            await Assert.That(Results).IsEmpty();
        }

        private void AddButton(Ui ui, string text, [CallerLineNumber] int line = 0)
        {
            if (ui.Button(text, line: line))
            {
                Results.Add(text);
            }
        }

        [Test]
        public async Task TheOnlyVisibleControlCounts()
        {
            Show(ui =>
            {
                using (ui.Hide(true))
                {
                    AddButton(ui, "Run");
                }

                AddButton(ui, "Run");
            });

            var used = await Finish(Controls.Use("Run", ControlAction.Press));

            await Assert.That(used!.IsHidden).IsFalse();
            await Assert.That(string.Join(' ', Results)).IsEqualTo("Run");
        }

        [Test]
        public async Task IndexReachesEachControlWithTheSameName()
        {
            Show(ui =>
            {
                if (ui.Button("Run"))
                {
                    Results.Add("first");
                }

                using (ui.Hide(true))
                {
                    ui.Button("Run");
                }

                if (ui.Button("Run"))
                {
                    Results.Add("third");
                }
            });

            await Finish(Controls.Use("Run", ControlAction.Press, index: 2));
            await Finish(Controls.Use("Run", ControlAction.Press, index: 0));
            var hidden = await FinishWithError(Controls.Use("Run", ControlAction.Press, index: 1));
            var missing = await FinishWithError(Controls.Use("Run", ControlAction.Press, index: 3));

            await Assert.That(string.Join(' ', Results)).IsEqualTo("third first");
            await Assert.That(hidden).IsEqualTo("'Run' is hidden, so a user cannot change it.");
            await Assert.That(missing).IsEqualTo("'index' must be from 0 to 2 for 'Run', in the order of find_controls.");
        }

        [Test]
        public async Task HiddenControlsTakeNoSpaceAndNoFocus()
        {
            var isHidden = false;

            Show(ui =>
            {
                using (ui.Column(hasSpacing: true))
                {
                    AddButton(ui, "First");

                    using (ui.Hide(isHidden))
                    using (ui.Column(hasSpacing: true))
                    {
                        ui.NextMaxWidth(20);
                        AddButton(ui, "Second");
                        ui.Space();
                    }

                    AddButton(ui, "Third");
                }
            });

            var shown = await Finish(Controls.Find());
            await Finish(Controls.Use("Second", ControlAction.Focus));

            isHidden = true;
            var hidden = await Finish(Controls.Find());

            await Assert.That(string.Join(' ', hidden.Select(control => $"{control.Name}:{control.IsHidden}"))).IsEqualTo("First:False Second:True Third:False");
            await Assert.That(hidden[1].IsFocused).IsFalse();

            // The third button takes the place, and the limit for the width goes away with the second one
            await Assert.That(hidden[2].Bounds.Y - hidden[0].Bounds.Bottom).IsEqualTo(Theme.Spacing);
            await Assert.That(hidden[2].Bounds.Size).IsEqualTo(shown[2].Bounds.Size);

            // Tab goes on behind the first button, then to the start
            await Finish(Controls.Use("First", ControlAction.Focus));
            TestApp.Input.Type(SDL_Keycode.SDLK_TAB);
            var focused = (await Finish(Controls.Find())).Single(control => control.IsFocused);

            await Assert.That(focused.Name).IsEqualTo("Third");
        }

        [Test]
        public async Task HiddenControlTakesNoClickAtItsLastPlace()
        {
            var isHidden = false;

            Show(ui =>
            {
                using (ui.Column())
                {
                    if (isHidden)
                    {
                        AddButton(ui, "Above");
                    }

                    using (ui.Hide(isHidden))
                    {
                        AddButton(ui, "Gone");
                    }
                }
            });

            var shown = await Finish(Controls.Find("Gone"));
            isHidden = true;
            await Finish(Controls.Find());
            var glyphs = TestApp.App.Windows[0].Content.DrawList.Rects.ToArray().Count(rect => rect.Texture == TextureKind.Glyph);

            TestApp.Input.MoveTo(shown[0].Bounds.Location + shown[0].Bounds.Size / 2);
            TestApp.Input.Press();
            TestApp.Input.Release();
            await Finish(Controls.Find());

            await Assert.That(glyphs).IsEqualTo("Above".Length);
            await Assert.That(string.Join(' ', Results)).IsEqualTo("Above");
        }

        [Test]
        public async Task ButtonThatWasHiddenAfterThePressTakesNoClick()
        {
            var isHidden = false;

            Show(ui =>
            {
                using (ui.Hide(isHidden))
                {
                    AddButton(ui, "Run");
                }
            });

            var shown = await Finish(Controls.Find("Run"));
            TestApp.Input.MoveTo(shown[0].Bounds.Location + shown[0].Bounds.Size / 2);
            TestApp.Input.Press();
            await Finish(Controls.Find());

            isHidden = true;
            await Finish(Controls.Find());
            isHidden = false;
            await Finish(Controls.Find());

            TestApp.Input.Release();
            await Finish(Controls.Find());
            await Assert.That(Results).IsEmpty();

            TestApp.Input.Press();
            TestApp.Input.Release();
            await Finish(Controls.Find());
            await Assert.That(string.Join(' ', Results)).IsEqualTo("Run");
        }

        [Test]
        public async Task SetReplacesTheTextLikeAUser()
        {
            var text = "before";

            Show(ui =>
            {
                if (ui.TextField("Field", ref text, out var isSubmitted))
                {
                    Results.Add(text);
                }

                if (isSubmitted)
                {
                    Results.Add("submitted");
                }
            });

            await Finish(Controls.Use("Field", ControlAction.Set, "two\r\nlines"));
            await Finish(Controls.Use("Field", ControlAction.Set, "two lines"));
            var emptied = await Finish(Controls.Use("Field", ControlAction.Set, ""));
            await Finish(Controls.Use("Field", ControlAction.Submit));
            var focused = await Finish(Controls.Use("Field", ControlAction.Focus));

            TestApp.Input.Type(SDL_Keycode.SDLK_Z, SDL_Keymod.SDL_KMOD_LCTRL);
            await Finish(Controls.Find());

            await Assert.That(string.Join('|', Results)).IsEqualTo("two lines||submitted|two lines");
            await Assert.That(emptied!.Value).IsEqualTo("");
            await Assert.That(emptied.IsFocused).IsFalse();
            await Assert.That(focused!.IsFocused).IsTrue();
        }

        [Test]
        public async Task FocusReturnsTheLastChangeOfTheOtherFieldOnce()
        {
            var other = string.Empty;

            Show(ui =>
            {
                if (ui.TextField("First", ref Text))
                {
                    Results.Add(Text);
                }

                using (ui.Disable(Text == "off"))
                {
                    ui.TextField("Second", ref other);
                }
            });

            await Finish(Controls.Use("First", ControlAction.Focus));
            TestApp.Input.Compose("text");
            var second = await Finish(Controls.Use("Second", ControlAction.Focus));

            await Assert.That(string.Join(' ', Results)).IsEqualTo("text");
            await Assert.That(second!.IsFocused).IsTrue();

            // The text of the first field disables the second one
            await Finish(Controls.Use("First", ControlAction.Set, ""));
            await Finish(Controls.Use("First", ControlAction.Focus));
            TestApp.Input.Compose("off");
            var error = await FinishWithError(Controls.Use("Second", ControlAction.Focus));

            // The next frame shows the change, although no other code runs
            TestApp.RunFrame();
            var content = TestApp.App.Windows[0].Content;
            var shown = content.DrawList.Rects.ToArray();
            await Finish(Controls.Find());

            await Assert.That(error).IsEqualTo("'Second' is disabled, so a user cannot change it.");
            await Assert.That(Text).IsEqualTo("off");
            await Assert.That(shown.SequenceEqual(content.DrawList.Rects.ToArray())).IsTrue();
        }

        [Test]
        public async Task OnlyOneControlHasTheFocusWhenTheViewMovesTheFocusToo()
        {
            var main = string.Empty;
            var other = string.Empty;
            var page = new Page();

            Show(ui =>
            {
                if (ui.TextField("First", ref Text))
                {
                    page.FocusMain();
                }

                using (ui.Page(page))
                {
                    ui.NextIsMain();
                    ui.TextField("Main", ref main);
                }

                ui.TextField("Second", ref other);
            });

            await Finish(Controls.Use("First", ControlAction.Focus));
            TestApp.Input.Compose("text");
            await Finish(Controls.Use("Second", ControlAction.Focus));
            var focused = (await Finish(Controls.Find())).FindAll(control => control.IsFocused);

            await Assert.That(Text).IsEqualTo("text");
            await Assert.That(string.Join(' ', focused.Select(control => control.Name))).IsEqualTo("Second");
        }

        [Test]
        public async Task SetReplacesTheIncompleteTextOfAnInputMethod()
        {
            Show(ui =>
            {
                ui.TextField("Field", ref Text);
                ui.Button("Other");
            });

            await Finish(Controls.Use("Field", ControlAction.Focus));
            TestApp.Input.Compose("incomplete");
            await Finish(Controls.Use("Field", ControlAction.Set, "new"));

            // An incomplete text would become a part of the text here
            await Finish(Controls.Use("Other", ControlAction.Focus));

            await Assert.That(Text).IsEqualTo("new");
        }

        [Test]
        public async Task ClosingTheAppEndsTheWait()
        {
            Show(ui =>
            {
                if (ui.Button("Quit"))
                {
                    TestApp.App.Close();
                }
            });

            await Assert.That(async () => await Finish(Controls.Use("Quit", ControlAction.Press))).Throws<OperationCanceledException>();
        }

        [Test]
        public async Task ControlThatRemovesItselfHasNoNewState()
        {
            var isShown = true;

            Show(ui =>
            {
                if (isShown && ui.Button("Close"))
                {
                    isShown = false;
                }
            });

            await Assert.That(await Finish(Controls.Use("Close", ControlAction.Press))).IsNull();
        }

        [Test]
        public async Task ErrorOfTheViewGoesToTheCallerOnly()
        {
            var presses = 0;

            Show(ui =>
            {
                if (ui.Button("Fail"))
                {
                    presses++;
                    throw new InvalidOperationException("Text");
                }
            });

            await Assert.That(async () => await Finish(Controls.Use("Fail", ControlAction.Press))).Throws<InvalidOperationException>().WithMessage("Text", StringComparison.Ordinal);

            // The next frame doesn't see the press again
            var controls = await Finish(Controls.Find("Fail"));

            await Assert.That(controls.Count).IsEqualTo(1);
            await Assert.That(presses).IsEqualTo(1);
        }

        [Test]
        public async Task NextFrameShowsTheChangeAlsoWhenNobodyWaits()
        {
            using var cancel = new CancellationTokenSource();

            Show(ui =>
            {
                ui.Label($"Pressed {Results.Count} times");
                AddButton(ui, "Run");

                if (Results.Count > 0)
                {
                    cancel.Cancel();
                }
            });

            await Assert.That(async () => await Finish(Controls.Use("Run", ControlAction.Press, cancellationToken: cancel.Token))).Throws<OperationCanceledException>();
            TestApp.RunFrame();

            var controls = TestApp.App.Windows[0].Content.Describe();
            await Assert.That(controls.Exists(control => control.Name == "Pressed 1 times")).IsTrue();
        }

        [Test]
        public async Task CancelledCallPressesNothing()
        {
            using var cancel = new CancellationTokenSource();
            Show(ui => AddButton(ui, "Run"));
            await Finish(Controls.Find());

            var call = Controls.Use("Run", ControlAction.Press, cancellationToken: cancel.Token);

            // Runs behind the start of the call, in the same frame
            TestApp.App.UiQueue.Post(_ => cancel.Cancel(), null);
            TestApp.RunFrame();

            await Assert.That(async () => await Finish(call)).Throws<OperationCanceledException>();
            await Finish(Controls.Find());

            await Assert.That(Results).IsEmpty();
        }
    }
}
