#if DEBUG
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer.Shaders;

namespace ValveResourceFormat.App.Shell;

/// <summary>Compiles all shaders of the renderer, to find mistakes in them.</summary>
internal static class ShaderValidation
{
    /// <summary>First argument of a start that only validates the shaders.</summary>
    public const string Argument = "validate_shaders";

    /// <summary>Starts the task. The first shader that fails ends it with an error.</summary>
    public static AppTask Start(Application app)
        => app.StartTask("Compiling shaders…", path: null, context: null, (task, job) => job.RunLong(() => Validate(app.Platform, task.Progress)), canCancel: false);

    /// <summary>Starts the task, and closes the app at the end, whether or not a shader has failed.</summary>
    public static void StartAndClose(Application app)
    {
        var task = Start(app);

        app.Jobs.Start("Close after the shaders", async job =>
        {
            await job.Wait(task.Job.Ended);
            app.Closing.RequestClose();
        });
    }

    private static void Validate(IPlatform platform, IProgress<string> progress)
    {
        var window = platform.CreateContextWindow().GetAwaiter().GetResult();

        try
        {
            platform.MakeCurrent(window);
            ShaderLoader.ValidateShaders(progress, new GuiLoggerAdapter(nameof(ShaderValidation)));
        }
        finally
        {
            platform.ReleaseContext();
            platform.DestroyWindow(window);
        }
    }
}
#endif
