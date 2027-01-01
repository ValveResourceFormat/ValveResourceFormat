using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Sections of a <see cref="SectionPageControl.SectionPage"/>, which the view keeps. UI thread only.</summary>
/// <param name="names">Name of each section in the list beside the page.</param>
/// <param name="icons">Icon of each section in the list.</param>
public sealed class PageSections(string[] names, Icon[] icons)
{
    /// <summary>Rows of the list, with the section at the top of the page selected.</summary>
    internal TextRows Names { get; } = new(names, getIcon: name => icons[Array.IndexOf(names, name)]);

    /// <summary>Section of each row in the last build, or null before the first one.</summary>
    internal Control?[] Sections { get; } = new Control?[names.Length];

    /// <summary>Index of the section from <see cref="ScrollTo"/> until the user scrolls, or null. The page can end before that section is at the top.</summary>
    internal int? Chosen { get; set; }

    /// <summary>Section that the next build scrolls to, and whether in a motion. Null for none.</summary>
    internal (int Index, bool IsSmooth)? Target { get; set; }

    /// <summary>Scrolls with the next build until a section is at the top, or the page ends.</summary>
    /// <param name="index">Index of the section.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    public void ScrollTo(int index, bool isSmooth)
    {
        Chosen = index;
        Target = (index, isSmooth);
    }

    /// <summary>Whether the last frame of the page showed any part of a section.</summary>
    public bool IsInSight(int index)
        => Sections[index] is { IsHidden: false } section && Rectangle.Intersect(section.Place, section.Clip).HasArea();
}
