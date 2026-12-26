namespace Tests.Viewer
{
    /// <summary>Check for allocations of the UI thread.</summary>
    internal static class RepeatedFrame
    {
        /// <summary>Number of frames before the measurement, and again during the measurement.</summary>
        private const int FrameCount = 5;

        /// <summary>Repeats a frame, and fails when the managed memory of the calling thread grows.</summary>
        public static void AllocatesNothing(Action runFrame)
        {
            // The first frames create controls and pictures, and compile methods
            for (var i = 0; i < FrameCount; i++)
            {
                runFrame();
            }

            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < FrameCount; i++)
            {
                runFrame();
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            if (allocated > 0)
            {
                Fail.Test($"{FrameCount} repeated frames allocated {allocated} bytes");
            }
        }
    }
}
