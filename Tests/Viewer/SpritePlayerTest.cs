using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Base;
using static ValveResourceFormat.ResourceTypes.Texture;

namespace Tests.Viewer
{
    /// <summary>Tests of the frames that a sprite sheet shows, with given times in place of the real one.</summary>
    public sealed class SpritePlayerTest
    {
        /// <summary>Queue in place of both threads.</summary>
        private readonly ThreadQueue Queue = new();
        private readonly ViewerValues Values;

        public SpritePlayerTest()
        {
            Values = new ViewerValues(Queue, Queue);
        }

        /// <summary>Creates a player with one sequence, of which one pass takes a second.</summary>
        /// <param name="times">Time of each frame in the file, separated by spaces.</param>
        private SpritePlayer Create(string times)
        {
            var frames = times.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(static time => new SpritesheetData.Sequence.Frame { DisplayTime = float.Parse(time, CultureInfo.InvariantCulture) })
                .ToArray();
            var sequence = new SpritesheetData.Sequence { Frames = frames, TotalTime = frames.Sum(static frame => frame.DisplayTime) };

            return new SpritePlayer(new SpritesheetData { Sequences = [sequence] }, Values, static () => { });
        }

        /// <summary>Wakes the player for each change, as the viewer thread does.</summary>
        /// <returns>Index of each new frame with the time before in hundredths of a second. At most four, or "end" when nothing changes any more.</returns>
        private string Play(SpritePlayer player)
        {
            // The choices before don't wait for the time
            Queue.RunPending();
            player.Update(0);

            var changes = new List<string>();

            while (changes.Count < 4)
            {
                if (player.TimeUntilChange is not { } time)
                {
                    changes.Add("end");
                    break;
                }

                // A thread wakes a bit later than asked
                player.Update((float)time.TotalSeconds + 0.0001f);
                Values.Publish();
                Queue.RunPending();
                changes.Add(string.Create(CultureInfo.InvariantCulture, $"{time.TotalSeconds * 100:0}>{player.Frame.Value}"));
            }

            return string.Join(' ', changes);
        }

        [Test]
        [Arguments("1 3", true, "25>1 75>0 25>1 75>0")]
        [Arguments("1 3", false, "25>1 end")]
        [Arguments("1 1 0", true, "50>1 50>0 50>1 50>0")]
        [Arguments("1 1 0", false, "50>1 50>2 end")]
        [Arguments("0 1 1", false, "50>2 end")]
        [Arguments("1 0", true, "end")]
        [Arguments("1", true, "end")]
        [Arguments("", true, "end")]
        public async Task FramesShowForTheirTime(string times, bool isLooping, string expected)
        {
            var player = Create(times);
            player.Loops.Set(isLooping);
            await Assert.That(Play(player)).IsEqualTo(expected);
        }

        [Test]
        public async Task PlaysFromTheStartOfAChosenFrame()
        {
            var player = Create("1 1 2");
            player.Loops.Set(false);
            await Assert.That(Play(player)).IsEqualTo("25>1 25>2 end");

            player.Frame.SetHeld(true);
            player.Frame.Set(1);
            await Assert.That(Play(player)).IsEqualTo("end");

            player.Frame.SetHeld(false);
            await Assert.That(Play(player)).IsEqualTo("25>2 end");

            player.Loops.Set(true);
            player.Speed.Set(new SpriteSpeed(Part: 0.25f, IsInFrames: true));
            await Assert.That(Play(player)).IsEqualTo("7>1 7>2 13>0 7>1");
        }
    }
}
