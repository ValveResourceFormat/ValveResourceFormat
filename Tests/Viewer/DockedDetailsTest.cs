using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the details beside a map, with a button in place of the picture.</summary>
    public sealed class DockedDetailsTest : IDisposable
    {
        private const int WindowWidth = 800;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(WindowWidth, 500));
        private readonly EntityLump.Entity Entity = TestEntity.Create("prop_door", "door");
        private readonly DockedDetails Details;

        private bool IsOpen => TestApp.Content.Describe().Exists(static entry => entry is { Name: "Entity details", Role: Role.TabList });

        /// <summary>Names in the table "Properties".</summary>
        private string Properties
        {
            get
            {
                var table = TestApp.FindEntry("Properties", Role.Table);
                return string.Join(' ', table.GetRows(0, table.Total).Select(static row => row.Text));
            }
        }

        public DockedDetailsTest()
        {
            Entity.Connections = [TestEntity.Connect(Entity, "OnOpen", "light", "TurnOn")];
            TestApp.ShowMainPage();

            var tab = TestApp.CreateTab("Map", (tab, _) => Task.FromResult<View>(new TestView(tab, Build)));
            Details = new DockedDetails(tab, static _ => { }, simulation: null);
            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
        }

        public void Dispose() => TestApp.Dispose();

        private void Build(Ui ui)
        {
            using (ui.Split(panelSide: PanelSide.Right))
            {
                Details.Build(ui);

                using (ui.SplitRest())
                {
                    ui.NextIsMain();
                    ui.Button("Picture");
                }
            }
        }

        private void Show(EntityLump.Entity? entity, bool opens)
        {
            var description = new ObjectDescription("Title", entity, [Entity], static () => [new EntityProperty("First", ""), new EntityProperty("Last", "")]);
            TestApp.Run(() => Details.Show(description, opens));
            TestApp.WaitForJobs();
        }

        [Test]
        public async Task OnlyADoubleClickOpensThePanelAndTakesTheFocus()
        {
            TestApp.Focus("Picture");
            Show(Entity, opens: false);
            await Assert.That(IsOpen).IsFalse();

            Show(Entity, opens: true);
            await Assert.That(Properties).IsEqualTo("classname targetname First Last");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Properties");

            // Going back to the first tab doesn't move the focus into the panel
            TestApp.Input.Click(TestApp.FindEntry("Outputs", Role.Tab).Control);
            TestApp.RunFrame();
            TestApp.Focus("Picture");
            Show(entity: null, opens: false);
            await Assert.That(Properties).IsEqualTo("First Last");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Picture");
        }

        [Test]
        public async Task EscapeInThePanelReturnsTheFocusToThePicture()
        {
            Show(Entity, opens: true);
            TestApp.Focus("Picture");
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(IsOpen).IsTrue();

            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Properties", Role.Table), ControlAction.Focus));
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE, SDL_Keymod.SDL_KMOD_LSHIFT);
            await Assert.That(IsOpen).IsTrue();

            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(IsOpen).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Picture");
        }

        [Test]
        public async Task PanelStartsWithHalfOfTheWidthAndKeepsTheOneOfTheUser()
        {
            Show(Entity, opens: true);
            var splitter = TestApp.FindEntry("Entity details", Role.Separator);
            await Assert.That(splitter.Control.Place.X).IsBetween(WindowWidth / 2 - 10, WindowWidth / 2);

            TestApp.Run(() => TestApp.Content.Act(splitter, ControlAction.Set, "0.25"));
            TestApp.Click("Entity details Close");
            await Assert.That(IsOpen).IsFalse();

            Show(Entity, opens: true);
            await Assert.That(TestApp.FindEntry("Entity details", Role.Separator).Control.Place.X).IsEqualTo(WindowWidth / 4);
        }
    }
}
