using System.Diagnostics;
using System.Runtime.ExceptionServices;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Shows failed <see cref="Debug.Assert(bool)"/> calls in the error box before
/// fail-fasting the process when no debugger is attached.
/// </summary>
internal sealed class AssertTraceListener(IPlatform platform) : DefaultTraceListener
{
    internal sealed class AssertFailedException : Exception
    {
        public AssertFailedException() { }
        public AssertFailedException(string message) : base(message) { }
        public AssertFailedException(string message, Exception innerException) : base(message, innerException) { }
    }

    public override void Fail(string? message, string? detailMessage)
    {
        if (Debugger.IsAttached)
        {
            Debugger.Break();
            return;
        }

        var text = string.IsNullOrEmpty(message) ? "Assertion failed" : message;

        if (!string.IsNullOrEmpty(detailMessage))
        {
            text += Environment.NewLine + detailMessage;
        }

        var exception = new AssertFailedException(text);

        // An assert can fire in the middle of an animation graph update. Attach the state of the updating graph to the exception.
        if (AnimationGraph.DescribeUpdatingGraph() is { } graphState)
        {
            exception.Data[AnimationGraph.ExceptionDataKey] = graphState;
        }
        ExceptionDispatchInfo.SetRemoteStackTrace(exception, new StackTrace(fNeedFileInfo: true).ToString());

        try
        {
            ErrorReport.ShowError(platform, exception);
        }
        catch
        {
            // The platform may not be able to show anything; fail fast regardless
        }

        Environment.FailFast(text, exception);
    }
}
