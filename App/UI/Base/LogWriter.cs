using System.IO;
using System.Text;

namespace ValveResourceFormat.UI.Base;

/// <summary>Console output that adds each line to the <see cref="Log"/>. <see cref="Console"/> locks around each call.</summary>
/// <param name="category">Severity of the lines.</param>
internal sealed class LogWriter(Log.Category category) : TextWriter
{
    /// <summary>Start of a line whose end is not written yet.</summary>
    private readonly StringBuilder Line = new();

    public override Encoding Encoding => Encoding.UTF8;

    // All overloads end here, except for a line with a text
    public override void Write(char value)
    {
        if (value == '\n')
        {
            AddLine();
        }
        else if (value != '\r')
        {
            Line.Append(value);
        }
    }

    /// <summary>Adds a text with several lines as one message.</summary>
    public override void WriteLine(string? value)
    {
        Line.Append(value);
        AddLine();
    }

    private void AddLine()
    {
        var message = Line.ToString();
        Line.Clear();
        Log.Add(category, nameof(Console), message);
    }
}
