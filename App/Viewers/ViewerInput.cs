using System.Drawing;
using System.Threading;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Mouse and keyboard of a 3D view. The UI thread decides at once whether the view uses a key.
/// The viewer takes the held keys and the movement with each frame.
/// </summary>
/// <param name="pictures">Pictures of the view, which know whether the view runs.</param>
/// <param name="isWalking">Whether the user walks as a player instead of flying.</param>
/// <param name="hasMouseLook">Whether the mouse turns the camera without a button.</param>
internal sealed class ViewerInput(ViewerPictures pictures, ViewerValue<bool> isWalking, ViewerValue<bool> hasMouseLook) : IViewportInput
{
    private const TrackedKeys ModifierKeys = TrackedKeys.Shift | TrackedKeys.Control | TrackedKeys.Alt;
    private const TrackedKeys DirectionKeys = TrackedKeys.W | TrackedKeys.A | TrackedKeys.S | TrackedKeys.D;

    /// <summary>Lock for <see cref="Next"/>, <see cref="Held"/> and <see cref="HoldsPointer"/>. All other fields are UI thread only.</summary>
    private readonly Lock NextLock = new();

    /// <summary>Input for the next frame of the viewer, with the keys of all presses and moves since the last frame.</summary>
    private FrameInput Next;

    /// <summary>Keys and mouse buttons that are held. Changes only on the UI thread, inside of <see cref="NextLock"/>.</summary>
    private TrackedKeys Held;

    /// <summary>Whether Ctrl went down while the user was moving, and so is no part of a shortcut until the release.</summary>
    private bool IsCtrlForMoving;

    /// <summary>Whether the pointer has moved with a held button. A touch doesn't count, because the window can't hold the pointer then.</summary>
    private bool IsDragging;

    /// <summary>Whether the pointer stays visible while walking and with mouse look, until the next press in the view.</summary>
    private bool IsPointerGivenBack;

    /// <summary>Whether the window hides the pointer for the view. Changes only on the UI thread, inside of <see cref="NextLock"/>.</summary>
    private bool HoldsPointer;

    /// <summary>Pixel of the picture where a button went down last, or null with mouse look and a hidden pointer.</summary>
    private Point? PressPosition;

    /// <summary>Movement of the pointer since the last press, in pixels.</summary>
    private Vector2 PressDistance;

    /// <summary>Whether the release of the held button is a click. False during a drag, with both buttons, and after the second press of a double click.</summary>
    private bool IsClick;

    /// <summary>Whether the last press ended as a click. A drag doesn't begin a double click.</summary>
    private bool WasClick;

    public int DragDistance { get; set; }

    public bool IsFullscreen { get; set; }

    /// <summary>Number of presses of the left and right button so far. UI thread only.</summary>
    public int PressCount { get; private set; }

    /// <summary>Raised for each click on the UI thread, but not while walking.</summary>
    public event Action<ViewerClick>? Clicked;

    /// <summary>Raised on the UI thread for each turn of the wheel while the view is paused, with the notches.</summary>
    public event Action<float>? PausedWheelTurned;

    /// <summary>Raised on the UI thread for Tab without a modifier, also for each repeat of a held key.</summary>
    public event Action? TabPressed;

    /// <summary>
    /// Callback for Delete, H and U without a modifier, and for Escape when nothing else ends, or null.
    /// Returns whether Escape has ended something. UI thread only.
    /// </summary>
    public Func<Key, bool>? PressSelectionKey { get; set; }

    public bool IsMoving => IsLooking || HoldsButton || (Held & DirectionKeys) != 0;

    public bool WantsPointer => IsDragging || (IsLooking && !IsPointerGivenBack);

    public void OnPointerHeld(bool isHeld)
    {
        lock (NextLock)
        {
            HoldsPointer = isHeld;
        }
    }

    /// <summary>Whether the mouse turns the camera without a button.</summary>
    private bool IsLooking => isWalking.Value || hasMouseLook.Value;

    private bool HoldsButton => (Held & TrackedKeys.MouseLeftOrRight) != 0;

    /// <summary>Takes the input since the last call. Viewer thread only.</summary>
    public FrameInput Take()
    {
        lock (NextLock)
        {
            var taken = Next with { Keys = Next.Keys | Held, HoldsPointer = HoldsPointer };
            Next = default;
            return taken;
        }
    }

    /// <summary>Raised on the UI thread before the user starts to walk.</summary>
    public event Action? WalkingStarts;

    /// <summary>Whether the user walks as a player instead of flying, as chosen last.</summary>
    public bool IsWalking => isWalking.Value;

    /// <summary>Starts or ends to walk as a player. Starting also takes the pointer, once it is over the view.</summary>
    public void SetWalking(bool walks)
    {
        if (walks)
        {
            WalkingStarts?.Invoke();
            IsPointerGivenBack = false;
        }

        isWalking.Set(walks);
    }

    /// <summary>Starts or ends to turn the camera without a mouse button. Starting also takes the pointer, once it is over the view.</summary>
    private void SetMouseLook(bool isOn)
    {
        IsPointerGivenBack &= !isOn;
        hasMouseLook.Set(isOn);
    }

    public bool OnInput(in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                Move(input);
                return false;

            case InputKind.ButtonPressed:
                IsPointerGivenBack = false;
                Press(input);
                Hold(ToKey(input.Button), input.Modifiers);
                return true;

            case InputKind.ButtonReleased:
                Release(ToKey(input.Button), input.Modifiers);
                IsDragging &= HoldsButton;
                EndPress(input);
                return true;

            case InputKind.WheelTurned:
                TurnWheel(input.Wheel.Y);
                return false;

            case InputKind.KeyPressed:
                return PressKey(input);

            case InputKind.KeyReleased:
                var released = ToKey(input.Key);
                Release(released, input.Modifiers);
                IsCtrlForMoving &= (Held & TrackedKeys.Control) != 0;

                // A used Alt doesn't activate the menu bar
                return released != TrackedKeys.None;

            case InputKind.FocusLost:
                IsPointerGivenBack = true;
                ReleaseAll();
                return false;

            case InputKind.ReleasesLost:
                ReleaseAll();
                return false;

            default:
                return false;
        }
    }

    private void ReleaseAll()
    {
        IsDragging = false;
        IsClick = false;
        IsCtrlForMoving = false;
        Release(Held, KeyModifiers.None);
    }

    /// <summary>Begins a click, or ends a double click.</summary>
    private void Press(in InputEvent input)
    {
        var isDoubleClick = input.IsDoubleClick && input.Button == MouseButton.Left && WasClick;

        PressCount++;
        PressPosition = hasMouseLook.Value && HoldsPointer ? null : input.Position;
        PressDistance = Vector2.Zero;
        IsClick = !HoldsButton;
        WasClick = false;

        if (IsClick && isDoubleClick)
        {
            // The release may not arrive, because a click can open another tab
            IsClick = false;
            Click(input.Modifiers, isDouble: true);
        }
    }

    private void EndPress(in InputEvent input)
    {
        if (IsClick)
        {
            IsClick = false;
            WasClick = true;
            Click(input.Modifiers, isDouble: false);
        }
    }

    private void Click(KeyModifiers modifiers, bool isDouble)
    {
        if (isWalking.Value)
        {
            return;
        }

        Clicked?.Invoke(new ViewerClick(PressPosition, (modifiers & KeyModifiers.Ctrl) != 0, isDouble));
    }

    private void Move(in InputEvent input)
    {
        IsDragging |= HoldsButton && !input.IsTouch;
        PressDistance += input.Distance;

        // Mouse look turns the camera all the time, so a movement doesn't make a drag
        if (!hasMouseLook.Value && (Math.Abs(PressDistance.X) >= DragDistance || Math.Abs(PressDistance.Y) >= DragDistance))
        {
            IsClick = false;
        }

        lock (NextLock)
        {
            // With the buttons that were held, which can be released before the next frame
            Next.Keys |= Held;
            Next.Distance += input.Distance;
        }
    }

    private void TurnWheel(float notches)
    {
        // The wheel also reaches a window that is not active
        if (pictures.RunningSince == 0)
        {
            PausedWheelTurned?.Invoke(notches);
            return;
        }

        lock (NextLock)
        {
            Next.WheelNotches += notches;
        }
    }

    /// <returns>Whether the view uses the key.</returns>
    private bool PressKey(in InputEvent input)
    {
        switch (input.Key)
        {
            case Key.Escape:
                return input.IsRepeat || GoBack();

            // Only Shift+Tab leaves the view
            case Key.Tab when input.Modifiers == KeyModifiers.None:
                TabPressed?.Invoke();
                return true;

            case Key.Delete or Key.H or Key.U when input.Modifiers == KeyModifiers.None:
                if (!input.IsRepeat)
                {
                    PressSelectionKey?.Invoke(input.Key);
                }

                return true;

            case Key.Ctrl when !input.IsRepeat:
                IsCtrlForMoving = IsMoving;
                break;
        }

        var key = ToKey(input.Key);
        var keepsCommands = IsMoving || IsCtrlForMoving;

        if (key == TrackedKeys.None)
        {
            return keepsCommands && (input.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0;
        }

        if (!keepsCommands && input.Modifiers == KeyModifiers.Ctrl && AppShortcuts.UsesCtrlWith(input.Key, IsFullscreen))
        {
            return false;
        }

        if (input.IsRepeat)
        {
            // Also of a key that went down as a shortcut or before the view got the focus
            return true;
        }

        switch (key)
        {
            case TrackedKeys.X:
                SetWalking(!isWalking.Value);
                break;

            // Down while a button is held
            case TrackedKeys.Z when !HoldsButton:
                if (!isWalking.Value)
                {
                    SetMouseLook(!hasMouseLook.Value);
                }

                break;

            default:
                Hold(key, input.Modifiers);
                break;
        }

        return true;
    }

    /// <summary>Handles Escape. While walking, the first press shows the pointer. The next one ends walking or mouse look, and the last one clears the selection.</summary>
    /// <returns>False with nothing to end.</returns>
    private bool GoBack()
    {
        if (!IsLooking)
        {
            return PressSelectionKey?.Invoke(Key.Escape) ?? false;
        }

        if (hasMouseLook.Value)
        {
            // Also while walking, so that the camera flies without mouse look afterwards
            SetMouseLook(false);
        }

        if (isWalking.Value && HoldsPointer && !IsPointerGivenBack)
        {
            IsPointerGivenBack = true;
        }
        else if (isWalking.Value)
        {
            SetWalking(false);
        }

        return true;
    }

    /// <param name="key">Pressed key or button.</param>
    /// <param name="modifiers">All modifiers that are held now.</param>
    private void Hold(TrackedKeys key, KeyModifiers modifiers)
    {
        lock (NextLock)
        {
            Held = ((Held | key) & ~ModifierKeys) | ToKeys(modifiers);
            Next.Keys |= Held;
        }
    }

    /// <param name="key">Released key or button.</param>
    /// <param name="modifiers">All modifiers that are still held.</param>
    private void Release(TrackedKeys key, KeyModifiers modifiers)
    {
        lock (NextLock)
        {
            Held = (Held & ~(key | ModifierKeys)) | ToKeys(modifiers);
        }
    }

    private static TrackedKeys ToKeys(KeyModifiers modifiers)
    {
        var keys = TrackedKeys.None;

        if ((modifiers & KeyModifiers.Shift) != 0)
        {
            keys |= TrackedKeys.Shift;
        }

        if ((modifiers & KeyModifiers.Ctrl) != 0)
        {
            keys |= TrackedKeys.Control;
        }

        if ((modifiers & KeyModifiers.Alt) != 0)
        {
            keys |= TrackedKeys.Alt;
        }

        return keys;
    }

    private static TrackedKeys ToKey(MouseButton button) => button == MouseButton.Left ? TrackedKeys.MouseLeft : TrackedKeys.MouseRight;

    private static TrackedKeys ToKey(Key key) => key switch
    {
        Key.W or Key.Up => TrackedKeys.W,
        Key.A or Key.Left => TrackedKeys.A,
        Key.S or Key.Down => TrackedKeys.S,
        Key.D or Key.Right => TrackedKeys.D,
        Key.Q => TrackedKeys.Q,
        Key.Z => TrackedKeys.Z,
        Key.X => TrackedKeys.X,
        Key.E => TrackedKeys.E,
        Key.F => TrackedKeys.F,
        Key.Space => TrackedKeys.Space,
        Key.D1 => TrackedKeys.Slot1,
        Key.D2 => TrackedKeys.Slot2,
        Key.D3 => TrackedKeys.Slot3,
        Key.D4 => TrackedKeys.Slot4,
        Key.Shift => TrackedKeys.Shift,
        Key.Ctrl => TrackedKeys.Control,
        Key.Alt => TrackedKeys.Alt,
        _ => TrackedKeys.None,
    };
}
