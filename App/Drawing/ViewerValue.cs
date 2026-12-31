namespace ValveResourceFormat.App.Drawing;

/// <summary>Entry of <see cref="ViewerValues"/>, for a value of any type.</summary>
internal abstract class ViewerValue
{
    /// <summary>Copies the value of the viewer. Viewer thread only, inside of the lock of <see cref="ViewerValues"/>.</summary>
    /// <returns>Whether the value differs from the last copy.</returns>
    public abstract bool Publish();

    /// <summary>Shows the last copy to the UI. UI thread only, inside of the lock of <see cref="ViewerValues"/>.</summary>
    public abstract void Take();
}
