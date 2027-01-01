using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Box of a dropdown with the chosen item, or with the highlighted one while the list is open.
/// Has the focus also while the list is open, and passes the keys to the list.
/// Looks like a button in a toolbar.
/// </summary>
internal sealed class DropdownBox : Control
{
    /// <summary>Index of the chosen item, or -1 for none.</summary>
    private int Selected;

    /// <summary>Whether the frame shows only under the pointer and while the list is open.</summary>
    public bool IsFlat { get; set; }

    /// <summary>List below or above the box, or null before the first use.</summary>
    public DropdownList? List { get; set; }

    /// <summary>Whether the list was open at the last build.</summary>
    private bool IsOpen;

    /// <summary>
    /// Item of <see cref="ListRows.Selected"/>, or null for none.
    /// A closed box in a toolbar shows the name instead of the first item, which stands for no choice.
    /// </summary>
    public string? ShownText => IsInToolbar && !IsOpen && Selected == 0 ? Name : Rows.SelectedText;

    /// <summary>Items as the rows of the list. The selected row is the highlighted one.</summary>
    public TextRows Rows { get; } = new([]);

    /// <summary>Whether the user chose another item, which is <see cref="ListRows.Selected"/> of <see cref="Rows"/>. True only in the build with that input.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Text of the chosen item, also while the list highlights another one.</summary>
    public override string? Value => Selected < 0 ? null : Rows.Items[Selected];

    /// <summary>Item that doesn't fit into the box, or else the name unless that shows.</summary>
    protected override ReadOnlySpan<char> HiddenText
    {
        get
        {
            var text = ShownText;

            if (IsCut)
            {
                return text;
            }

            return text == Name ? default : Name;
        }
    }

    public override bool OpensPopup => true;

    public override bool IsInteractive => true;

    /// <summary>Place for the input method, because typed letters choose an item.</summary>
    public override Rectangle? CaretPlace => Place;

    public override bool HasRows => Total > 0;

    /// <summary>Leaves a removed dropdown without rows.</summary>
    public override void BeforeBuild() => Total = 0;

    protected override void OnLeftOut()
    {
        Rows.Set([]);
        Selected = -1;
    }

    /// <summary>Takes the items and the chosen one from the view. Call in each build.</summary>
    public void Update(Ui ui, IReadOnlyList<string> items, IReadOnlySet<int>? headers, int selected)
    {
        Rows.Set(items, headers);
        Selected = selected;
        Total = items.Count;
        IsOpen = ui.Layers.Opener == this;

        // Also when the new items don't have the highlighted one
        if (!IsOpen || Rows.Selected < 0)
        {
            Rows.SelectRow(selected);
        }
    }

    /// <summary>Opens or closes the list.</summary>
    public override bool Press(Ui ui, bool isByKey)
    {
        ui.Layers.Toggle(this, isByKey: false);
        return true;
    }

    /// <summary>Closes the list, and reports the item unless that is the chosen one already.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of the item, or -1 for none.</param>
    /// <param name="passesKeyOn">Whether the pressed key moves the focus after that.</param>
    public void Choose(Ui ui, int row, bool passesKeyOn = false)
    {
        // Before OnPopupClosed, which leaves the focus to the key
        PassesKeyOn = passesKeyOn;
        ui.Layers.Close();

        if (!Rows.CanSelect(row))
        {
            // Headers stay highlighted in a list without other rows
            row = Selected;
        }

        Rows.SelectRow(row);
        IsChanged = row != Selected;
    }

    /// <summary>Gives the focus from a toolbar to the main control of the page.</summary>
    public override void OnPopupClosed()
    {
        if (IsInToolbar && !PassesKeyOn)
        {
            Page!.FocusMain();
        }
    }

    public override void ClearResult()
    {
        IsChanged = false;
        PassesKeyOn = false;
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        if (ui.Layers.Opener == this)
        {
            return OnListInput(ui, input);
        }

        switch (input.Kind)
        {
            case InputKind.KeyPressed when IsOpeningKey(input):
                if (!input.IsRepeat)
                {
                    Press(ui, isByKey: true);
                }

                return true;

            case InputKind.TextTyped:
                // The list gets the same text once it is built
                Press(ui, isByKey: true);
                PassesKeyOn = true;
                return true;

            default:
                return false;
        }
    }

    private static bool IsOpeningKey(in InputEvent input) => input.Modifiers switch
    {
        KeyModifiers.None => input.Key is Key.Enter or Key.Space or Key.Down or Key.F4,
        KeyModifiers.Alt => input.Key == Key.Down,
        _ => false,
    };

    /// <summary>Handles the input while the list is open.</summary>
    private bool OnListInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                if (List!.Highlight(input.Position))
                {
                    // The wheel can highlight a row after the build, and the box shows that row with the next one
                    ui.WakeAt(ui.Time);
                }

                return false;

            // The press that has opened the list can be dragged to an item
            case InputKind.ButtonReleased:
                return List!.ChooseAt(ui, input.Position);

            case InputKind.KeyPressed or InputKind.TextTyped:
                return List!.Send(ui, input);

            default:
                return false;
        }
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        if (action != ControlAction.Set)
        {
            return false;
        }

        var row = Rows.FindText(value);

        if (row < 0)
        {
            row = Rows.FindText(value, StringComparison.OrdinalIgnoreCase);
        }

        if (row < 0)
        {
            return false;
        }

        Choose(ui, row);
        return true;
    }

    public override bool OnRowAction(Ui ui, ControlAction action, int row)
    {
        if (action != ControlAction.Select || !Rows.CanSelect(row))
        {
            return false;
        }

        Choose(ui, row);
        return true;
    }

    public override RowEntry DescribeRow(int row) => new(row, Rows.GetText(row)) { IsHeader = !Rows.CanSelect(row), IsSelected = row == Selected };

    public override void Draw(Painter painter)
    {
        if (IsFlat)
        {
            painter.FlatButtonFrame(Place, Look, isOn: IsOpen);
        }
        else if (IsInToolbar)
        {
            var look = IsOpen ? Look with { State = ControlState.Pressed } : Look;
            painter.ButtonFrame(Place, look);
        }
        else
        {
            painter.Frame(Place, Theme.Current.AppSoft, Look);
        }
    }
}
