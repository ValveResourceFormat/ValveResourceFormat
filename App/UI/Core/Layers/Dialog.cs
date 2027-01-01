using System.Drawing;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.UI.Core;

/// <summary>Dialog inside of a window, which takes the input from everything behind. Views derive from <see cref="Dialog{T}"/>.</summary>
public abstract class Dialog
{
    /// <summary>Text in the title of the dialog.</summary>
    public string Title { get; set; }

    /// <summary>Text that says what the dialog is about, for automation and screen readers, or null.</summary>
    public virtual string? Message => null;

    /// <summary>Text above the body that always stays in sight, or null for none.</summary>
    public virtual string? Introduction => null;

    /// <summary>Whether the question still fits what the window shows, asked right before the dialog opens. False cancels the dialog.</summary>
    public virtual bool CanOpen => true;

    /// <summary>Whether closing the window cancels only the dialog, and leaves the window open.</summary>
    public virtual bool KeepsWindowOpen => true;

    /// <summary>Background work that ends with the dialog. The questions and errors of these jobs show over the dialog. Null before the dialog opens.</summary>
    public JobOwner? Jobs { get; private protected set; }

    /// <summary>Job that waits for the answer. Null before the dialog opens.</summary>
    internal Job? Job { get; private protected set; }

    /// <summary>Controls of the body and the buttons.</summary>
    internal Page Page { get; }

    /// <summary>Layout of the frame with everything inside.</summary>
    internal Layout Layout { get; } = new();

    /// <summary>Control around <see cref="Page"/>, or null before the first build.</summary>
    internal Control? Frame { get; set; }

    /// <summary>Button that Enter presses, or null when the last build had none.</summary>
    internal Control? DefaultButton { get; set; }

    /// <summary>Distance that the user has moved the dialog from the middle, at 100% scale.</summary>
    internal Vector2 Offset { get; set; }

    /// <summary>Number of the last focus move while the dialog was the topmost one, or 0 before the first move.</summary>
    internal long LastFocusMove { get; set; }

    /// <summary>Whether the dialog takes no input, as the content behind, until <see cref="UiWindow.UnblockContent"/>.</summary>
    public bool IsBlocked { get; internal set; }

    /// <summary>Whether the dialog was answered or cancelled, or has failed. The next build leaves the dialog out.</summary>
    internal bool IsClosed { get; private protected set; }

    /// <param name="title">Text in the title of the dialog.</param>
    private protected Dialog(string title)
    {
        Title = title;
        Page = new Page(BuildContent, Fail);
    }

    /// <summary>Builds everything that the frame contains.</summary>
    private protected virtual void BuildContent(Ui ui) => DialogControl.BuildContent(ui, this);

    /// <summary>Builds the body, which scrolls when the window is too low.</summary>
    public abstract void Build(Ui ui);

    /// <summary>Builds the buttons from left to right, in a row that always stays in sight.</summary>
    public abstract void BuildButtons(Ui ui);

    /// <summary>Closes the dialog without an answer. The last change of the focused control is lost.</summary>
    public abstract void Cancel();

    /// <summary>Closes the dialog, and passes an error to the job that waits for the answer.</summary>
    private protected abstract void Fail(Exception error);

    /// <summary>Lays out the dialog in the middle of an area, or where the user has moved it. No part leaves the area.</summary>
    /// <param name="area">Place in pixels of the window.</param>
    /// <param name="scale">Scale of the window.</param>
    internal virtual void CalculateLayout(Rectangle area, Scale scale)
    {
        Layout.Calculate(area);

        if (Offset == Vector2.Zero)
        {
            return;
        }

        var place = Frame!.Place;
        var wanted = Vector2.Round(Offset * scale.Factor);
        var x = Math.Max(Math.Min((int)wanted.X, area.Right - place.Right), area.Left - place.Left);
        var y = Math.Max(Math.Min((int)wanted.Y, area.Bottom - place.Bottom), area.Top - place.Top);
        Offset = new Vector2(x, y) / scale.Factor;

        Layout.Calculate(area with { X = area.X + x, Y = area.Y + y });
    }
}
