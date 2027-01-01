namespace Tests.Viewer
{
    /// <summary>Check for allocations of the UI thread.</summary>
    internal static class RepeatedFrame
    {
        /// <summary>Number of frames before the first measurement, and in each measurement.</summary>
        private const int FrameCount = 5;

        /// <summary>Number of measurements, of which one without an allocation is enough.</summary>
        private const int MaxAttempts = 5;

        /// <summary>Repeats a frame, and fails when the managed memory of the calling thread grows each time.</summary>
        /// <param name="runFrame">Runs the frame.</param>
        /// <param name="name">Content of the frame for the message.</param>
        public static void AllocatesNothing(Action runFrame, string name = "the window")
        {
            // The first frames create controls and pictures, and compile methods
            RunFrames(runFrame);

            var allocated = 0L;

            // A collection by a parallel test counts the unused rest of an allocation buffer as allocated
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                RunFrames(runFrame);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                if (allocated == 0)
                {
                    return;
                }
            }

            Fail.Test($"{FrameCount} repeated frames of {name} allocated {allocated} bytes");
        }

        private static void RunFrames(Action runFrame)
        {
            for (var i = 0; i < FrameCount; i++)
            {
                runFrame();
            }
        }
    }
}
