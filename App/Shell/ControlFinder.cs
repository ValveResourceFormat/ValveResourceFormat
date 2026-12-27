using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Finds and operates controls of the main window like a user, for tests and automation. Any thread can call this class.</summary>
internal sealed class ControlFinder(Application app, UiThread uiThread)
{
    /// <summary>Name for <c>group</c> that finds the controls outside of all groups.</summary>
    private const string NoGroup = "none";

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
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, app.Stopping);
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

#pragma warning disable CA1031 // The caller gets every exception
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
#pragma warning restore CA1031
        }
    }

    /// <summary>Lists the controls in reading order after the next frame.</summary>
    /// <param name="name">Whole name, or null for any.</param>
    /// <param name="group">Title of the group, <see cref="NoGroup"/>, or null for any.</param>
    /// <param name="role">Kind of the control, or null for any.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    public Task<List<ControlEntry>> Find(string? name = null, string? group = null, Role? role = null, CancellationToken cancellationToken = default)
        => WaitFor(() => GetMatches(name, group, role), cancellationToken);

    /// <summary>Waits until at least one control fits, and lists the controls that fit.</summary>
    /// <inheritdoc cref="Find"/>
    public Task<List<ControlEntry>> WaitForAny(string? name = null, string? group = null, Role? role = null, CancellationToken cancellationToken = default)
    {
        return WaitFor(() =>
        {
            var matches = GetMatches(name, group, role);
            return matches.Count > 0 ? matches : null;
        }, cancellationToken);
    }

    /// <summary>Performs an action on a control, and waits for the frame with the result.</summary>
    /// <param name="name">Whole name of the control.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="value">New value for <see cref="ControlAction.Set"/>, or null.</param>
    /// <param name="group">Title of the group, <see cref="NoGroup"/>, or null for any.</param>
    /// <param name="role">Kind of the control, or null for any.</param>
    /// <param name="index">Index in the list from <see cref="Find"/>, or null when only one control fits.</param>
    /// <param name="cancellationToken">Token that ends the wait.</param>
    /// <returns>New state of the control, or null when the action removed the control. The task fails with the error of a tab that failed meanwhile.</returns>
    /// <exception cref="ArgumentException">No single control fits, a user could not reach the control, or the control does not support the action.</exception>
    public async Task<ControlEntry?> Use(string name, ControlAction action, string? value = null, string? group = null, Role? role = null, int? index = null, CancellationToken cancellationToken = default)
    {
        Tab? tab = null;

        var used = await WaitFor(() =>
        {
            // The content of a tab that has failed already only shows the error
            tab = app.ActiveTab is { Error: null } ? app.ActiveTab : null;

            var control = FindReachable(name, action, group, role, index);
            ThrowIfInvalid(control, name, action, value);

            // Show the change, even when the action fails halfway or nobody waits for the next frame
            app.UiQueue.Wake();

            if (!Window.Act(control, action, value))
            {
                // Name the reason when the last change of another control has removed, disabled or hidden this one
                FindReachable(name, action, group, role, index);
                throw new ArgumentException($"'{name}' has no action '{JsonNamingPolicy.SnakeCaseLower.ConvertName(action.ToString())}'.");
            }

            return control;
        }, cancellationToken);

        var controls = await Find(cancellationToken: cancellationToken);

        if (tab?.Error != null)
        {
            ExceptionDispatchInfo.Throw(tab.Error);
        }

        return controls.Find(control => control.IsSameControl(used));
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
#endif

    private List<ControlEntry> GetMatches(string? name, string? group, Role? role)
        => Window.Describe().FindAll(control => Fits(control, name, group, role));

    private static bool Fits(ControlEntry control, string? name, string? group, Role? role)
    {
        var fitsName = name == null || control.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        var fitsGroup = group == null || (control.Group ?? NoGroup).Equals(group, StringComparison.OrdinalIgnoreCase);
        return fitsName && fitsGroup && (role == null || control.Role == role);
    }

    private ControlEntry FindSingle(string name, string? group, Role? role, int? index)
    {
        var matches = GetMatches(name, group, role);

        if (matches.Count == 0)
        {
            var ofRole = role == null ? null : " of that kind";
            var inGroup = group == null ? null : $" in group '{group}'";
            var changeable = Window.Describe().Where(static control => control.Role != Role.Label).Select(static control => control.Name).Distinct();
            throw new ArgumentException($"No control{ofRole} named '{name}'{inGroup}. This tab has: {string.Join(", ", changeable)}.");
        }

        return Select(matches, name, index);
    }

    /// <summary>Finds the control that fits, and checks that a user could do the action. Scrolling also reaches a disabled control.</summary>
    private ControlEntry FindReachable(string name, ControlAction action, string? group, Role? role, int? index)
    {
        var control = FindSingle(name, group, role, index);

        var isDisabled = !control.IsEnabled && action != ControlAction.ScrollIntoView;

        if (control.IsHidden || isDisabled)
        {
            var state = control.IsHidden ? "hidden" : "disabled";
            throw new ArgumentException($"'{name}' is {state}, so a user cannot change it.");
        }

        if (control.IsCovered)
        {
            throw new ArgumentException($"'{name}' is behind an open menu, so a user cannot reach it.");
        }

        if (Window.IsBlocked)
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

            // Neither a hidden control counts, nor an open menu, which has the name of its title and no actions
            var usable = matches.FindAll(static match => !match.IsHidden && match.Role != Role.Menu);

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

    private static void ThrowIfInvalid(ControlEntry control, string name, ControlAction action, string? value)
    {
        if (control.Role == Role.Label && action != ControlAction.ScrollIntoView)
        {
            throw new ArgumentException($"'{name}' is read-only text.");
        }

        if (control.Role == Role.TextField && action == ControlAction.Set && value == null)
        {
            throw new ArgumentException($"'value' must be a string for '{name}'.");
        }

        var isAtEnd = action switch
        {
            ControlAction.LineUp or ControlAction.PageUp => control.ScrollPosition == 0,
            ControlAction.LineDown or ControlAction.PageDown => control.ScrollPosition == control.ScrollRange,
            _ => false,
        };

        if (isAtEnd && control.Role is Role.ScrollArea or Role.Menu)
        {
            throw new ArgumentException($"'{name}' does not scroll any further.");
        }
    }
}
