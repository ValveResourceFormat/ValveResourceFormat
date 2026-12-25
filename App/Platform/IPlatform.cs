namespace Source2Viewer.Platform;

/// <summary>
/// All calls of SDL and the operating system, from any thread. Those that have to run on the main thread are posted
/// to it, and no method waits for them.
/// </summary>
internal interface IPlatform
{
    void ShowWindow(PlatformWindow window);

    void HideWindow(PlatformWindow window);

    /// <summary>Ends the loop of the main thread, after all calls that were posted to it before.</summary>
    void Quit();

    /// <summary>Makes the OpenGL context of the window current on the calling thread.</summary>
    void MakeCurrent(PlatformWindow window);

    /// <summary>Leaves the calling thread without an OpenGL context.</summary>
    void ReleaseContext();

    /// <summary>Finds a function of OpenGL, or returns 0. A context has to be current.</summary>
    nint GetGLFunction(string name);

    /// <summary>Presents the back buffer of the window that is current on the calling thread, without waiting for the display.</summary>
    void SwapBuffers(PlatformWindow window);

    /// <summary>Blocks the calling thread for this time, more exactly than <see cref="System.Threading.Thread.Sleep(TimeSpan)"/>.</summary>
    void Delay(TimeSpan time);
}
