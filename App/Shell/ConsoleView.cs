using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Page with the lines of the <see cref="Log"/>, which reads new ones only while the tab shows.</summary>
internal sealed class ConsoleView(Tab tab) : View(tab)
{
    private const string Title = "Console";

    /// <summary>Shortest time between two reads, because a viewer can log in each frame.</summary>
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(200);

    private static readonly TextDocument Empty = new(new TextBlock(ReadOnlyMemory<char>.Empty));

    private TextDocument Document = new(CreateWelcome());

    /// <summary>Number of the next line to read from the log.</summary>
    private int NextLine;

    /// <summary>Earliest time to wake for the next read.</summary>
    private TimeSpan NextRead;

    /// <summary>Callback that builds the window again after a new line.</summary>
    private readonly Action Wake = () => tab.App.UiQueue.Post(static () => { });

    public override KeyHint[] KeyHints => AppKeyHints.WithoutClose;

    public static Tab CreateTab(Application app)
    {
        var label = new TabLabel(Title, null, AppIcons.Icons["Log"])
        {
            WindowTitle = AppWindow.FormatTitle(null),
            PanelTitle = AppWindow.FormatPanelTitle(null),
        };

        return new Tab(app, label, static (tab, _) => Task.FromResult<View>(new ConsoleView(tab))) { IsPinned = true };
    }

    public override void Build(Ui ui)
    {
        if (ReadLog())
        {
            NextRead = ui.Time + ReadInterval;
        }

        if (ui.Time < NextRead)
        {
            ui.WakeAt(NextRead);
        }
        else
        {
            Log.NotifyAt(NextLine, Wake);
        }

        ui.NextIsMain();
        ui.TextViewer("Text", Document, Settings.Config.TextViewerFontSize, followsEnd: true);
    }

    /// <summary>Starts over with the next line of the log.</summary>
    public void Clear()
    {
        NextLine = Log.Count;
        Document = Empty;
        Log.RemoveOld();
    }

    /// <summary>Adds the new lines of the log.</summary>
    /// <returns>Whether there were any.</returns>
    private bool ReadLog()
    {
        var lines = Log.ReadFrom(NextLine);

        if (lines.Length == 0)
        {
            return false;
        }

        NextLine += lines.Length;
        var block = CreateBlock(lines);

        if (Document == Empty)
        {
            // Without the empty line, so that the first one has the number 1
            Document = new TextDocument(block);
        }
        else
        {
            Document.Add(block);
        }

        return true;
    }

    private static TextBlock CreateWelcome()
    {
        var welcome = $"- Welcome to {AppInfo.Name} v{AppInfo.ProductVersion}";
        var text = $"{welcome}{Environment.NewLine}- If you are experiencing an issue, try updating to the latest dev build from the About tab{Environment.NewLine}";

        return new TextBlock(text.AsMemory(), [new TextToken(0, welcome.Length, TokenKind.LogDebug)], []);
    }

    /// <summary>Formats lines of the log. A message with several lines can fold.</summary>
    private static TextBlock CreateBlock(Log.Line[] lines)
    {
        var text = new StringBuilder();
        var tokens = new TextToken[lines.Length * 2];
        var starts = new int[lines.Length];

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            if (i > 0)
            {
                text.AppendLine();
            }

            starts[i] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"[{line.Time:HH:mm:ss.fff}] [{line.Component}] ");
            var messageStart = text.Length;
            text.Append(line.Message.ReplaceLineEndings());

            tokens[i * 2] = new TextToken(starts[i], messageStart, TokenKind.LogSource);
            tokens[i * 2 + 1] = new TextToken(messageStart, text.Length, GetKind(line.Category));
        }

        return new TextBlock(text.ToString().AsMemory(), tokens, starts);
    }

    private static TokenKind GetKind(Log.Category category) => category switch
    {
        Log.Category.ERROR => TokenKind.LogError,
        Log.Category.WARN => TokenKind.LogWarning,
        Log.Category.DEBUG => TokenKind.LogDebug,
        _ => TokenKind.Text,
    };
}
