using System.Collections;
using System.Threading.Tasks;
using ValveResourceFormat.Blocks;

namespace Tests.Particles
{
    public class ParticleSnapshotTest
    {
        [Test]
        public async Task ParticleCountFitsTheShortestAttribute()
        {
            var snapshot = ParticleSnapshot.Create(0, new Dictionary<(string Name, string Type), IEnumerable>
            {
                [("position", "vector")] = new Vector3[4],
                [("radius", "float")] = new float[3],
            });

            snapshot.SetParticleCount(3);

            await Assert.That(snapshot.NumParticles).IsEqualTo(3u);
            await Assert.That(() => snapshot.SetParticleCount(4)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(snapshot.NumParticles).IsEqualTo(3u);
        }
    }
}
