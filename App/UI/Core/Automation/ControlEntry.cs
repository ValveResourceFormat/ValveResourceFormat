using System.Drawing;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.UI.Core;

/// <summary>State of a control at the time of <see cref="UiWindow.Describe"/>, for automation and screen readers.</summary>
public sealed class ControlEntry
{
    internal Control Control { get; }

    public Role Role { get; }

    /// <summary>Text or name of the control, behind the name of the row. A line break becomes ", ".</summary>
    public string Name { get; }

    /// <summary>Title of the innermost group around the control, or null.</summary>
    public string? Group { get; }

    /// <summary>Text of a field, selected row or chosen item, or numbers of a vector. "true" or "false" for a check box. Null for a control without a value.</summary>
    public string? Value { get; }

    /// <summary>Number of a field or slider, or place of a splitter. Null for any other control.</summary>
    public NumberInRange? Number { get; }

    /// <summary>Key that does the same as the control, such as "Ctrl+O", or null.</summary>
    public string? Shortcut { get; }

    /// <summary>Message of a dialog or text of the tooltip, or null when that is empty or only repeats the name.</summary>
    public string? Description { get; }

    public bool IsEnabled { get; }

    /// <summary>Whether the control is hidden, by <see cref="Ui.Hide"/>, a folded group or a row that is too narrow.</summary>
    public bool IsHidden { get; }

    /// <summary>Whether an open popup or dialog keeps the user from the control.</summary>
    public bool IsCovered { get; }

    public bool IsFocused { get; }

    /// <inheritdoc cref="Control.IsExpanded"/>
    public bool? IsExpanded { get; }

    /// <inheritdoc cref="Control.IsSelected"/>
    public bool IsSelected { get; }

    /// <summary>Whether a click of the user gives the focus to the main control of the page. <see cref="UiWindow.Act"/> leaves the focus where it is.</summary>
    public bool FocusesMain { get; }

    /// <summary>Whether the control is a field of a <see cref="Role.Vector"/>.</summary>
    public bool IsVectorComponent { get; }

    /// <inheritdoc cref="Control.Position"/>
    public int Position { get; }

    /// <inheritdoc cref="Control.Total"/>
    public int Total { get; }

    /// <inheritdoc cref="Control.ItemsPerLine"/>
    public int ItemsPerLine { get; }

    /// <summary>Place in pixels of the window, at the end of any scrolling. Empty or outdated for a hidden control.</summary>
    public Rectangle Bounds { get; }

    /// <inheritdoc cref="Control.ScrollPosition"/>
    public int ScrollPosition { get; }

    /// <inheritdoc cref="Control.ScrollRange"/>
    public int ScrollRange { get; }

#if DEBUG
    /// <summary>Call that builds the control.</summary>
    public SourceLine Source => Control.Source;
#endif

    /// <param name="control">Control to describe.</param>
    /// <param name="bounds">Place in pixels of the window, at the end of any scrolling.</param>
    /// <param name="isCovered">Whether an open menu or dialog keeps the user from the control.</param>
    internal ControlEntry(Control control, Rectangle bounds, bool isCovered)
    {
        var tooltip = control.TooltipText;

        Control = control;
        Role = control.Role;
        Name = GetName(control.Role, control.Name, control.RowName);
        Group = control.GroupName;
        Value = control.Value;
        Number = control.NumberInRange;
        Shortcut = control.ShortcutText;
        Description = control.Description;
        IsEnabled = control.IsEnabled;
        IsHidden = control.IsHidden;
        IsCovered = isCovered;
        IsFocused = control.IsFocused;
        IsExpanded = control.IsExpanded;
        IsSelected = control.IsSelected;
        FocusesMain = control is PressableControl { FocusesMain: true };
        IsVectorComponent = control.Container is Control { Role: Role.Vector };
        Position = control.Position;
        Total = control.Total;
        ItemsPerLine = control.ItemsPerLine;
        Bounds = bounds;
        ScrollPosition = control.ScrollPosition;
        ScrollRange = control.ScrollRange;

        if (!tooltip.IsEmpty && !tooltip.SequenceEqual(control.Name))
        {
            Description ??= tooltip.ToString();
        }
    }

    /// <summary>Joins the name of the row and the text of the control.</summary>
    /// <param name="role">Kind of the control, or null for a container.</param>
    /// <param name="name">Text or name of the control.</param>
    /// <param name="rowName">Name of the row around the control, or null.</param>
    /// <returns>Name, or an empty text for an icon, group or label that adds nothing to the name of the row.</returns>
    internal static string GetName(Role? role, string name, string? rowName)
    {
        name = name.ReplaceLineEndings(", ");
        rowName = rowName?.TrimEnd(':');

        if (rowName == null)
        {
            return name;
        }

        if (role is Role.Label or Role.Icon or Role.Group)
        {
            return name.TrimEnd(':') == rowName ? string.Empty : name;
        }

        return name.Length == 0 || name == rowName ? rowName : $"{rowName} {name}";
    }

    /// <summary>Whether <see cref="GetRows"/> can return rows.</summary>
    public bool HasRows => Control.HasRows;

    /// <summary>Describes the current rows of a list or grid, also out of view, or the items of a dropdown. UI thread only.</summary>
    /// <param name="offset">Index of the first row.</param>
    /// <param name="limit">Largest number of rows.</param>
    /// <returns>Rows that exist. Empty for a control without rows, and for a list that was removed since.</returns>
    public List<RowEntry> GetRows(int offset, int limit)
    {
        var entries = new List<RowEntry>();

        if (HasRows)
        {
            var count = Math.Min(limit, Control.Total - offset);

            for (var i = 0; i < count; i++)
            {
                entries.Add(Control.DescribeRow(offset + i));
            }
        }

        return entries;
    }

    /// <summary>Path and current state of each item with a check box, also in folded rows. Null without any, and after the control was removed. UI thread only.</summary>
    public List<(string Path, bool IsChecked)>? ItemStates => HasRows ? Control.ItemStates : null;

    /// <summary>Whether both entries describe the same control, which may have changed in between.</summary>
    public bool IsSameControl(ControlEntry other) => Control == other.Control;
}
