using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Receiver of the mouse and keyboard for a <c>ui.Viewport</c>, such as a viewer. UI thread only.</summary>
public interface IViewportInput
{
    /// <summary>Whether the user moves through the picture, and Alt+Space must not open the system menu.</summary>
    bool IsMoving => false;

    /// <summary>Whether the window should hide the pointer, and send every mouse input to the viewport.</summary>
    bool WantsPointer => false;

    /// <summary>Whether a pointer hidden during a drag shows again at the last visible place instead of the press.</summary>
    bool KeepsPointerPlace => false;

    /// <summary>Whether the viewport gets the middle button, which never moves the focus.</summary>
    bool TakesMiddleButton => false;

    /// <summary>Whether Escape ends something in the picture now, such as a drag, before it leaves fullscreen or the viewport.</summary>
    bool TakesEscape => false;

    /// <summary>Distance in pixels that the pointer moves with a held button before a drag starts. Set in each build.</summary>
    int DragDistance { get; set; }

    /// <summary>Whether the picture fills the display, where the shortcuts of the app don't work. Set in each build.</summary>
    bool IsFullscreen { get; set; }

    /// <summary>
    /// Called when the window begins or ends to hide the pointer.
    /// The window waits until the viewport has the focus and is under the pointer.
    /// </summary>
    void OnPointerHeld(bool isHeld)
    {
    }

    /// <summary>
    /// Called in each frame of the window with the place of the pointer over the picture, also an unchanged one.
    /// Null once the pointer has left, or a menu, dialog or other control covers the picture.
    /// </summary>
    /// <param name="position">Position in pixels of the picture.</param>
    void OnPointerOver(Point? position)
    {
    }

    /// <summary>
    /// Handles keys while the viewport has the focus, the wheel over the picture, and the mouse buttons.
    /// Moves arrive only while a button is held or the pointer is hidden. After <see cref="InputKind.FocusLost"/> or <see cref="InputKind.ReleasesLost"/>, nothing is held any more.
    /// </summary>
    /// <param name="input">Input with <see cref="InputEvent.Position"/> in pixels of the picture.</param>
    /// <returns>Whether a key is used. Any other key goes on to the controls around and the shortcuts.</returns>
    bool OnInput(in InputEvent input);
}
