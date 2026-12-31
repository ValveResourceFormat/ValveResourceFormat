using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Moves the picture of the tabs in a <see cref="TabStrip"/> to new places. A new tab grows from no width, and removed ones shrink to none together.
/// The tabs jump when the bar itself moves, and when several are new at once.
/// </summary>
internal sealed class SlidingRow
{
    private Transition Transition;

    /// <summary>Place of the row in the last picture.</summary>
    private Rectangle Place;

    /// <summary>Left edge of the button behind the row at the start of the transition.</summary>
    private int ButtonStart;

    /// <summary>Left edge of the button behind the row in the last picture.</summary>
    public int ButtonLeft { get; private set; }

    /// <summary>Buffer that <see cref="UpdateOrder"/> swaps with <see cref="Shown"/>.</summary>
    private List<TabButton> NextShown = [];

    /// <summary>Items of the last picture from left to right, with the removed ones that still shrink.</summary>
    public List<TabButton> Shown { get; private set; } = [];

    /// <summary>Whether to build an item of <see cref="Shown"/> again that the row no longer contains. Call after all others are built.</summary>
    public bool ShowsRemoved(Ui ui, TabButton item)
    {
        // A build without the whole row removes all items
        if (item.Tab == null || ui.IsBuilt(item) || !ui.InputSettings.RunsTransitions)
        {
            return false;
        }

        // An item that was out of sight must not shrink into sight
        return item.IsLeaving ? Transition.IsRunning(ui.Time) : item.Shown.IntersectsWith(Place);
    }

    /// <summary>Sets the place of each item in the picture.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="place">Place of the row in the window.</param>
    /// <param name="items">Items of the row at their new places, without the removed ones.</param>
    /// <param name="gap">Space between two items in pixels.</param>
    /// <param name="buttonLeft">Left edge of the button behind the row, which moves together with the items.</param>
    /// <param name="dragged">Item that follows the pointer, or null.</param>
    /// <param name="draggedLeft">Left edge of <paramref name="dragged"/> in the picture.</param>
    public void Animate(Ui ui, Rectangle place, List<TabButton> items, int gap, int buttonLeft, TabButton? dragged, int draggedLeft)
    {
        var newCount = CountNew(items);
        var hasRemoved = UpdateOrder(ui, items);

        if (newCount > 1 || place != Place)
        {
            Transition = default;
        }
        else if (newCount == 1 || hasRemoved || HasMoved(items, dragged))
        {
            foreach (var item in Shown)
            {
                item.Start = item.Shown;
            }

            if (newCount == 0 && items.Count > 0)
            {
                MoveStartsToEdge(items);
            }

            ButtonStart = ButtonLeft;
            Transition = Transition.Start(ui);
        }

        Place = place;

        if (Shown.Count == 0)
        {
            ButtonLeft = buttonLeft;
            return;
        }

        SetTargets(items, gap);

        if (dragged != null)
        {
            dragged.Target = dragged.Place with { X = draggedLeft };
            dragged.Start = dragged.Target;
        }

        var rest = Transition.Update(ui);
        ButtonLeft = buttonLeft + (int)MathF.Round((ButtonStart - buttonLeft) * rest);

        foreach (var item in Shown)
        {
            item.Slide(rest);
        }

        if (Shown.Count > items.Count)
        {
            // Request a build without the removed items, which would stay in memory
            ui.WakeAt(ui.Time);
        }
    }

    private static int CountNew(List<TabButton> items)
    {
        var count = 0;

        foreach (var item in items)
        {
            if (!item.HasPicture)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Puts the removed items behind the ones that they followed in the last picture.</summary>
    /// <returns>Whether an item was removed since the last picture.</returns>
    private bool UpdateOrder(Ui ui, List<TabButton> items)
    {
        var hasRemoved = false;
        var index = 0;
        NextShown.AddRange(items);

        foreach (var item in Shown)
        {
            if (!ui.IsBuilt(item))
            {
                continue;
            }

            if (!item.IsRemoved)
            {
                index = NextShown.IndexOf(item) + 1;
                continue;
            }

            NextShown.Insert(index, item);
            index++;

            hasRemoved |= !item.IsLeaving;
            item.IsLeaving = true;
        }

        (Shown, NextShown) = (NextShown, Shown);
        NextShown.Clear();
        return hasRemoved;
    }

    /// <summary>Whether an item has another place than at the end of the last transition.</summary>
    private static bool HasMoved(List<TabButton> items, TabButton? dragged)
    {
        foreach (var item in items)
        {
            if (item != dragged && item.Target != item.Place)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves all starts to the nearest edge of the row when no item was in sight, which shortens the way.</summary>
    private void MoveStartsToEdge(List<TabButton> items)
    {
        var left = items[0].Start.Left;
        var right = items[^1].Start.Right;
        var distance = 0;

        if (right < Place.Left)
        {
            distance = Place.Left - right;
        }
        else if (left > Place.Right)
        {
            distance = Place.Right - left;
        }

        foreach (var item in items)
        {
            item.Start = item.Start with { X = item.Start.X + distance };
        }
    }

    /// <summary>Sets the target of each item, and the start of a new one. New and removed items have the width -gap, which cancels the gap beside them.</summary>
    private void SetTargets(List<TabButton> items, int gap)
    {
        var first = Shown.Find(static item => item.HasPicture);
        var startLeft = first?.Shown.Left ?? Shown[0].Place.Left;
        var targetLeft = items.Count > 0 ? items[0].Place.Left : Shown[0].Shown.Left;

        foreach (var item in Shown)
        {
            if (item.HasPicture)
            {
                startLeft = item.Shown.Right + gap;
            }
            else
            {
                item.Start = new Rectangle(startLeft, Place.Y, -gap, Place.Height);
                item.HasPicture = true;
                item.IsGrowing = true;
            }

            item.Target = item.IsRemoved ? new Rectangle(targetLeft, Place.Y, -gap, Place.Height) : item.Place;
            targetLeft = item.Target.Right + gap;
        }
    }
}
