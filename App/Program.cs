using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    public static string ProductVersion { get; private set; } = string.Empty;
    public static string DisplayVersion { get; private set; } = string.Empty;
    /// <summary>The numeric part of <see cref="ProductVersion"/>, without the git commit.</summary>
    public static Version Version { get; private set; } = new();

    [STAThread]
    internal static void Main(string[] args)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            throw new PlatformNotSupportedException();
        }

        WindowsPlatform.LimitDllFolders();

        using var platform = new WindowsPlatform(Settings.SkipOutsideChange) { KeepsCopiedText = Settings.SkipsOutsideChanges };
        HandleErrors(platform);

        LoadVersion();

        // Set invariant culture so we have consistent localization (e.g. dots do not get encoded as commas)
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        Automation.TakeSwitch(ref args);

        Settings.Load();
        AppIcons.StartParsing();

        WindowsPlatform.StartVideo();
        Theme.Current = GetTheme();

        if (!platform.TryCreateSharedContext(out var error))
        {
            FailWithoutOpenGL(platform, error);
        }

        var platformWindow = platform.CreateMainWindow(AppWindow.FormatTitle(null), new Size(765, 464), MainPage.SmallestWindowHeight, Automation.IsEnabled);

        var app = new Application(platform, ViewerFactory.CreateAndLoadAsync);
        var window = new AppWindow(app, platformWindow);
        window.BuildContent = new MainPage(app, window).Build;
        app.Windows.Add(window);

        var uiThread = new UiThread(app);
#if DEBUG
        if (GalleryView.TakeSwitch(ref args))
        {
            app.UiQueue.Post(_ => GalleryView.Open(app), null);
        }

        StartAutomationServer(app, uiThread);
#endif
        app.UiQueue.Post(_ => app.OpenCommandLineArgFiles(args), null);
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
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ErrorReport.ShowError(platform, (Exception)e.ExceptionObject);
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

    /// <summary>Gets the theme from the settings, where an unknown number counts as <see cref="AppTheme.System"/>.</summary>
    private static Theme GetTheme() => (AppTheme)Settings.Config.Theme switch
    {
        AppTheme.Light => Theme.Light,
        AppTheme.Dark => Theme.Dark,
        _ => WindowsPlatform.IsSystemDark() ? Theme.Dark : Theme.Light,
    };

    /// <summary>Shows the error and ends the process, because the UI needs OpenGL too.</summary>
    [DoesNotReturn]
    private static void FailWithoutOpenGL(WindowsPlatform platform, string error)
    {
        var text = $"Source 2 Viewer requires OpenGL {GLEnvironment.RequiredVersion}.{Environment.NewLine}{error}";
        Log.Error(nameof(Program), text);

        if (Automation.IsEnabled)
        {
            Automation.Fail(text);
        }

        platform.ShowErrorBox("Source 2 Viewer", text, "OK");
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

    private static void LoadVersion()
    {
        Assembly? entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly is not null)
        {
            var attrs = entryAssembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            if (attrs is not null && attrs.Length > 0)
            {
                ProductVersion = ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion;
            }
        }

        if (ProductVersion.Length == 0)
        {
            throw new InvalidDataException("Failed to find version number");
        }

        var versionPlus = ProductVersion.IndexOf('+', StringComparison.Ordinal);
        var numericVersion = versionPlus < 0 ? ProductVersion : ProductVersion[..versionPlus];

        Version = new Version(numericVersion);
        DisplayVersion = FormatDisplayVersion(ProductVersion);
    }

    private static string FormatDisplayVersion(string version)
    {
        var versionPlus = version.IndexOf('+', StringComparison.Ordinal);

        if (versionPlus < 0)
        {
            return version;
        }

        var commit = version.AsSpan(versionPlus + 1);

        if (commit.Length > 9)
        {
            commit = commit[..9];
        }

        return string.Concat(version.AsSpan(0, versionPlus), " ", commit);
    }
}
