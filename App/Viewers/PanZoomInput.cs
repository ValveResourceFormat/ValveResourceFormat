using System.Drawing;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Mouse and keyboard that drag, pan and zoom a flat picture. UI thread only.</summary>
/// <param name="values">Values of the viewer, for posting changes.</param>
/// <param name="panZoom">Zoom and place, which change on the viewer thread.</param>
internal sealed class PanZoomInput(ViewerValues values, PanZoom panZoom) : IViewportInput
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

    /// <summary>Button that drags the picture, or null.</summary>
    private MouseButton? DragButton;

    /// <summary>Last pixel of the picture under the pointer during a drag.</summary>
    private Point DragPosition;

    public bool IsFullscreen { get; set; }

    public bool TakesMiddleButton => true;

    public int DragDistance { get; set; }

    /// <summary>Glides to a zoom of 1.</summary>
    public void ResetZoom() => values.Send(panZoom.Reset);

    public bool OnInput(in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                Drag(input.Position);
                return false;

            case InputKind.ButtonPressed:
                if (DragButton == null)
                {
                    DragButton = input.Button;
                    DragPosition = input.Position;
                }

                return true;

            case InputKind.ButtonReleased:
                if (input.Button == DragButton)
                {
                    DragButton = null;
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
                DragButton = null;
                HeldKeys.Clear();
                UpdateVelocity(KeyModifiers.None);
                return false;

            default:
                return false;
        }
    }

    private void Drag(Point position)
    {
        if (DragButton == null || position == DragPosition)
        {
            return;
        }

        var distance = new Vector2(position.X - DragPosition.X, position.Y - DragPosition.Y);
        DragPosition = position;
        values.Send(() => panZoom.Drag(distance));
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
    private bool PressKey(in InputEvent input)
    {
        switch (input.Key)
        {
            case Key.D0 when input.Modifiers == KeyModifiers.Ctrl:
                if (!input.IsRepeat)
                {
                    ResetZoom();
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
