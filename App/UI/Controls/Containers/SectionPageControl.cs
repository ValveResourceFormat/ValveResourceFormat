using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Page of several sections that scrolls, beside a list of the sections that leads to each one. A narrow page has no list.</summary>
public static class SectionPageControl
{
    /// <summary>Width of the list, in pixels at 100% scale.</summary>
    private const int ListWidth = 188;

    /// <summary>Width that the list leaves to the sections, in pixels at 100% scale. The list is hidden in a narrower page.</summary>
    private const int SmallestPageWidth = 312;

    /// <summary>Largest width of the sections, in pixels at 100% scale. Keeps the controls close to their names.</summary>
    private const int LargestSectionWidth = 600;

    /// <summary>List with the names of the sections.</summary>
    private sealed class NameList : ListControl
    {
        public static readonly LayoutStyle ListStyle = Style with
        {
            HideOrder = 1,
            HidesBelowWidth = ListWidth + SmallestPageWidth,
            Width = Sizing.Fixed(ListWidth),
            Padding = new Edges(Theme.Spacing, Top: 10, Theme.Spacing, Theme.Spacing),
        };

        protected override int FillRadius => Theme.RowRadius;

        protected override int IconSize => Theme.TitleBarIconSize;

        protected override int IconSpacing => Theme.Spacing;

        protected override int RowSpacing => 12;

        protected override int CellSpacing => Theme.Spacing;

        protected override bool KeepsSelection => true;

        /// <summary>Leaves a thin space between the round fills of two rows.</summary>
        protected override Rectangle GetPlaceInLine(int column)
        {
            var place = base.GetPlaceInLine(column);
            return place with { Height = place.Height - Scale.ToPixels(Theme.ThinSpacing) };
        }

        /// <summary>Reports a row that a key selects at once, before <see cref="SectionArea.Animate"/> selects the one at the top again.</summary>
        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind == InputKind.FocusLost)
            {
                // Rows is null when the last build left out the page
                return base.OnInput(ui, input);
            }

            var selected = Rows.Selected;
            var isUsed = base.OnInput(ui, input);

            // The page can be below the start of the first section
            var goesToStart = selected == 0 && input is { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None, Key: Key.Up or Key.Home };

            if ((Rows.Selected != selected || goesToStart) && Action == RowAction.None)
            {
                Report(RowAction.Selected, button: null);
            }

            return isUsed;
        }
    }

    /// <summary>Box around the rows of a section.</summary>
    private sealed class Well : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Column,
            Width = Sizing.Grow,
            Padding = new Edges(0, Theme.SmallSpacing, 0, Theme.SmallSpacing),
        };

        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.App, Theme.LargeRadius);
    }

    /// <summary>Scrolling part with the sections.</summary>
    private sealed class SectionArea : ScrollArea
    {
        public static readonly LayoutStyle Style = new()
        {
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            ScrollsY = true,
            AlignX = Alignment.Center,
        };

        /// <summary>Sections of the view. Null after a build that left out the page.</summary>
        public PageSections Sections { get; set; } = null!;

        public override void BeforeBuild() => Sections = null!;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            var position = ScrollPosition;
            var isUsed = base.OnInput(ui, input);
            ForgetChosen(position);
            return isUsed;
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            var position = ScrollPosition;
            var isUsed = base.OnAction(ui, action, value);
            ForgetChosen(position);
            return isUsed;
        }

        /// <summary>Scrolls to a control that got the focus, which counts as scrolling by the user.</summary>
        public override Rectangle ScrollIntoView(Ui ui, Rectangle place, bool isSmooth)
        {
            var position = ScrollPosition;
            var shown = base.ScrollIntoView(ui, place, isSmooth);
            ForgetChosen(position);
            return shown;
        }

        /// <summary>Forgets <see cref="PageSections.Chosen"/> once the user has scrolled.</summary>
        /// <param name="before">Value of <see cref="ScrollArea.ScrollPosition"/> before the input.</param>
        private void ForgetChosen(int before)
        {
            if (ScrollPosition != before)
            {
                Sections.Chosen = null;
            }
        }

        /// <summary>Selects the row of the section at the top.</summary>
        public override void Animate(Ui ui)
        {
            if (ScrollPosition < ScrollRange)
            {
                // A resize can move the end of the page away
                Sections.Chosen = null;
            }

            var top = Sections.Chosen ?? FindTopSection();

            if (Sections.Names.Selected != top)
            {
                Sections.Names.SelectRow(top);
            }
        }

        /// <summary>Finds the first section in sight at the end of a motion. At the end of the page, that is the last section.</summary>
        private int FindTopSection()
        {
            var last = Sections.Sections.Length - 1;

            if (CanScroll && ScrollPosition == ScrollRange)
            {
                return last;
            }

            for (var i = 0; i < last; i++)
            {
                if (Sections.Sections[i]!.Place.Bottom + RemainingMove > ContentPlace.Top)
                {
                    return i;
                }
            }

            return last;
        }
    }

    /// <summary>
    /// Arranges each <see cref="PageSection"/> from top to bottom, in a page that fills the free space and scrolls.
    /// The list at the left selects the section at the top, and scrolls to the one that the user selects.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the scrolling part for automation. The list has the name "Sections".</param>
    /// <param name="sections">Sections, which the view keeps.</param>
    public static Scope SectionPage(this Ui ui, string name, PageSections sections, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Height = Sizing.Grow }, file, line);

        var list = ui.Add<NameList>(Role.ListBox, "Sections", file, line, NameList.ListStyle);
        list.Update(ui, sections.Names);

        if (list.Action != RowAction.None)
        {
            sections.ScrollTo(sections.Names.Selected, isSmooth: true);
        }

        var area = ui.Add<SectionArea>(Role.ScrollArea, name, file, line, SectionArea.Style);
        area.Sections = sections;
        area.Update(ui);
        ui.Enter(area, file, line);

        var content = ui.OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.Column,
            Width = new Sizing(Grows: true, Largest: LargestSectionWidth + 2 * Theme.LargeSpacing),
            Padding = new Edges(Theme.LargeSpacing),
            Gap = Theme.LargeSpacing + Theme.Spacing,
        }, file, line);

        return content.WithOuter(2);
    }

    /// <summary>Arranges rows of settings in a box below a bold title. Build all sections of a <see cref="SectionPage"/> in each build.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="sections">Sections of the page.</param>
    /// <param name="index">Index of the section.</param>
    /// <param name="title">Title, which is also the group of the controls for automation. Null for the name in the list.</param>
    public static Scope PageSection(this Ui ui, PageSections sections, int index, string? title = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        title ??= sections.Names.Items[index];

        var section = ui.Add<Control>(Role.Group, title, file, line, new LayoutStyle { Arrangement = Arrangement.Column, Width = Sizing.Grow, Gap = Theme.Spacing });
        sections.Sections[index] = section;

        if (sections.Target is { } target && target.Index == index)
        {
            sections.Target = null;
            ui.ScrollToTop(section, target.IsSmooth);
        }

        ui.Enter(section, file, line);
        ui.GroupName = title;

        using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Grow, Padding = new Edges(Theme.LargeSpacing, 0, Theme.LargeSpacing, 0) }, file, line))
        {
            ui.Label(title, TextSize.Large, wraps: true, isBold: true, file: file, line: line);
        }

        var well = ui.Add<Well>(Role.Group, string.Empty, file, line, Well.Style);
        return ui.Enter(well, file, line).WithOuter(1);
    }
}
