using System.Drawing;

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

    /// <summary>Text of a field, or null for a control without a value.</summary>
    public string? Value { get; }

    /// <summary>Key that does the same as the control, such as "Ctrl+O", or null.</summary>
    public string? Shortcut { get; }

    public bool IsEnabled { get; }

    /// <summary>Whether the control is hidden, by <see cref="Ui.Hide"/> or by a row that is too narrow.</summary>
    public bool IsHidden { get; }

    /// <summary>Whether the control is behind an open popup, which keeps the user from it.</summary>
    public bool IsCovered { get; }

    public bool IsFocused { get; }

    /// <inheritdoc cref="Control.IsSelected"/>
    public bool IsSelected { get; }

    /// <inheritdoc cref="Control.Position"/>
    public int Position { get; }

    /// <inheritdoc cref="Control.Total"/>
    public int Total { get; }

    /// <summary>Place in pixels of the window. Empty or outdated for a hidden control.</summary>
    public Rectangle Bounds { get; }

#if DEBUG
    /// <summary>Call that builds the control.</summary>
    public SourceLine Source => Control.Source;
#endif

    internal ControlEntry(Control control, bool isCovered)
    {
        Control = control;
        Role = control.Role;
        Name = GetName(control.Role, control.Name, control.RowName);
        Group = control.GroupName;
        Value = control.Value;
        Shortcut = control.ShortcutText;
        IsEnabled = control.IsEnabled;
        IsHidden = control.IsHidden;
        IsCovered = isCovered;
        IsFocused = control.IsFocused;
        IsSelected = control.IsSelected;
        Position = control.Position;
        Total = control.Total;
        Bounds = control.Place;
    }

    /// <summary>Joins the name of the row and the text of the control.</summary>
    /// <param name="role">Kind of the control, or null for a container.</param>
    /// <param name="name">Text or name of the control.</param>
    /// <param name="rowName">Name of the row around the control, or null.</param>
    /// <returns>Name, or an empty text for a label that only shows the name of the row.</returns>
    internal static string GetName(Role? role, string name, string? rowName)
    {
        name = name.ReplaceLineEndings(", ");
        rowName = rowName?.TrimEnd(':');

        if (rowName == null)
        {
            return name;
        }

        if (role == Role.Label)
        {
            return name.TrimEnd(':') == rowName ? string.Empty : name;
        }

        return name.Length == 0 || name == rowName ? rowName : $"{rowName} {name}";
    }

    /// <summary>Whether both entries describe the same control, which may have changed in between.</summary>
    public bool IsSameControl(ControlEntry other) => Control == other.Control;
}
