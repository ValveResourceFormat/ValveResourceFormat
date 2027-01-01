using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Text of any length that the user reads, selects, searches and copies.</summary>
public static class TextViewerControl
{
    /// <summary>Lowest height in pixels at 100% scale, for a viewer inside of a scroll area.</summary>
    private const int SmallestHeight = 100;

    /// <summary>Text with the bar to find something below.</summary>
    private sealed class Viewer : Control
    {
        /// <summary>Page around the text and the bar, whose shortcuts go to the text with the focus. Null before the first build.</summary>
        private Page? Content;

        public TextFinder Finder { get; } = new();

        /// <summary>Gets the page around the text, and creates it in the first build.</summary>
        public Page GetContent() => Content ??= new Page(jobs: Page!.Jobs);
    }

    /// <summary>Shows a text that can't be edited, and grows into all free space in both directions. The user finds text in a bar below.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="document">Text to show. Another document shows from the start, and keeps the zoom, the text to find and the focus.</param>
    /// <param name="fontSize">Font size in points, which the user can zoom.</param>
    /// <param name="wraps">Whether a line that doesn't fit goes on in the next row.</param>
    /// <param name="followsEnd">Whether to scroll to new lines of the document while the text is at the end and nothing is selected.</param>
    public static void TextViewer(this Ui ui, string name, TextDocument document, float fontSize, bool wraps = false, bool followsEnd = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var viewer = ui.Add<Viewer>(Role.Group, string.Empty, file, line, new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = new Sizing(Grows: true, SmallestHeight),
        });

        var content = viewer.GetContent();

        using (ui.Enter(viewer, file, line))
        using (ui.Page(content, file, line))
        {
            TextPanel text;

            using (ui.Stack(file, line))
            {
                ui.NextIsMain();
                text = ui.Add<TextPanel>(Role.TextField, name, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow });

                if (text.Update(ui, document, fontSize, wraps, followsEnd))
                {
                    viewer.Finder.Restart(text);
                }

                viewer.Finder.BuildButton(ui, text);
            }

            viewer.Finder.Build(ui, text);

            if (ui.Shortcut(new(Key.G, Ctrl: true)))
            {
                GoToLine(ui, text);
            }
        }
    }

    // Apart from the shortcut, where the callback would allocate in each build
    private static void GoToLine(Ui ui, TextPanel text)
        => text.Page!.Jobs?.Start("Go to line", job => GoToLineAsync(ui, text, job));

    /// <summary>Asks for a line, and moves the caret there unless the viewer has another text by then.</summary>
    private static async Task GoToLineAsync(Ui ui, TextPanel text, Job job)
    {
        var document = text.Document;
        var number = await new GoToLineDialog(text.CaretLine + 1, document.LineCount).Ask(ui.Layers, job);

        if (number != null && text.Document == document)
        {
            text.GoToLine(ui, number.Value - 1);
        }
    }
}
