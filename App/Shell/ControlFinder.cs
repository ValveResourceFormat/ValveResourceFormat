using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Finds and operates controls of the main window like a user, for tests and automation. Any thread can call this class.</summary>
internal sealed class ControlFinder(Application app, UiThread uiThread)
{
    /// <summary>Name for <c>group</c> that finds the controls outside of all groups.</summary>
    public const string NoGroup = "none";

    /// <summary>Content of the main window. UI thread only.</summary>
    private UiWindow Window => app.Windows[0].Content;

    /// <summary>
    /// Calls <paramref name="find"/> on the UI thread after each frame, until the callback returns a value or throws.
    /// Closing the app cancels the wait.
    /// </summary>
    /// <param name="find">Callback that returns the value, or null to wait for another frame.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    public async Task<T> WaitFor<T>(Func<T?> find, CancellationToken cancellationToken = default) where T : class
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, app.Closing.Stopping);
        var found = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        await app.UiQueue.Run(() =>
        {
            uiThread.FrameEnded += OnFrameEnded;
            return true;
        }, ending.Token);

        return await found.Task.WaitAsync(ending.Token);

        void OnFrameEnded()
        {
            uiThread.FrameEnded -= OnFrameEnded;

            // A cancelled call must not press a button any more
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                if (find() is { } value)
                {
                    found.SetResult(value);
                }
                else
                {
                    uiThread.FrameEnded += OnFrameEnded;
                }
            }
            catch (Exception e)
            {
                found.SetException(e);
            }
        }
    }

    /// <summary>Describes the controls that fit in reading order after the next frame.</summary>
    /// <param name="describe">Callback that describes a control and its rows. A control of an earlier frame can be gone, and has no rows then.</param>
    /// <param name="name">Whole name, or null for any.</param>
    /// <param name="group">Title of the group, <see cref="NoGroup"/>, or null for any.</param>
    /// <param name="role">Kind of the control, or null for any.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    public Task<List<T>> Find<T>(Converter<ControlEntry, T> describe, string? name, string? group, Role? role, CancellationToken cancellationToken = default)
        => WaitFor(() => FindAll(Window.Describe(), name, group, role).ConvertAll(describe), cancellationToken);

    /// <summary>Waits until at least one control fits, and describes the controls that fit.</summary>
    /// <inheritdoc cref="Find"/>
    public Task<List<T>> WaitForAny<T>(Converter<ControlEntry, T> describe, string? name, string? group, Role? role, CancellationToken cancellationToken = default)
    {
        return WaitFor(() =>
        {
            var matches = FindAll(Window.Describe(), name, group, role);
            return matches.Count > 0 ? matches.ConvertAll(describe) : null;
        }, cancellationToken);
    }

    /// <summary>Performs an action on a control, and describes the control in the frame with the result.</summary>
    /// <param name="describe">Callback that describes the new state of the control and its rows.</param>
    /// <param name="name">Whole name of the control.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <param name="group">Title of the group, <see cref="NoGroup"/>, or null for any.</param>
    /// <param name="role">Kind of the control, or null for any.</param>
    /// <param name="index">Index in the list from <see cref="Find"/>, or null when only one control fits.</param>
    /// <param name="item">Index of the row in a list that the action is for, or null for the control.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    /// <returns>Result of <paramref name="describe"/>, or null when the action removed the control. The task fails with the error of a tab or its viewer that failed meanwhile.</returns>
    /// <exception cref="ArgumentException">No single control fits, a user could not reach the control, or the control does not support the action.</exception>
    public async Task<T?> Use<T>(Converter<ControlEntry, T> describe, string name, ControlAction action, string? value = null, string? group = null, Role? role = null, int? index = null, int? item = null, CancellationToken cancellationToken = default) where T : class
    {
        Tab? tab = null;
        Exception? earlierError = null;
        StartedWork? work = null;
        T? description = null;

        var used = await WaitFor(() =>
        {
            tab = app.ActiveTab;
            work = new StartedWork(app, tab);
            earlierError = GetError(tab);

            var control = FindReachable(name, action, group, role, index);
            ThrowIfInvalid(control, name, action);
            ThrowIfInvalidRow(control, name, action, item);

            // Show the change, even when the action fails halfway or nobody waits for the next frame
            app.UiQueue.Wake();

            if (!Window.Act(control, action, value, item))
            {
                // Name the reason when the last change of another control has removed, disabled or hidden this one
                FindReachable(name, action, group, role, index);

                if (action == ControlAction.Set && control.Role == Role.Dropdown && value != null)
                {
                    throw new ArgumentException($"'{name}' has no item '{value}'.");
                }

                if (action == ControlAction.Set && GetExpectedValue(control, item) is { } expected)
                {
                    throw new ArgumentException($"'value' must be {expected} for '{name}'.");
                }

                throw new ArgumentException($"'{name}' has no action '{JsonNamingPolicy.SnakeCaseLower.ConvertName(action.ToString())}'.");
            }

            work.Collect();
            return control;
        }, cancellationToken);

        await WaitFor(() =>
        {
            if (!work!.HasEnded)
            {
                return null;
            }

            if (Window.Describe().Find(used.IsSameControl) is { } control)
            {
                description = describe(control);
            }

            return work;
        }, cancellationToken);

        var error = GetError(tab);

        if (error != null && error != earlierError)
        {
            ExceptionDispatchInfo.Throw(error);
        }

        return description;

        static Exception? GetError(Tab? tab) => tab?.Error ?? tab?.ViewerError;
    }

#if DEBUG
    /// <summary>Describes the innermost box at a position after the next frame.</summary>
    /// <param name="position">Position in pixels of the window.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    /// <exception cref="ArgumentException">The position is outside of the window.</exception>
    public Task<LayoutInspection> InspectLayout(Point position, CancellationToken cancellationToken = default)
    {
        return WaitFor(() =>
        {
            if (Window.InspectLayout(position) is { } layout)
            {
                return layout;
            }

            var size = Window.DrawList.Size;
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The point {position.X}, {position.Y} is outside of the window. 'x' must be from 0 to {size.Width - 1}, and 'y' from 0 to {size.Height - 1}."));
        }, cancellationToken);
    }

    /// <summary>Describes the box of a control after the next frame. The control can be disabled or behind a menu.</summary>
    /// <returns>Box of the control, with the boxes around and inside.</returns>
    /// <exception cref="ArgumentException">No single control fits, or the control is hidden.</exception>
    /// <inheritdoc cref="Use"/>
    public Task<LayoutInspection> InspectLayout(string name, string? group = null, Role? role = null, int? index = null, CancellationToken cancellationToken = default)
    {
        return WaitFor(() =>
        {
            var control = FindSingle(name, group, role, index);

            if (control.IsHidden)
            {
                throw new ArgumentException($"'{name}' is hidden, so it has no place in the layout.");
            }

            return Window.InspectLayout(control);
        }, cancellationToken);
    }

    /// <summary>Searches the window for missing names, and for content and texts that don't fit, after the next frame.</summary>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    public Task<LayoutFindings> CheckLayout(CancellationToken cancellationToken = default) => WaitFor(Window.CheckLayout, cancellationToken);
#endif

    private static List<ControlEntry> FindAll(List<ControlEntry> controls, string? name, string? group, Role? role)
        => controls.FindAll(control => Fits(control, name, group, role));

    private static bool Fits(ControlEntry control, string? name, string? group, Role? role)
    {
        var fitsName = name == null || control.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        var fitsGroup = group == null || (control.Group ?? NoGroup).Equals(group, StringComparison.OrdinalIgnoreCase);
        return fitsName && fitsGroup && (role == null || control.Role == role);
    }

    /// <summary>Lists the controls that fit, which are at least one.</summary>
    /// <param name="controls">Controls to choose from.</param>
    /// <param name="name">Whole name of the control.</param>
    /// <param name="group">Title of the group, <see cref="NoGroup"/>, or null for any.</param>
    /// <param name="role">Kind of the control, or null for any.</param>
    /// <exception cref="ArgumentException">No control fits.</exception>
    public static List<ControlEntry> GetMatches(List<ControlEntry> controls, string name, string? group, Role? role = null)
    {
        var matches = FindAll(controls, name, group, role);

        if (matches.Count == 0)
        {
            var ofRole = role == null ? null : " of that kind";
            var inGroup = group == null ? null : $" in group '{group}'";
            var changeable = controls.Where(static control => control.Role != Role.Label).Select(static control => control.Name).Distinct();
            throw new ArgumentException($"No control{ofRole} named '{name}'{inGroup}. This tab has: {string.Join(", ", changeable)}.");
        }

        return matches;
    }

    /// <summary>Throws for a control that is hidden or disabled.</summary>
    /// <param name="control">Control to check.</param>
    /// <param name="name">Name from the caller.</param>
    /// <exception cref="ArgumentException">A user could not change the control.</exception>
    public static void ThrowIfUnusable(ControlEntry control, string name)
    {
        if (control.IsHidden || !control.IsEnabled)
        {
            var state = control.IsHidden ? "hidden" : "disabled";
            throw new ArgumentException($"'{name}' is {state}, so a user cannot change it.");
        }
    }

    private ControlEntry FindSingle(string name, string? group, Role? role, int? index)
        => Select(GetMatches(Window.Describe(), name, group, role), name, index);

    /// <summary>Finds the control that fits, and checks that a user could do the action. Scrolling also reaches a disabled control.</summary>
    private ControlEntry FindReachable(string name, ControlAction action, string? group, Role? role, int? index)
    {
        var control = FindSingle(name, group, role, index);

        if (control.IsHidden || action != ControlAction.ScrollIntoView)
        {
            ThrowIfUnusable(control, name);
        }

        if (control.IsCovered)
        {
            throw new ArgumentException($"'{name}' is behind an open menu or dialog, so a user cannot reach it.");
        }

        if (Window.HasNativeDialog)
        {
            throw new ArgumentException($"A file dialog is open, so a user cannot reach '{name}'.");
        }

        return control;
    }

    /// <summary>Selects the control at an index, or the only one.</summary>
    private static ControlEntry Select(List<ControlEntry> matches, string name, int? index)
    {
        if (index < matches.Count)
        {
            return matches[index.Value];
        }

        if (index == null)
        {
            if (matches.Count == 1)
            {
                return matches[0];
            }

            // Hidden controls don't count. Groups, menus and dialogs only have the name of a title.
            // A splitter has the name of a side, and an open list the one of the dropdown.
            var usable = matches.FindAll(static match => !match.IsHidden && match.Role is not (Role.Group or Role.Menu or Role.Dialog or Role.Separator or Role.ListBox));

            if (usable.Count == 1)
            {
                return usable[0];
            }

            if (matches.Exists(match => match.Group != matches[0].Group))
            {
                throw new ArgumentException($"'{name}' is in more than one group: {string.Join(", ", matches.Select(static match => match.Group ?? NoGroup))}. Pass 'group'.");
            }
        }

        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'index' must be from 0 to {matches.Count - 1} for '{name}', in the order of find_controls."));
    }

    /// <summary>Describes the value that <see cref="ControlAction.Set"/> takes, or returns null for a control without a value.</summary>
    /// <param name="control">Control that did not take the value.</param>
    /// <param name="item">Index of the row that the value was for, or null for the control.</param>
    private static string? GetExpectedValue(ControlEntry control, int? item) => control.Role switch
    {
        Role.Tree or Role.ListBox when item is { } row && control.GetRows(row, 1) is [{ IsChecked: not null }] => "true or false",
        Role.TextField when control.Value != null => "a string",
        Role.NumberField when control.Number is { IsWhole: true } => "an integer",
        Role.NumberField => "a number",
        Role.Vector => "a number for each field, with spaces between them",
        Role.Slider or Role.Separator when control.Number != null => "a number from 0 to 1",
        Role.Checkbox => "true or false",
        Role.Dropdown => "the text of an item",
        _ => null,
    };

    private static void ThrowIfInvalid(ControlEntry control, string name, ControlAction action)
    {
        if (control.Role == Role.Label && action != ControlAction.ScrollIntoView)
        {
            throw new ArgumentException($"'{name}' is read-only text.");
        }

        var isAtEnd = action switch
        {
            ControlAction.LineUp or ControlAction.PageUp => control.ScrollPosition == 0,
            ControlAction.LineDown or ControlAction.PageDown => control.ScrollPosition == control.ScrollRange,
            _ => false,
        };

        if (isAtEnd && control.Role is Role.ScrollArea or Role.Tree or Role.Table or Role.ListBox or Role.Menu or Role.Grid)
        {
            throw new ArgumentException($"'{name}' does not scroll any further.");
        }
    }

    /// <summary>Checks that a list has the row, and that the action fits to what the row shows.</summary>
    private static void ThrowIfInvalidRow(ControlEntry control, string name, ControlAction action, int? item)
    {
        if (item == null)
        {
            if (control.HasRows && action is ControlAction.Select or ControlAction.Toggle or ControlAction.Open or ControlAction.Expand or ControlAction.Collapse or ControlAction.Menu)
            {
                throw new ArgumentException($"Pass the index of a row of '{name}' as 'item'.");
            }

            return;
        }

        if (!control.HasRows)
        {
            throw new ArgumentException($"'{name}' has no rows, so it takes no 'item'.");
        }

        if (control.GetRows(item.Value, 1) is not [var row])
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'item' must be from 0 to {control.Total - 1} for '{name}'."));
        }

        if (action == ControlAction.Press && row.ButtonDisabledReason is { } reason)
        {
            throw new ArgumentException($"The button of '{row.Text}' is disabled: {reason}");
        }

        if (action == ControlAction.Expand && row.IsExpanded != false)
        {
            throw new ArgumentException($"'{row.Text}' is expanded already or has no rows inside.");
        }

        if (action == ControlAction.Collapse && row.IsExpanded != true)
        {
            throw new ArgumentException($"'{row.Text}' is collapsed already or has no rows inside.");
        }
    }
}
