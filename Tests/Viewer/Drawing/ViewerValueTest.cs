using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    /// <summary>Tests of values that pass between a viewer and the UI, with the queues of both threads run by hand.</summary>
    public class ViewerValueTest
    {
        private const int Limit = 100;

        private readonly ThreadQueue UiQueue = new();
        private readonly ThreadQueue ViewerQueue = new();
        private readonly ViewerValues Values;
        private readonly ViewerValue<int> Number;

        /// <summary>Number of the viewer.</summary>
        private int Current = 1;

        public ViewerValueTest()
        {
            Values = new ViewerValues(UiQueue, ViewerQueue);
            Number = Values.Add(() => Current, Change, hold: null);
        }

        private void Change(int value)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Current = Math.Min(value, Limit);
        }

        [Test]
        public async Task ChoiceStaysUntilASlowViewerHasAppliedTheLastOne()
        {
            Values.Publish();
            Number.Set(2);
            Number.Set(3);

            // The copy from before both choices arrives late
            UiQueue.RunPending();
            await Assert.That(Number.Value).IsEqualTo(3);

            ViewerQueue.RunPending();
            Values.Publish();
            Number.Set(4);

            // So does the copy with only the first two
            UiQueue.RunPending();
            await Assert.That(Number.Value).IsEqualTo(4);

            ViewerQueue.RunPending();
            Values.Publish();
            Change(5);
            UiQueue.RunPending();
            await Assert.That(Number.Value).IsEqualTo(4);

            Values.Publish();
            UiQueue.RunPending();
            await Assert.That(Number.Value).IsEqualTo(5);

            Values.Publish();
            await Assert.That(UiQueue.RunPending()).IsFalse();
        }

        [Test]
        [Arguments(Limit + 1, Limit)]
        [Arguments(-1, 1)]
        public async Task ChoiceThatTheViewerLimitsOrRefusesShowsTheValueOfTheViewer(int choice, int expected)
        {
            Number.Set(choice);

            try
            {
                ViewerQueue.RunPending();
            }
            catch (ArgumentOutOfRangeException)
            {
                // The viewer reports the error, and goes on
            }

            Values.Publish();
            UiQueue.RunPending();
            await Assert.That(Number.Value).IsEqualTo(expected);
        }
    }
}
