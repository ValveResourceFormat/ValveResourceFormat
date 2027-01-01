using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Viewers;

namespace Tests.Viewer
{
    /// <summary>Tests of the animations that a model offers.</summary>
    public class AnimationListTest
    {
        /// <summary>Texts of the list, with brackets around headers.</summary>
        private static string Describe(AnimationList list)
            => string.Join('|', list.Texts.Select((text, index) => list.Headers.Contains(index) ? $"[{text}]" : text));

        [Test]
        public async Task SortsByFolderAndFullNameWithUngroupedLast()
        {
            string[] animations = ["walk", "anims/world/idle.vnmclip", "Aim_b", "aim_a", "anims/hands/idle.vnmclip", "flinch"];
            var list = new AnimationList([], animations, new Dictionary<string, string> { ["flinch"] = "Hurt" });

            await Assert.That(Describe(list)).IsEqualTo("(6 animations available)|[anims/hands]|idle|[anims/world]|idle|[Hurt]|flinch|[Ungrouped]|aim_a|Aim_b|walk");

            // The texts are the same, and only the full names differ
            await Assert.That(list.IndexOf("anims/hands/idle.vnmclip")).IsEqualTo(2);
            await Assert.That(list.IndexOf("anims/world/idle.vnmclip")).IsEqualTo(4);
            await Assert.That(list.GetAnimation(4)).IsEqualTo("anims/world/idle.vnmclip");

            await Assert.That(list.IndexOf("AIM_A")).IsEqualTo(8);
            await Assert.That(list.IndexOf("idle")).IsEqualTo(0);
        }

        [Test]
        public async Task GraphsComeFirst()
        {
            var folders = new Dictionary<string, string>();
            var list = new AnimationList(["worldmodel", "idle"], ["idle"], folders);

            await Assert.That(Describe(list)).IsEqualTo("(1 animation available)|[Animation Graphs]|worldmodel|idle|[Ungrouped]|idle");

            await Assert.That(list.GetGraph(0)).IsNull();
            await Assert.That(list.GetGraph(3)).IsEqualTo(1);
            await Assert.That(list.GetGraph(5)).IsNull();

            // Only the index tells the graph from the animation with the same text
            await Assert.That(list.GetAnimation(3)).IsNull();
            await Assert.That(list.GetAnimation(5)).IsEqualTo("idle");
            await Assert.That(list.IndexOf("idle")).IsEqualTo(5);
            await Assert.That(list.IndexOf("worldmodel")).IsEqualTo(0);

            await Assert.That(Describe(new AnimationList(["chicken"], [], folders))).IsEqualTo("(bind pose)|[Animation Graphs]|chicken");
        }
    }
}
