using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Value of a viewer that a control shows and changes on the UI thread.
/// A choice of the user stays until the viewer has applied it, so older copies never move the control back.
/// </summary>
/// <param name="owner">All values of the viewer.</param>
/// <param name="read">Callback that returns the value, on the viewer thread after each frame.</param>
/// <param name="change">Callback that applies a choice of the user on the viewer thread, or null for a read-only value.</param>
/// <param name="hold">Callback for the start and the end of a drag on the viewer thread, or null.</param>
internal sealed class ViewerValue<T>(ViewerValues owner, Func<T> read, Action<T>? change, Action<bool>? hold) : ViewerValue, IValue<T>
{
    /// <summary>Last copy from the viewer thread.</summary>
    private T Published = default!;

    /// <summary>Value of <see cref="Published"/> at the last <see cref="Take"/>.</summary>
    private T Taken = default!;

    /// <summary>Last choice of the user.</summary>
    private T Chosen = default!;

    /// <summary>Number of <see cref="Chosen"/> from <see cref="ViewerValues.Send"/>, or 0 before the first choice.</summary>
    private long ChosenNumber;

    public T Value => owner.IsApplied(ChosenNumber) ? Taken : Chosen;

    public void Set(T value)
    {
        if (change == null)
        {
            throw new InvalidOperationException("The value is read-only.");
        }

        Chosen = value;
        ChosenNumber = owner.Send(() => change(value));
    }

    public void SetHeld(bool isHeld)
    {
        if (hold != null)
        {
            owner.Send(() => hold(isHeld));
        }
    }

    public override bool Publish()
    {
        var value = read();
        var isNew = !EqualityComparer<T>.Default.Equals(value, Published);
        Published = value;
        return isNew;
    }

    public override void Take() => Taken = Published;
}
