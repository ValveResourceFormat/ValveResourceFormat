#if DEBUG
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Page of the <see cref="GalleryView"/> with one kind of control in all states, listed in <see cref="GalleryPages"/>.</summary>
internal abstract class GalleryPage
{
    /// <summary>Height of a list, table or text in a section, in pixels at 100% scale.</summary>
    protected const int ListHeight = 180;

    /// <summary>Largest width of a form, a list or a sidebar in pixels at 100% scale.</summary>
    protected const int FormWidth = 300;

    public string Title { get; }

    /// <summary>State of the controls, such as the scroll position, kept while another page shows.</summary>
    public Page Page { get; }

    protected Tab Tab { get; }

    /// <param name="tab">Tab with the gallery.</param>
    /// <param name="title">Text in the list of pages.</param>
    protected GalleryPage(Tab tab, string title)
    {
        Tab = tab;
        Title = title;
        Page = new Page(BuildPage, jobs: tab.Jobs);
    }

    private void BuildPage(Ui ui)
    {
        using (ui.Scroll(Title))
        using (ui.Column(hasLargeSpacing: true))
        {
            Build(ui);
        }
    }

    /// <summary>Opens a column below a name, for a case that is not a <see cref="GalleryState"/>.</summary>
    protected static Scope OpenNamed(Ui ui, string name, int width = GalleryState.Width, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.NextMaxWidth(width);
        return ui.Column(name, file: file, line: line);
    }

    /// <summary>Builds the sections of the page, each in a <c>ui.Group</c>.</summary>
    protected abstract void Build(Ui ui);
}
#endif
