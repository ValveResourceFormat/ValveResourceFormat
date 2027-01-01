using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the entity list with its filters, and of the entity that the details show.</summary>
    public sealed class EntityViewTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1000, 700));

        private EntityLump.Entity[] Entities =
        [
            TestEntity.Create("relay", "b", ("origin", KVObject.Array([1.5, -8.0])), ("enabled", true), ("parentname", "A")),
            TestEntity.Create("Light", "a", ("model", ""), ("enabled", "true")),
            TestEntity.Create("light", "", ("note", "True story")),
            TestEntity.Create("relay", "A", ("origin", "1.5 -8.0")),
        ];

        /// <summary>Name of the entity for the details, and all rows. A selected row is in brackets, and the focused one has a star.</summary>
        private string Shown
        {
            get
            {
                var view = (EntityView)TestApp.App.ActiveTab.View!;
                var list = TestApp.FindEntry("Entity List", Role.Table);
                return $"{view.DetailedEntity?.TargetName ?? "none"}: {string.Join(' ', list.GetRows(0, list.Total).Select(Describe))}";
            }
        }

        public EntityViewTest()
        {
            Entities[3].Connections = [TestEntity.Connect(Entities[3], "OnTrigger", "door_*", "Open"), TestEntity.Connect(Entities[3], "OnFail", "a*", "Enable")];
            TestApp.ShowMainPage();

            var tab = new Tab(TestApp.App, "Entities", AppIcons.Icons["File"], (tab, _) => Task.FromResult<View>(new EntityView(tab, () => Entities)))
            {
                Context = new VrfGuiContext("test.vents_c", null),
            };

            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.RunUntil(() => tab.View != null);
            Wait();
        }

        public void Dispose() => TestApp.Dispose();

        private static string Describe(RowEntry row)
        {
            var text = $"{row.Text}/{row.Cells[0]}";
            text = row.IsSelected ? $"[{text}]" : text;
            return row.IsFocused ? $"*{text}" : text;
        }

        private void Wait()
        {
            TestApp.RunFrame();
            TestApp.RunUntil(() => TestApp.App.ActiveTab.Jobs.IsIdle);
            TestApp.RunFrame();
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            Wait();
        }

        /// <summary>Sorts a table by the column "Name", which the list and the details have.</summary>
        private void ClickNameHeader(string table)
        {
            var header = TestApp.FindEntry(table, Role.Group).Control;
            TestApp.Input.Click(TestApp.Content.Describe().Single(entry => entry.Name == "Name" && entry.Control is TableHeaderCell cell && cell.Header == header).Control);
            Wait();
        }

        /// <summary>Rows of a table with bars between the cells.</summary>
        private string GetRows(string table)
        {
            var list = TestApp.FindEntry(table, Role.Table);
            return string.Join(' ', list.GetRows(0, list.Total).Select(static row => string.Join('|', row.Cells.Prepend(row.Text))));
        }

        /// <summary>Follows the link in a row of the details.</summary>
        private void OpenLink(string table, int row)
        {
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry(table, Role.Table), ControlAction.Open, row: row));
            Wait();
        }

        private void ReplaceEntities(EntityLump.Entity[] entities)
        {
            TestApp.Run(() => Entities = entities);
            Wait();
        }

        private void TypeClassFilter(string text)
        {
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Class", Role.TextField), ControlAction.Focus));
            TestApp.Input.TypeText(text);
            Wait();
        }

        /// <summary>Selects a row of the entity list, and leaves the focus where it is.</summary>
        private void SelectEntity(int row)
        {
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Entity List", Role.Table), ControlAction.Select, row: row));
            Wait();
        }

        [Test]
        public async Task DetailsShowWhatIsConnectedToTheEntity()
        {
            SelectEntity(2);
            await Assert.That(GetRows("Properties")).IsEqualTo("classname|relay targetname|A origin|1.5 -8.0");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Entity List");

            TestApp.Click("Inputs");
            await Assert.That(GetRows("Inputs")).IsEqualTo("A|OnFail|Enable||0|Infinite");
            TestApp.Input.Click(TestApp.FindEntry("References", Role.Tab).Control);
            TestApp.RunFrame();
            await Assert.That(GetRows("References")).IsEqualTo("b|relay|parentname|A");

            // The focused table goes away, and the first one gets the focus
            SelectEntity(0);
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Name == "References")).IsFalse();
            await Assert.That(TestApp.FindEntry("Properties", Role.Table).IsFocused).IsTrue();

            // The next entity has the order of the file again
            ClickNameHeader("Properties");
            ClickNameHeader("Properties");
            await Assert.That(GetRows("Properties")).IsEqualTo("targetname| note|True story classname|light");
            SelectEntity(1);
            await Assert.That(GetRows("Properties")).IsEqualTo("classname|Light targetname|a model| enabled|true");
        }

        [Test]
        public async Task DetailsFollowTheTopmostSelectedRow()
        {
            // The first row has the focus, and nothing is selected
            await Assert.That(Shown).IsEqualTo(": *light/ Light/a relay/A relay/b");

            PressKey(SDL_Keycode.SDLK_END);
            PressKey(SDL_Keycode.SDLK_UP, SDL_Keymod.SDL_KMOD_LSHIFT);
            await Assert.That(Shown).IsEqualTo("A: light/ Light/a *[relay/A] [relay/b]");

            // The other order has another row on top
            ClickNameHeader("Entity List");
            ClickNameHeader("Entity List");
            await Assert.That(Shown).IsEqualTo("b: [relay/b] Light/a *[relay/A] light/");

            // Enter selects only the focused row
            PressKey(SDL_Keycode.SDLK_DOWN, SDL_Keymod.SDL_KMOD_LSHIFT);
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Shown).IsEqualTo(": relay/b Light/a relay/A *[light/]");
        }

        [Test]
        public async Task LinksSelectTheEntitiesAlsoWhenAFilterHidesThem()
        {
            // The names "a" and "A" are the same for "parentname" and for "a*"
            SelectEntity(3);
            OpenLink("Properties", 4);
            await Assert.That(Shown).IsEqualTo("a: light/ *[Light/a] [relay/A] relay/b");

            TypeClassFilter("li");
            TestApp.Click("Inputs");
            OpenLink("Inputs", 0);
            await Assert.That(Shown).IsEqualTo("A: light/ *Light/a");
        }

        [Test]
        public async Task OtherEntitiesKeepTheFilterAndTheDetails()
        {
            TypeClassFilter("re");
            SelectEntity(1);

            // A map that plays has added an entity
            ReplaceEntities([.. Entities, TestEntity.Create("relay", "C")]);
            await Assert.That(Shown).IsEqualTo("b: relay/A *[relay/b] relay/C");

            // Play and Stop replace all entities
            ReplaceEntities([TestEntity.Create("relay", "b"), TestEntity.Create("relay", "A"), TestEntity.Create("relay", "C"), TestEntity.Create("light", "")]);
            await Assert.That(Shown).IsEqualTo("b: relay/A *relay/b relay/C");
        }

        [Test]
        public async Task FilterKeepsTheSelectedRowsAndTheFocusInTheField()
        {
            PressKey(SDL_Keycode.SDLK_END);
            TypeClassFilter("re");
            await Assert.That(Shown).IsEqualTo("b: relay/A *[relay/b]");

            // Without a selected row, the first one shows
            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            TestApp.Input.TypeText("li");
            Wait();
            await Assert.That(Shown).IsEqualTo(": *light/ Light/a");

            TestApp.Input.TypeText("x");
            Wait();
            await Assert.That(Shown).IsEqualTo("none: ");
            await Assert.That(TestApp.FindEntry("Entity List", Role.Table).Value).IsEqualTo("No results");
            await Assert.That(TestApp.FindEntry("Class", Role.TextField).IsFocused).IsTrue();
        }

        [Test]
        [Arguments("", "-8.0", false, "b A")]
        [Arguments("ORIGIN", "[ 1.5, -8.0 ]", true, "b")]
        [Arguments("", "true", false, "b a -")]
        [Arguments("", "true", true, "b a")]
        [Arguments("", "TRUE", true, "")]
        [Arguments("mod", "", true, "a")]
        [Arguments("model", "true", false, "")]
        public async Task ValueSearchesTheTextOfTheSameProperty(string key, string value, bool matchesWholeValue, string expected)
        {
            var filter = new EntityFilter { Key = key, Value = value, MatchesWholeValue = matchesWholeValue };
            await Assert.That(Find(filter)).IsEqualTo(expected);
        }

        [Test]
        [Arguments("trigger", "door", "", "A")]
        [Arguments("", "door_1", "", "")]
        [Arguments("OnTrigger", "", "Enable", "")]
        public async Task OneConnectionMatchesAllFields(string output, string target, string input, string expected)
        {
            var filter = new EntityFilter { Output = output, Target = target, Input = input };
            await Assert.That(Find(filter)).IsEqualTo(expected);
        }

        /// <summary>Names of the entities that match, with a dash for an empty one.</summary>
        private string Find(EntityFilter filter)
            => string.Join(' ', filter.Find(Entities, CancellationToken.None).Select(static entity => entity.TargetName is "" ? "-" : entity.TargetName));
    }
}
