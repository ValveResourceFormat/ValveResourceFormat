using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace ValveResourceFormat.UI.Base;

/// <summary>All lines logged since the app started. Can be used from any thread.</summary>
public static class Log
{
    public enum Category
    {
        DEBUG,
        INFO,
        WARN,
        ERROR,
    }

    /// <summary>A message in the log.</summary>
    /// <param name="Time">Local time at which the line was logged.</param>
    /// <param name="Category">Severity of the line.</param>
    /// <param name="Component">Source of the line, usually the name of the class that logs.</param>
    /// <param name="Message">Text of the line, which can have line breaks.</param>
    public readonly record struct Line(DateTime Time, Category Category, string Component, string Message);

    /// <summary>Largest number of lines that <see cref="RemoveOld"/> keeps in memory, for automation.</summary>
    public const int KeptLines = 20_000;

    private static readonly Lock LinesLock = new();
    private static readonly List<Line> Lines = [];

    /// <summary>Number of lines that <see cref="RemoveOld"/> has removed, which is also the number of the first one in <see cref="Lines"/>.</summary>
    private static int RemovedCount;

    /// <summary>Standard output from before <see cref="TakeConsoleOutput"/>, or null until then.</summary>
    private static TextWriter? StandardOutput;

    /// <summary>Callback of <see cref="NotifyAt"/> for the next line, or null.</summary>
    private static Action? LineAdded;

    /// <summary>Number of lines logged so far, which is also the number of the next line.</summary>
    public static int Count
    {
        get
        {
            lock (LinesLock)
            {
                return RemovedCount + Lines.Count;
            }
        }
    }

    public static void Debug(string component, string message)
    {
        Add(Category.DEBUG, component, message);

#if DEBUG
#pragma warning disable RS0030 // Mirrors debug lines to the debugger output
        System.Diagnostics.Debug.WriteLine($"[{component}] {message}");
#pragma warning restore RS0030
#endif
    }

    public static void Info(string component, string message) => Add(Category.INFO, component, message);

    public static void Warn(string component, string message) => Add(Category.WARN, component, message);

    public static void Error(string component, string message) => Add(Category.ERROR, component, message);

    /// <summary>Copies all lines from line <paramref name="number"/> on, without those that <see cref="RemoveOld"/> has removed.</summary>
    public static Line[] ReadFrom(int number)
    {
        lock (LinesLock)
        {
            var index = Math.Max(number - RemovedCount, 0);
            return CollectionsMarshal.AsSpan(Lines)[index..].ToArray();
        }
    }

    /// <summary>Calls back once when the log has a line with this number, on any thread. Replaces an earlier callback.</summary>
    public static void NotifyAt(int number, Action callback)
    {
        lock (LinesLock)
        {
            if (number >= RemovedCount + Lines.Count)
            {
                LineAdded = callback;
                return;
            }
        }

        callback();
    }

    /// <summary>Removes all but the newest lines from memory. Later lines go on with the next number.</summary>
    public static void RemoveOld()
    {
        lock (LinesLock)
        {
            var removed = Math.Max(Lines.Count - KeptLines, 0);
            Lines.RemoveRange(0, removed);
            Lines.TrimExcess();
            RemovedCount += removed;
        }
    }

    /// <summary>Logs each whole line that other code writes to the console, as an error for the error output.</summary>
    public static void TakeConsoleOutput()
    {
#pragma warning disable RS0030 // Captures the output of libraries
#pragma warning disable CA2000 // The console keeps the writers until the process ends
        StandardOutput = Console.Out;
        Console.SetOut(new LogWriter(Category.INFO));
        Console.SetError(new LogWriter(Category.ERROR));
#pragma warning restore CA2000
#pragma warning restore RS0030
    }

    internal static void Add(Category category, string component, string message)
    {
        DateTime time;
        Action? lineAdded;

        lock (LinesLock)
        {
            time = DateTime.Now;
            Lines.Add(new Line(time, category, component, message));
            lineAdded = LineAdded;
            LineAdded = null;
        }

        WriteToStandardOutput(time, component, message);
        lineAdded?.Invoke();
    }

    /// <summary>Mirrors a line to the standard output. Debug builds only, because a full pipe that nobody reads blocks the thread.</summary>
    [Conditional("DEBUG")]
    private static void WriteToStandardOutput(DateTime time, string component, string message)
    {
#pragma warning disable RS0030 // Mirrors all lines to the standard output
        // Read first, because another thread can call TakeConsoleOutput in between
        var current = Console.Out;
#pragma warning restore RS0030
        var output = StandardOutput ?? current;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[{time:HH:mm:ss.fff}] [{component}] {message}"));
    }
}
