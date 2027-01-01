namespace ValveResourceFormat.UI.Core;

/// <summary>Parts of the picture in a <c>ui.Viewport</c> as rows for automation and screen readers, such as graph nodes. UI thread only.</summary>
public interface IViewportRows
{
    int Count { get; }

    /// <summary>Describes a row.</summary>
    /// <param name="row">Index below <see cref="Count"/>.</param>
    RowEntry Describe(int row);

    /// <summary>Handles an action on a row.</summary>
    /// <param name="action">Action to perform.</param>
    /// <param name="row">Index below <see cref="Count"/>.</param>
    /// <returns>Whether the row supports the action.</returns>
    bool Act(ControlAction action, int row);
}
