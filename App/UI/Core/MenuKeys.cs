namespace ValveResourceFormat.UI.Core;

/// <summary>Handles the keys of the menu bar and of open menus in a <see cref="UiWindow"/>.</summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
/// <param name="layers">Menu and tooltip of the window.</param>
internal sealed class MenuKeys(Ui ui, Focus focus, Layers layers)
{
    /// <summary>Items of the last <see cref="FindItems"/>, in build order.</summary>
    private readonly List<Control> Items = [];

    /// <summary>Handles a key while <see cref="Layers.IsActive"/>.</summary>
    /// <param name="input">Pressed key.</param>
    /// <param name="control">Button or item that the key has pressed, or null.</param>
    /// <returns>False when the key has to move the focus from the menu bar to another control.</returns>
    public bool Press(in InputEvent input, out Control? control)
    {
        control = null;

        if (ui.PressShortcut(input))
        {
            layers.Close();
            return true;
        }

        var isOpen = layers.Menu != null;
        var previous = layers.Chosen;
        var step = input.Key is Key.Up or Key.Left ? -1 : 1;
        FindItems();

        switch (input.Key)
        {
            case Key.Tab when !isOpen:
                return false;

            case Key.Tab:
            case Key.F10 when input.Modifiers == KeyModifiers.None && !input.IsRepeat:
                layers.Close();
                break;

            case Key.Escape when !input.IsRepeat:
                CloseOneLevel();
                break;

            case Key.Up or Key.Down when isOpen:
                layers.Chosen = GetNext(step);
                break;

            case Key.Up or Key.Down when layers.Chosen is { OpensPopup: true }:
                control = Activate(layers.Chosen);
                break;

            case Key.Left or Key.Right when layers.Bar != null:
                MoveAlong(layers.Bar, step);
                break;

            case Key.Home when Items.Count > 0:
                layers.Chosen = Items[0];
                break;

            case Key.End when Items.Count > 0:
                layers.Chosen = Items[^1];
                break;

            case Key.Enter when !input.IsRepeat:
                control = Activate(layers.Chosen);
                break;

            default:
                control = PressLetter(input);
                break;
        }

        if (layers.Chosen == null)
        {
            return true;
        }

        ui.ScrollIntoView(layers.Chosen, isSmooth: false);

        if (layers.Chosen != previous)
        {
            layers.Tooltip.FollowFocus(ui);
        }

        return true;
    }

    /// <summary>Presses the item of the menu bar with an access key, wherever the focus is.</summary>
    /// <param name="input">Pressed letter with Alt.</param>
    /// <returns>Button that was pressed, or null.</returns>
    public Control? PressAccessKey(in InputEvent input)
    {
        if (GetCharacter(input.Key) is not { } letter || FindBar() is not { } bar)
        {
            return null;
        }

        FindItemsOf(bar);
        return Activate(Items.Find(item => item.AccessKey == letter));
    }

    /// <summary>Gives the focus to the menu bar until <see cref="Layers.Close"/>.</summary>
    /// <param name="control">Control that lost the focus and has a result for the next build, or null.</param>
    /// <returns>False when the bar gets the focus only by another call after that build.</returns>
    public bool FocusBar(out Control? control)
    {
        control = null;

        if (FindBar() is not { } bar)
        {
            return true;
        }

        control = focus.Lose();

        if (control != null)
        {
            return false;
        }

        focus.IsKeyboardUsed = true;

        // At once, for the next key of the same frame
        FindItemsOf(bar);
        layers.FocusBar(bar, Items[0]);
        layers.Tooltip.FollowFocus(ui);
        return true;
    }

    /// <summary>Drops a chosen item that the last build left out. Chooses the first item after a key has opened a menu, or after Tab has gone to the bar.</summary>
    public void Update()
    {
        if (layers.Chosen != null && (!layers.IsActive || !ui.IsBuilt(layers.Chosen)))
        {
            layers.Chosen = null;
        }

        var isBarWithoutItem = layers.IsBarFocused && layers.Chosen == null;

        if (!layers.ChoosesFirst && !isBarWithoutItem)
        {
            return;
        }

        FindItems();

        if (Items.Count > 0)
        {
            layers.Chosen = Items[0];
            layers.ChoosesFirst = false;
            layers.Tooltip.FollowFocus(ui);
        }
    }

    private Control? FindBar()
    {
        foreach (var node in ui.Nodes)
        {
            if (node is Control { Role: Role.MenuBar } bar && ui.CanTakeInput(bar))
            {
                return bar;
            }
        }

        return null;
    }

    /// <summary>Finds the items of the open menu, or those of the focused menu bar.</summary>
    private void FindItems()
    {
        if (layers.Menu == null)
        {
            FindItemsOf(layers.Bar);
            return;
        }

        Items.Clear();

        foreach (var node in ui.Nodes)
        {
            if (node is Control { Role: Role.MenuItem, IsInPopup: true } item)
            {
                Items.Add(item);
            }
        }
    }

    private void FindItemsOf(Control? bar)
    {
        Items.Clear();

        foreach (var node in ui.Nodes)
        {
            if (node is Control { Role: Role.MenuItem } item && item.Parent == bar)
            {
                Items.Add(item);
            }
        }
    }

    /// <summary>Gets the item beside the chosen one, and starts over at the ends.</summary>
    /// <param name="step">1 for the next item, or -1 for the previous one.</param>
    private Control? GetNext(int step)
    {
        if (Items.Count == 0)
        {
            return null;
        }

        var index = layers.Chosen == null ? -1 : Items.IndexOf(layers.Chosen);

        if (index < 0)
        {
            return step > 0 ? Items[0] : Items[^1];
        }

        return Items[(index + step + Items.Count) % Items.Count];
    }

    /// <summary>Goes to the next or previous item of the menu bar. From an open menu, also opens the menu there.</summary>
    private void MoveAlong(Control bar, int step)
    {
        if (layers.Menu == null)
        {
            layers.Chosen = GetNext(step);
            return;
        }

        FindItemsOf(bar);
        layers.Chosen = layers.Opener;
        var next = GetNext(step)!;

        if (next.OpensPopup)
        {
            Activate(next);
        }
        else
        {
            GoToBar(bar, next);
        }
    }

    /// <summary>Goes back from a menu of the menu bar to its title. Closes a context menu, and leaves the bar.</summary>
    private void CloseOneLevel()
    {
        if (layers.Bar is { } bar && layers.Menu is { } menu)
        {
            GoToBar(bar, menu.Opener);
        }
        else
        {
            layers.Close();
        }
    }

    private void GoToBar(Control bar, Control item)
    {
        // The title of the menu has the focus, and never returns a result
        focus.Lose();
        layers.FocusBar(bar, item);
    }

    /// <summary>Opens the menu of a title, or presses any other item. A disabled item does nothing.</summary>
    /// <returns>Item that was pressed, or null.</returns>
    private Control? Activate(Control? item)
    {
        if (item is not { IsEnabled: true })
        {
            return null;
        }

        if (item.OpensPopup)
        {
            layers.Open(new ShownMenu(item, IsByKey: true));
            return null;
        }

        item.IsClicked = true;
        return item;
    }

    /// <summary>Presses the only item with a letter, or chooses the next one of several. A held letter presses nothing.</summary>
    /// <returns>Item that was pressed, or null.</returns>
    private Control? PressLetter(in InputEvent input)
    {
        if (GetCharacter(input.Key) is not { } letter || input.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            return null;
        }

        var isAccessKey = Items.Exists(item => item.AccessKey == letter);
        Items.RemoveAll(item => !HasLetter(item, letter, isAccessKey));

        if (Items.Count == 0)
        {
            return null;
        }

        if (Items.Count == 1 && input.IsRepeat)
        {
            return null;
        }

        layers.Chosen = GetNext(1);
        return Items.Count == 1 ? Activate(layers.Chosen) : null;
    }

    /// <summary>Whether a letter chooses an item, by the access key or by the first letter of an item without one.</summary>
    private static bool HasLetter(Control item, char letter, bool isAccessKey)
    {
        if (isAccessKey)
        {
            return item.AccessKey == letter;
        }

        return item.AccessKey == null && char.ToUpperInvariant(item.Name[0]) == letter;
    }

    /// <summary>Gets the upper case letter or the digit of a key, or null for any other key.</summary>
    private static char? GetCharacter(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        _ => null,
    };
}
