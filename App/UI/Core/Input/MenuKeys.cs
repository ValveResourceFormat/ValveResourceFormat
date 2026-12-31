namespace ValveResourceFormat.UI.Core;

/// <summary>Handles access keys, and the keys of the menu bar and of open menus in a <see cref="UiWindow"/>.</summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
/// <param name="layers">Dialogs, menu and tooltip of the window.</param>
internal sealed class MenuKeys(Ui ui, Focus focus, Layers layers)
{
    /// <summary>Handles a key while <see cref="Layers.IsActive"/>.</summary>
    /// <param name="input">Pressed key.</param>
    /// <param name="control">Button or item that the key has pressed, or dropdown that has used the key. Null for none.</param>
    /// <returns>False when the key is not used by the menu, so that the focused control and Tab get it.</returns>
    public bool Press(in InputEvent input, out Control? control)
    {
        control = null;

        if (input.HasCommandModifier && PressShortcut(input))
        {
            return true;
        }

        var isFunctionKey = input.Key is >= Key.F1 and <= Key.F12;

        if (layers.Dropdown is { } dropdown)
        {
            control = dropdown.Send(ui, input) ? dropdown : null;
            return control != null || (isFunctionKey && PressShortcut(input));
        }

        var isOpen = layers.Menu != null;
        var previous = layers.Chosen;
        var step = input.Key is Key.Up or Key.Left ? -1 : 1;
        var items = FindItems();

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
                layers.Chosen = GetNext(items, step);
                break;

            case Key.Up or Key.Down when layers.Chosen is { OpensPopup: true }:
                control = Activate(layers.Chosen);
                break;

            case Key.Left or Key.Right when layers.Bar != null:
                MoveAlong(layers.Bar, step);
                break;

            case Key.Home when items.Count > 0:
                layers.Chosen = items[0];
                break;

            case Key.End when items.Count > 0:
                layers.Chosen = items[^1];
                break;

            case Key.Enter when !input.IsRepeat:
                control = Activate(layers.Chosen);
                break;

            default:
                if (isFunctionKey)
                {
                    PressShortcut(input);
                }

                control = PressLetter(items, input);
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

    /// <summary>Presses the shortcut of a key, which closes the menu.</summary>
    /// <inheritdoc cref="Ui.PressShortcut(in InputEvent)"/>
    private bool PressShortcut(in InputEvent input)
    {
        var isShortcut = ui.PressShortcut(input);

        if (ui.PressedShortcut != null)
        {
            layers.Close();
        }

        return isShortcut;
    }

    /// <summary>Presses the item of the menu bar or the button with an access key, wherever the focus is. The first one built wins.</summary>
    /// <param name="input">Pressed letter with Alt.</param>
    /// <returns>Control that was pressed, or the focused one with a change, after which the key has to be pressed again.</returns>
    public InputResult PressAccessKey(in InputEvent input)
    {
        if (GetCharacter(input.Key) is not { } letter || FindAccessKey(letter) is not { } pressed)
        {
            return default;
        }

        if (focus.TakeChange() is { } changed)
        {
            return new InputResult(changed, IsRepeated: true);
        }

        return new InputResult(Activate(pressed));
    }

    private Control? FindAccessKey(char letter)
    {
        foreach (var node in ui.Nodes)
        {
            if (node is Control control && control.AccessKey == letter && ui.CanTakeInput(control))
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Gives the focus to the menu bar until <see cref="Layers.Close"/>. Does nothing without a menu bar, or when the bar has no items.</summary>
    /// <returns>Control that lost the focus with a change, after which the bar gets the focus only by another call. Empty for none.</returns>
    public InputResult FocusBar()
    {
        if (ui.Find(Role.MenuBar) is not { } bar || !ui.CanTakeInput(bar) || FindItemsOf(bar) is not [var first, ..])
        {
            return default;
        }

        if (focus.Lose() is { } changed)
        {
            return new InputResult(changed, IsRepeated: true);
        }

        focus.IsKeyboardUsed = true;

        // At once, for the next key of the same frame
        layers.FocusBar(bar, first);
        layers.Tooltip.FollowFocus(ui);
        return default;
    }

    /// <summary>Drops a chosen item that the last build left out or hid. Chooses the first item after a key has opened a menu, or after Tab has gone to the bar.</summary>
    public void Update()
    {
        if (layers.Chosen != null && (!layers.IsActive || !ui.IsBuilt(layers.Chosen) || layers.Chosen.IsHidden))
        {
            layers.Chosen = null;
        }

        var isBarWithoutItem = layers.IsBarFocused && layers.Chosen == null;

        if (!layers.ChoosesFirst && !isBarWithoutItem)
        {
            return;
        }

        if (FindItems() is [var first, ..])
        {
            layers.Chosen = first;
            layers.ChoosesFirst = false;
            layers.Tooltip.FollowFocus(ui);
        }
    }

    /// <summary>Finds the items of the open menu, or those of the focused menu bar.</summary>
    private List<Control> FindItems()
    {
        var bar = layers.Menu == null ? layers.Bar : null;
        return FindItemsOf(bar);
    }

    /// <summary>Finds the items that are not hidden, in build order. Disabled items can be chosen, but not pressed.</summary>
    /// <param name="bar">Menu bar with the items, or null for those of the open menu.</param>
    private List<Control> FindItemsOf(Control? bar)
    {
        var items = new List<Control>();

        foreach (var node in ui.Nodes)
        {
            if (node is not Control { Role: Role.MenuItem, IsHidden: false } item)
            {
                continue;
            }

            if (bar == null ? item.IsInPopup : item.Container == bar)
            {
                items.Add(item);
            }
        }

        return items;
    }

    /// <summary>Gets the item beside the chosen one, and starts over at the ends.</summary>
    /// <param name="items">Items to choose from.</param>
    /// <param name="step">1 for the next item, or -1 for the previous one.</param>
    private Control? GetNext(List<Control> items, int step)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var index = layers.Chosen == null ? -1 : items.IndexOf(layers.Chosen);

        if (index < 0)
        {
            return step > 0 ? items[0] : items[^1];
        }

        return items[(index + step + items.Count) % items.Count];
    }

    /// <summary>Goes to the next or previous item of the menu bar. From an open menu, also opens the menu there.</summary>
    private void MoveAlong(Control bar, int step)
    {
        var items = FindItemsOf(bar);

        if (layers.Menu == null)
        {
            layers.Chosen = GetNext(items, step);
            return;
        }

        layers.Chosen = layers.Opener;
        var next = GetNext(items, step)!;

        if (next is { OpensPopup: true, IsEnabled: true })
        {
            layers.Open(new ShownMenu(next, IsByKey: true));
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

    /// <summary>Presses an item, unless the item is disabled or was removed.</summary>
    /// <returns>Item that was pressed, or null.</returns>
    private Control? Activate(Control? item)
    {
        if (item == null || !ui.CanTakeInput(item))
        {
            return null;
        }

        item.Press(ui, isByKey: true);
        return item;
    }

    /// <summary>Presses the only item with a letter, or chooses the next one of several. A held letter presses nothing.</summary>
    /// <returns>Item that was pressed, or null.</returns>
    private Control? PressLetter(List<Control> items, in InputEvent input)
    {
        if (GetCharacter(input.Key) is not { } letter || input.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            return null;
        }

        var isAccessKey = items.Exists(item => item.AccessKey == letter);
        var matches = items.FindAll(item => HasLetter(item, letter, isAccessKey));

        if (matches.Count == 0)
        {
            return null;
        }

        if (matches.Count == 1 && input.IsRepeat)
        {
            return null;
        }

        layers.Chosen = GetNext(matches, 1);
        return matches.Count == 1 ? Activate(layers.Chosen) : null;
    }

    /// <summary>Whether a letter chooses an item, by the access key or by the first letter of an item without one.</summary>
    private static bool HasLetter(Control item, char letter, bool isAccessKey)
    {
        if (isAccessKey)
        {
            return item.AccessKey == letter;
        }

        return item.AccessKey == null && item.Name.AsSpan().StartsWith([letter], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets the upper case letter or the digit of a key, or null for any other key.</summary>
    private static char? GetCharacter(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        _ => null,
    };
}
