using System.Drawing;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Mouse and keyboard that drag, pan and zoom a flat picture. The first pressed button drags until its own release.
/// UI thread only.
/// </summary>
/// <param name="values">Values of the viewer, for posting changes.</param>
/// <param name="panZoom">Zoom and place, which change on the viewer thread.</param>
/// <param name="resetZoom">Callback for Ctrl+0, on the viewer thread.</param>
internal class PanZoomInput(ViewerValues values, PanZoom panZoom, Action resetZoom) : IViewportInput
{
    /// <summary>Distance in pixels for each notch of the wheel. Twice that with Alt.</summary>
    private const float PanStep = 50f;

    /// <summary>Speed of a held key in pixels per second. Twice that with Ctrl, and four times with Shift.</summary>
    private const float KeySpeed = 300f;

    /// <summary>Turn of the wheel since the last whole notch, in notches.</summary>
    private float WheelRest;

    /// <summary>Held keys that move the picture.</summary>
    private readonly HashSet<Key> HeldKeys = [];

    /// <summary>Last velocity sent to the viewer, in pixels per second.</summary>
    private Vector2 Velocity;

    /// <summary>Button of the current drag, or null.</summary>
    private MouseButton? DragButton;

    /// <summary>Whether a button is held that was pressed on the picture.</summary>
    protected bool IsPressed => DragButton != null;

    /// <summary>Last pixel of the picture under the pointer during a drag.</summary>
    private Point DragPosition;

    /// <summary>Raised when the user presses Ctrl+S. Without a listener, the key goes on to the app or moves the picture.</summary>
    public event Action? SaveRequested;

    public bool IsFullscreen { get; set; }

    public bool TakesMiddleButton => true;

    public int DragDistance { get; set; }

    /// <summary>Does the same as Ctrl+0.</summary>
    public void ResetZoom() => values.Send(resetZoom);

    public virtual bool OnInput(in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                if (DragButton != null)
                {
                    Drag(input);
                }

                return false;

            case InputKind.ButtonPressed:
                if (DragButton == null)
                {
                    DragButton = input.Button;
                    BeginDrag(input);
                }

                return true;

            case InputKind.ButtonReleased:
                if (input.Button == DragButton)
                {
                    DragButton = null;
                    EndDrag(input);
                }

                return true;

            case InputKind.WheelTurned:
                TurnWheel(input);
                return false;

            case InputKind.KeyPressed:
                return PressKey(input);

            case InputKind.KeyReleased:
                HeldKeys.Remove(input.Key);
                UpdateVelocity(input.Modifiers);
                return false;

            case InputKind.FocusLost or InputKind.ReleasesLost:
                if (DragButton != null)
                {
                    DragButton = null;
                    CancelDrag();
                }

                HeldKeys.Clear();
                UpdateVelocity(KeyModifiers.None);
                return false;

            default:
                return false;
        }
    }

    /// <summary>Handles the press of the button that begins a drag.</summary>
    protected virtual void BeginDrag(in InputEvent input) => DragPosition = input.Position;

    /// <summary>Handles each movement during a drag.</summary>
    protected virtual void Drag(in InputEvent input)
    {
        if (input.Position == DragPosition)
        {
            return;
        }

        var distance = new Vector2(input.Position.X - DragPosition.X, input.Position.Y - DragPosition.Y);
        DragPosition = input.Position;
        values.Send(() => panZoom.Drag(distance));
    }

    /// <summary>Handles the release of the button that began the drag.</summary>
    protected virtual void EndDrag(in InputEvent input)
    {
    }

    /// <summary>Ends a drag whose release may never arrive.</summary>
    protected virtual void CancelDrag()
    {
    }

    private void TurnWheel(in InputEvent input)
    {
        var notches = UserInput.CountWheelNotches(ref WheelRest, input.Wheel.Y);

        if (notches == 0)
        {
            return;
        }

        var step = (input.Modifiers & KeyModifiers.Alt) != 0 ? 2 * PanStep : PanStep;

        if ((input.Modifiers & KeyModifiers.Shift) != 0)
        {
            Pan(new Vector2(0, -notches * step));
        }
        else if ((input.Modifiers & KeyModifiers.Ctrl) != 0)
        {
            Pan(new Vector2(-notches * step, 0));
        }
        else
        {
            var point = new Vector2(input.Position.X, input.Position.Y);
            values.Send(() => panZoom.ZoomBy(notches, point));
        }
    }

    private void Pan(Vector2 distance) => values.Send(() => panZoom.PanBy(distance));

    /// <returns>Whether the view uses the key.</returns>
    protected virtual bool PressKey(in InputEvent input)
    {
        switch (input.Key)
        {
            case Key.D0 when input.Modifiers == KeyModifiers.Ctrl:
                if (!input.IsRepeat)
                {
                    ResetZoom();
                }

                return true;

            case Key.S when input.Modifiers == KeyModifiers.Ctrl && SaveRequested != null:
                if (!input.IsRepeat)
                {
                    SaveRequested();
                }

                return true;

            // Some keyboards type the plus sign with Shift
            case Key.Plus when (input.Modifiers & ~KeyModifiers.Shift) == KeyModifiers.Ctrl:
                values.Send(() => panZoom.ZoomBy(1));
                return true;

            case Key.Minus when input.Modifiers == KeyModifiers.Ctrl:
                values.Send(() => panZoom.ZoomBy(-1));
                return true;
        }

        // A held key goes on to move the picture when Ctrl or Alt is pressed later
        var isMoveKey = GetDirection(input.Key) != Vector2.Zero && (HeldKeys.Contains(input.Key) || !IsAppShortcut(input));

        // A repeated key can have gone down as a shortcut, or before the view got the focus
        if (isMoveKey && !input.IsRepeat)
        {
            HeldKeys.Add(input.Key);
        }

        UpdateVelocity(input.Modifiers);
        return isMoveKey;
    }

    /// <summary>Whether a key of <see cref="GetDirection"/> is a shortcut of the app with these modifiers.</summary>
    private bool IsAppShortcut(in InputEvent input) => input.Modifiers switch
    {
        KeyModifiers.Ctrl => AppShortcuts.UsesCtrlWith(input.Key, IsFullscreen),
        KeyModifiers.Alt => input.Key is Key.Left or Key.Right,
        _ => false,
    };

    /// <param name="modifiers">All modifiers that are held now.</param>
    private void UpdateVelocity(KeyModifiers modifiers)
    {
        var direction = Vector2.Zero;

        foreach (var key in HeldKeys)
        {
            direction += GetDirection(key);
        }

        // W and Up together are no faster than one of them
        direction = Vector2.Clamp(direction, -Vector2.One, Vector2.One);

        var speed = KeySpeed;

        if ((modifiers & KeyModifiers.Shift) != 0)
        {
            speed *= 4;
        }
        else if ((modifiers & KeyModifiers.Ctrl) != 0)
        {
            speed *= 2;
        }

        var velocity = direction * speed;

        if (velocity != Velocity)
        {
            Velocity = velocity;
            values.Send(() => panZoom.SetVelocity(velocity));
        }
    }

    /// <summary>Gets the direction in which a key moves the view over the picture, or zero for any other key.</summary>
    private static Vector2 GetDirection(Key key) => key switch
    {
        Key.W or Key.Up => -Vector2.UnitY,
        Key.A or Key.Left => -Vector2.UnitX,
        Key.S or Key.Down => Vector2.UnitY,
        Key.D or Key.Right => Vector2.UnitX,
        _ => Vector2.Zero,
    };
}
