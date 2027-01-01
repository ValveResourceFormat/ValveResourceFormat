using System.Drawing;
using ValveResourceFormat.Renderer.Input;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Input of the user for one frame of a viewer.</summary>
internal record struct FrameInput
{
    /// <summary>Keys and mouse buttons that were held at any time since the last frame.</summary>
    public TrackedKeys Keys;

    /// <summary>Movement of the mouse with a button or while the pointer is hidden, in pixels or steps of the mouse.</summary>
    public Vector2 Distance;

    /// <summary>Notches that the wheel turned, positive away from the user.</summary>
    public float WheelNotches;

    /// <summary>Whether the pointer is hidden and held in the view.</summary>
    public bool HoldsPointer;

    /// <summary>
    /// Pixel of the picture under the pointer, or the last one while the pointer is hidden. Outside of the picture only while the user drags a handle.
    /// Null while the pointer is elsewhere, and while a button turns the camera.
    /// </summary>
    public Point? Pointer;
}
