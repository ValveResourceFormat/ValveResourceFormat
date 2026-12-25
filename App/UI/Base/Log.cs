using System.Runtime.InteropServices;
using System.Threading;

namespace Source2Viewer.UI.Base;

/// <summary>Every line that the app logged since its start, from any thread.</summary>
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
    /// <param name="Number">Number of the line, counted from 0 without gaps.</param>
    /// <param name="Time">Local time at which the line was logged.</param>
    /// <param name="Category">Severity of the line.</param>
    /// <param name="Component">Source of the line, usually the name of the class that logs.</param>
    /// <param name="Message">Text of the line, which can have line breaks.</param>
    public readonly record struct Line(int Number, DateTime Time, Category Category, string Component, string Message);

    private static readonly Lock LinesLock = new();
    private static readonly List<Line> Lines = [];

    /// <summary>How many lines the log has, which is the number of the next one.</summary>
    public static int Count
    {
        get
        {
            lock (LinesLock)
            {
                return Lines.Count;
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

    /// <summary>Copies the lines from this number on. A reader goes on with the number behind the last one that it got.</summary>
    public static Line[] ReadFrom(int number)
    {
        lock (LinesLock)
        {
            return CollectionsMarshal.AsSpan(Lines)[number..].ToArray();
        }
    }

    private static void Add(Category category, string component, string message)
    {
        DateTime time;

        lock (LinesLock)
        {
            time = DateTime.Now;
            Lines.Add(new Line(Lines.Count, time, category, component, message));
        }

#pragma warning disable RS0030 // Mirrors all lines to the standard output
        Console.WriteLine($"[{time:HH:mm:ss.fff}] [{component}] {message}");
#pragma warning restore RS0030
    }
}
