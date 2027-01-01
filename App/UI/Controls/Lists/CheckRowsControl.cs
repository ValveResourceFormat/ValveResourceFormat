using System.Collections.Immutable;
using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>State of a <see cref="CheckTreeControl"/> or <see cref="CheckListControl"/>. A click or Space on a row reports the other state of its check box.</summary>
internal sealed class CheckRowsControl : TreeControl.State<CheckItem>
{
    private CheckRows CheckRows => (CheckRows)Rows;

    /// <summary>Paths of the checked rows from the view. Null after a build that left out the control.</summary>
    private ImmutableHashSet<string> CheckedPaths = null!;

    /// <summary>Path and new state of the row that the user has changed, until <see cref="ClearResult"/>.</summary>
    public (string Path, bool IsChecked)? Change { get; private set; }

    protected override int IconSize => ItemBox.Size;

    protected override bool FitsRows => true;

    /// <summary>Adds a group with the control, which is as high as its rows up to a limit. Adds nothing without rows.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="role">Kind of the control.</param>
    /// <param name="name">Title of the group.</param>
    /// <param name="rows">Rows to show.</param>
    /// <param name="checkedPaths">Paths of the checked rows.</param>
    /// <param name="largestRowCount">Number of rows above which the control scrolls, or null for no limit.</param>
    /// <param name="file">Source file of the call in the view.</param>
    /// <param name="line">Source line of the call in the view.</param>
    /// <returns>Path and new state of the row that the user has changed, or null.</returns>
    public static (string Path, bool IsChecked)? Add(Ui ui, Role role, string name, CheckRows rows, ImmutableHashSet<string> checkedPaths, int? largestRowCount, string file, int line)
    {
        if (rows.Count == 0)
        {
            return null;
        }

        var outerGroup = ui.GroupName;
        using var group = ui.Group(name, file, line);

        // Automation names the group around, because the title is the name of the control
        ui.GroupName = outerGroup ?? name;

        int? largestHeight = largestRowCount is { } count ? GetHeight(ui, count, ItemBox.Size, padding: 0) : null;

        var control = ui.Add<CheckRowsControl>(role, name, file, line, new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = new Sizing(Grows: false, Largest: largestHeight),
            ScrollsY = true,
        });

        control.Update(ui, rows);
        control.CheckedPaths = checkedPaths;
        return control.Change;
    }

    /// <summary>Adds the same, and sets the whole set of checked rows after a change by the user.</summary>
    /// <inheritdoc cref="Add(Ui, Role, string, CheckRows, ImmutableHashSet{string}, int?, string, int)" path="/param"/>
    public static void Add(Ui ui, Role role, string name, CheckRows rows, IValue<ImmutableHashSet<string>> checkedPaths, int? largestRowCount, string file, int line)
    {
        var current = checkedPaths.Value;

        if (Add(ui, role, name, rows, current, largestRowCount, file, line) is { } change)
        {
            checkedPaths.Set(rows.Items.Check(current, change.Path, change.IsChecked));
        }
    }

    public override void BeforeBuild()
    {
        base.BeforeBuild();
        CheckedPaths = null!;
    }

    public override bool TakesButton(MouseButton button) => button == MouseButton.Left;

    protected override void ClickItem(Ui ui, int row, in InputEvent input)
    {
        Rows.MoveFocus(row);
        Toggle(row);
    }

    private bool IsChecked(int row) => CheckedPaths.Contains(CheckRows.GetPath(row));

    private void Toggle(int row) => Change = (CheckRows.GetPath(row), !IsChecked(row));

    protected override bool PressKey(Ui ui, in InputEvent input)
    {
        if (input.Key == Key.Space && input.Modifiers == KeyModifiers.None)
        {
            if (!input.IsRepeat)
            {
                ShowRow(ui, Rows.Focused, isSmooth: true);
                Toggle(Rows.Focused);
            }

            return true;
        }

        // Keys for opening, folding and going up, which a check tree leaves out
        var isSign = input.Key is Key.Plus or Key.Minus;
        return !isSign && input.Key is not (Key.Enter or Key.Backspace) && base.PressKey(ui, input);
    }

    public override bool OnRowAction(Ui ui, ControlAction action, int row)
        => action is not (ControlAction.Select or ControlAction.Open) && base.OnRowAction(ui, action, row);

    public override bool SetRow(Ui ui, int row, string? value) => SetItem(CheckRows.GetPath(row), value);

    public override List<(string Path, bool IsChecked)> ItemStates
        => CheckRows.Items.ListAll().ConvertAll(item => (item.Path, CheckedPaths.Contains(item.Path)));

    /// <summary>Checks or unchecks an item, and reports nothing when neither the item nor one below it changes.</summary>
    public override bool SetItem(string path, string? value)
    {
        if (!bool.TryParse(value, out var isChecked) || CheckRows.Items.Find(path) is not { } item)
        {
            return false;
        }

        if (CheckRows.Items.Check(CheckedPaths, item.Path, isChecked) != CheckedPaths)
        {
            Change = (item.Path, isChecked);
        }

        return true;
    }

    public override RowEntry DescribeRow(int row) => base.DescribeRow(row) with { IsChecked = IsChecked(row) };

    public override void ClearResult()
    {
        base.ClearResult();
        Change = null;
    }

    protected override void DrawItem(Painter painter, int row, Rectangle place)
    {
        var size = Scale.ToPixels(IconSize);
        var box = new Rectangle(place.X + Scale.ToPixels(Theme.SmallSpacing), place.Y + (place.Height - size) / 2, size, size);
        var state = Look.State;

        if (state != ControlState.Disabled)
        {
            state = IsHighlighted(row) ? ControlState.Hovered : ControlState.Normal;
        }

        ItemBox.Draw(painter, box, new ControlLook(state), IsChecked(row));
        DrawCell(painter, row, column: 0, Rectangle.FromLTRB(box.Right, place.Top, place.Right, place.Bottom));
    }
}
