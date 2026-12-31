using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App;

internal static class Program
{
    [STAThread]
    internal static void Main(string[] args)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            throw new PlatformNotSupportedException();
        }

        WindowsPlatform.LimitDllFolders();

        // Tests and agents with a settings folder never reach the app of the user
        var fileWindowTitle = "Source2Viewer_IPC" + Settings.FolderOverride;

        Automation.TakeSwitch(ref args);

        var showsGallery = false;
#if DEBUG
        showsGallery = GalleryView.TakeSwitch(ref args);
#endif

        var canHandOver = args.Length > 0 && !Automation.IsEnabled && !showsGallery;

        if (canHandOver && SecondStart.TryHandOver(fileWindowTitle, args))
        {
            return;
        }

        using var platform = new WindowsPlatform(Settings.SkipOutsideChange)
        {
            SkipsOutsideChanges = Settings.SkipsOutsideChanges,
            FileWindowTitle = fileWindowTitle,
        };
        HandleErrors(platform);

        // Set invariant culture so we have consistent localization (e.g. dots do not get encoded as commas)
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        Settings.Load();
        InstalledSteamGames.FindAsync();
        AppIcons.StartParsing();

        platform.StartVideo();
        Theme.Current = Application.GetTheme(platform);

        if (!platform.TryCreateSharedContext(out var error))
        {
            FailWithoutOpenGL(platform, error);
        }

        var platformWindow = platform.CreateMainWindow(AppWindow.FormatTitle(null), MainPage.FirstWindowSize, MainPage.SmallestWindowHeight, Automation.IsEnabled, Settings.GetWindowPlacement());

        var app = new Application(platform, ViewerFactory.CreateAndLoadAsync, Settings.SaveAsync);
        var window = new AppWindow(app, platformWindow);
        var mainPage = new MainPage(app, window);
        window.BuildContent = mainPage.Build;
        app.Windows.Add(window);

        WindowsPlatform.AddSystemMenuItems(platformWindow, mainPage.SystemMenuItems);

        var uiThread = new UiThread(app);
        uiThread.FrameEnded += mainPage.OnFrameEnded;
#if DEBUG
        if (showsGallery)
        {
            app.UiQueue.Post(() => GalleryView.Open(app));
        }

        StartAutomationServer(app, uiThread);
#endif
        app.UiQueue.Post(() => mainPage.OpenFirstTabs(args));
        app.UiQueue.Post(app.UpdateTabsWithGames);

        if (!Automation.IsEnabled)
        {
            app.UiQueue.Post(app.TakeFiles);
        }

        uiThread.Start();
        platform.RunLoop();

        if (!uiThread.Join())
        {
            // Exit before the platform is disposed, because a stuck viewer still uses a window and OpenGL context
            Environment.Exit(0);
        }
    }

    private static void HandleErrors(WindowsPlatform platform)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorReport.ShowErrorBox(platform, (Exception)e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error(nameof(TaskScheduler), e.Exception.ToString());

#if DEBUG
        // Touching Trace.Listeners reroutes Debug.Assert through the listeners,
        // which prevents the default behavior of Environment.FailFast when no debugger is attached
#pragma warning disable RS0030 // Listeners are the only hook for assert failures
        Trace.Listeners.Clear();
        Trace.Listeners.Add(new AssertTraceListener(platform));
#pragma warning restore RS0030
#endif
    }

    /// <summary>Shows the error and ends the process, because the UI needs OpenGL too.</summary>
    [DoesNotReturn]
    private static void FailWithoutOpenGL(WindowsPlatform platform, string error)
    {
        var text = $"{AppInfo.Name} requires OpenGL {GLEnvironment.RequiredVersion}.{Environment.NewLine}{error}";
        Log.Error(nameof(Program), text);

        if (Automation.IsEnabled)
        {
            Automation.Fail(text);
        }

        platform.ShowErrorBox(AppInfo.Name, text, goesOn: false, "OK");
        Environment.Exit(1);
    }

#if DEBUG
    /// <summary>Starts the server when <c>--mcp</c> was given. Requests are answered before the window shows.</summary>
    private static void StartAutomationServer(Application app, UiThread uiThread)
    {
        if (Automation.Port is not { } port)
        {
            return;
        }

        try
        {
            new Mcp.McpServer(app, uiThread, port).Start();
        }
        catch (System.Net.HttpListenerException e)
        {
            Automation.Fail($"Could not listen on port {port}: {e.Message}");
        }
    }
#endif
}
