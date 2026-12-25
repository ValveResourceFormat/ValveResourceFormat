using System;
using System.Threading.Tasks;
using ValveResourceFormat.Renderer;

namespace Tests.Renderer
{
    public class CollisionGroupTest
    {
        [Test]
        public async Task ConvertsFromName()
        {
#pragma warning disable CS0618 // The conversion is obsolete
            CollisionGroup group = "player";

            await Assert.That(group).IsSameReferenceAs(CollisionGroup.Player);
            await Assert.That(() => { group = "playr"; }).Throws<ArgumentException>();
#pragma warning restore CS0618
        }
    }
}
