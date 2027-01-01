using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Channels;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Welcome;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.TextureDecoders;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App;

internal static class Program
{
    /// <summary>Title by which <see cref="SecondStart"/> finds the running app. Tests and agents with a settings folder never reach the app of the user.</summary>
    private static string FileWindowTitle => "Source2Viewer_IPC" + Settings.FolderOverride;

    // TODO: Install and uninstall the app on Linux once it is packaged there
    [SupportedOSPlatformGuard("windows10.0.19041")]
    private static bool CanInstall => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

    [STAThread]
    internal static void Main(string[] args)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            WindowsPlatform.LimitDllFolders();
        }

        // Before anything that needs the settings or a window
        if (args.Length == 3 && args[0] == UpdateInstaller.ElevatedInstallArgument)
        {
            Environment.ExitCode = CanInstall ? UpdateInstaller.InstallElevated(args[1], args[2]) : 1;
            return;
        }

        if (args.Length > 0 && args[0] == AppInstaller.InstallArgument)
        {
            Environment.ExitCode = Install();
            return;
        }

        if (args.Length > 0 && args[0] == AppInstaller.UninstallArgument)
        {
            Environment.ExitCode = Uninstall();
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            // File managers pass addresses
            args = Array.ConvertAll(args, FileUri.ToPath);
        }

        Automation.TakeSwitch(ref args);

        var showsGallery = false;
#if DEBUG
        showsGallery = GalleryView.TakeSwitch(ref args);
#endif

        var canHandOver = args.Length > 0 && !Automation.IsEnabled && !showsGallery;

        if (canHandOver && TryHandOver(args))
        {
            return;
        }

        using var platform = CreatePlatform();
        HandleErrors(platform);

        // Set invariant culture so we have consistent localization (e.g. dots do not get encoded as commas)
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

#pragma warning disable RS0030 // No job can run before the UI thread, and the main thread takes both results
        var loadingSettings = Task.Run(() => LoadSettings(args));
        var creatingFonts = Task.Run(() => CreateFontsAndDecoder(platform));
#pragma warning restore RS0030

        // The driver takes the longest, and SDL needs the main thread
        platform.StartVideo();

        if (!platform.TryCreateSharedContext(out var error))
        {
            FailWithoutOpenGL(platform, error);
        }

        var gameScan = loadingSettings.GetAwaiter().GetResult();
        Theme.Current = Application.GetTheme(platform);

        var platformWindow = platform.CreateMainWindow(AppWindow.FormatTitle(null), MainPage.FirstWindowSize, MainPage.SmallestWindowHeight, Automation.IsEnabled, Settings.GetWindowPlacement());

        var (fonts, textureDecoder) = creatingFonts.GetAwaiter().GetResult();

        var app = new Application(platform, ViewerFactory.CreateAndLoadAsync, Settings.SaveAsync, ConsoleView.CreateTab)
        {
            Fonts = fonts,
            TextureDecoder = textureDecoder,
        };
        HardwareAcceleratedTextureDecoder.Decoder = textureDecoder;

        var window = new AppWindow(app, platformWindow);
        var mainPage = new MainPage(app, window);
        window.BuildContent = mainPage.Build;
        app.Windows.Add(window);
        app.OpenUpdates = mainPage.OpenUpdates;

        platform.AddSystemMenuItems(platformWindow, mainPage.SystemMenuItems);

        var uiThread = new UiThread(app);
        uiThread.FrameEnded += mainPage.OnFrameEnded;

        // Before anything that can show an error, which may start a check too
        app.UiQueue.Post(() => UpdateChecker.Start(app.UiQueue, app.Jobs, app.SaveSettings));
#if DEBUG
        if (showsGallery)
        {
            app.UiQueue.Post(() => GalleryView.Open(app));
        }

        app.ShaderWatcher.Start();
        StartAutomationServer(app, uiThread);
#endif
        var onlyValidatesShaders = false;
#if DEBUG
        if (args is [ShaderValidation.Argument, ..])
        {
            onlyValidatesShaders = true;
            app.UiQueue.Post(() => ShaderValidation.StartAndClose(app));
        }
#endif
        if (!onlyValidatesShaders)
        {
            app.UiQueue.Post(() => mainPage.OpenFirstTabs(args, gameScan));
        }

        app.UiQueue.Post(app.UpdateTabsWithGames);

        // Without updates, as on Linux, only the user can have made files with these names
        if (OperatingSystem.IsWindows())
        {
            app.UiQueue.Post(() => UpdateJobs.StartCleanup(app));
        }

        app.UiQueue.Post(() => StartInstallation(app));

        // An app that closes by itself takes no files
        if (!Automation.IsEnabled && !onlyValidatesShaders)
        {
            app.UiQueue.Post(app.TakeFiles);
        }

        // Last, because Automation.Fail needs the error output of the process
        Log.TakeConsoleOutput();

        uiThread.Start();
        platform.RunLoop();

        var haveViewsClosed = uiThread.Join();

        if (app.Closing.RestartPath is { } restartPath)
        {
            Restart(platform, restartPath);
        }

        if (!haveViewsClosed)
        {
            // Exit before the platform is disposed, because a stuck viewer still uses a window and OpenGL context
            Environment.Exit(0);
        }
    }

    /// <summary>Loads the settings, then starts to parse the icons and to search for the games.</summary>
    /// <param name="files">Files of the command line.</param>
    /// <returns>Running search for the games, or null when the start needs none.</returns>
    private static ChannelReader<ExplorerGame>? LoadSettings(string[] files)
    {
        Settings.Load();
        _ = InstalledSteamGames.FindAsync();
        AppIcons.StartParsing();

        return MainPage.ListsGamesAtStart(files) ? GameScan.Start() : null;
    }

    private static (Fonts Fonts, GLTextureDecoder TextureDecoder) CreateFontsAndDecoder(SdlPlatform platform)
    {
        var fonts = new Fonts();
        GraphMetrics.SetTypeface(fonts.RegularTypeface, SKFontManager.Default.MatchCharacter);

        return (fonts, new GLTextureDecoder(platform));
    }

    /// <summary>Installs the app without a window or message, as winget does.</summary>
    /// <returns>Exit code of the process, zero on success and the HRESULT of the error otherwise.</returns>
    private static int Install()
    {
        if (!CanInstall)
        {
            return 1;
        }

        try
        {
            AppInstaller.InstallForUser();
            return 0;
        }
        catch (Exception e)
        {
            return e.HResult;
        }
    }

    /// <summary>Uninstalls the app without a question. Only an error shows a box.</summary>
    /// <returns>Exit code of the process, zero on success and one otherwise.</returns>
    private static int Uninstall()
    {
        if (!CanInstall)
        {
            return 1;
        }

        string error;

        try
        {
            if (AppInstaller.UninstallForUser(SecondStart.IsAppRunning(FileWindowTitle)))
            {
                return 0;
            }

            error = $"Close all {AppInfo.Name} windows and try again.";
        }
        catch (Exception e)
        {
            error = e.Message;
        }

        using var platform = CreatePlatform();
        platform.ShowErrorBox($"Uninstall {AppInfo.Name}", error, goesOn: false, "OK");
        return 1;
    }

    /// <summary>Offers to install the running executable. The installed copy updates the uninstall entry instead. UI thread only.</summary>
    private static void StartInstallation(Application app)
    {
        if (!CanInstall)
        {
            return;
        }

        if (AppInstaller.IsInstalledCopyOfUser)
        {
            UpdateJobs.StartEntryRefresh(app);
            return;
        }

        app.Installation = new AppInstallation(app, AppInstaller.InstallForUser, AppInstaller.ReadReplacedVersion);
        app.Installation.UpdateButtonText();
    }

    /// <summary>Hands the arguments over to a running app.</summary>
    /// <returns>False when no app takes them.</returns>
    private static bool TryHandOver(string[] args)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            return SecondStart.TryHandOver(FileWindowTitle, args);
        }

        return LinuxSecondStart.TryHandOver(Settings.SettingsFolder, args);
    }

    private static SdlPlatform CreatePlatform()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            return new WindowsPlatform(Settings.SkipOutsideChange)
            {
                SkipsOutsideChanges = Settings.SkipsOutsideChanges,
                FileWindowTitle = FileWindowTitle,
            };
        }

        if (OperatingSystem.IsLinux())
        {
            return new LinuxPlatform(Settings.SkipOutsideChange)
            {
                SkipsOutsideChanges = Settings.SkipsOutsideChanges,
                SocketFolder = Settings.SettingsFolder,
                Icon = AppIcons.Icons["Logo"],
            };
        }

        throw new PlatformNotSupportedException();
    }

    /// <summary>Starts an executable without arguments.</summary>
    private static void Restart(SdlPlatform platform, string exePath)
    {
        try
        {
            platform.OpenWithDefaultApp(exePath);
        }
        catch (Win32Exception e)
        {
            Log.Error(nameof(Program), $"Failed to restart: {e.Message}");
        }
    }

    private static void HandleErrors(SdlPlatform platform)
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
    private static void FailWithoutOpenGL(SdlPlatform platform, string error)
    {
        var text = $"{AppInfo.Name} requires OpenGL {GLEnvironment.RequiredVersion}.{Environment.NewLine}{error}";
        Log.Error(nameof(Program), text);

        if (Automation.IsEnabled)
        {
            Automation.Fail(text);
        }

        if (platform.ShowErrorBox(AppInfo.Name, text, goesOn: false, "OK") < 0)
        {
#pragma warning disable RS0030 // Nobody sees the log of an app without a window
            Console.Error.WriteLine(text);
#pragma warning restore RS0030
        }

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
