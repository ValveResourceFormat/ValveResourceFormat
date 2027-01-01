using System.Drawing;
using System.Threading;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Graphs;

/// <summary>
/// Mouse and keyboard over a graph. Presses are posted to the viewer, which alone knows what they hit.
/// Movements only replace <see cref="State"/>, because each posted one would draw the graph again.
/// UI thread only, unless stated otherwise.
/// </summary>
/// <param name="values">Values of the viewer, for posting changes.</param>
/// <param name="viewerQueue">Queue of the viewer, which a movement wakes.</param>
/// <param name="panZoom">Zoom and place, which change on the viewer thread.</param>
/// <param name="pointer">Receiver of the presses on the viewer thread.</param>
/// <param name="resetZoom">Callback for Ctrl+0, on the viewer thread.</param>
internal sealed class GraphInput(ViewerValues values, ThreadQueue viewerQueue, PanZoom panZoom, GraphPointer pointer, Action resetZoom)
    : PanZoomInput(values, panZoom, resetZoom), IViewportInput
{
    private readonly ViewerValues Values = values;

    /// <summary>Whether the user drags nodes now.</summary>
    private readonly ViewerValue<bool> MovesNodes = values.Add(() => pointer.MovesNodes);

    /// <summary>Newest place of the pointer. Any thread can read the value.</summary>
    public GraphPointerState State
    {
        get => Volatile.Read(ref field);
        private set
        {
            if (field != value)
            {
                Volatile.Write(ref field, value);
                viewerQueue.Wake();
            }
        }
    } = new(null);

    /// <summary>Pixel of the picture under the pointer, or null elsewhere. Also null during a drag outside.</summary>
    private Point? PointerOver;

    /// <summary>Pixel of the picture under the pointer at the last press.</summary>
    private Point PressPosition;

    /// <summary>Whether the pointer has moved by the drag distance since the last press, also after the release.</summary>
    private bool IsDragged;

    /// <summary>Whether the last press was the second one of a double click.</summary>
    private bool IsDoubleClick;

    /// <summary>Number of pressed buttons and keys and of losses of the focus so far. A held key counts once.</summary>
    public int InputCount { get; private set; }

    /// <summary>Raised when the user opens a node, with the pixel of a double click, or null for the selected node.</summary>
    public event Action<Point?>? NodeOpened;

    /// <summary>Raised when the user asks for the context menu. Has the pixel of a right click, or null for the selected node.</summary>
    public event Action<Point?>? MenuRequested;

    public bool TakesEscape => MovesNodes.Value;

    public void OnPointerOver(Point? position)
    {
        PointerOver = position;

        if (!IsPressed)
        {
            State = new GraphPointerState(position);
        }
    }

    public override bool OnInput(in InputEvent input)
    {
        var isNewKey = input.Kind == InputKind.KeyPressed && !input.IsRepeat;

        if (isNewKey || input.Kind is InputKind.ButtonPressed or InputKind.FocusLost)
        {
            InputCount++;
        }

        return base.OnInput(input);
    }

    protected override void BeginDrag(in InputEvent input)
    {
        // A press that became a drag doesn't begin a double click
        IsDoubleClick = input.IsDoubleClick && !IsDragged;
        IsDragged = false;
        PressPosition = input.Position;

        var number = InputCount;
        State = new GraphPointerState(input.Position, number);

        // The right button acts on the release
        if (input.Button == MouseButton.Right)
        {
            return;
        }

        var position = input.Position;
        var isMiddle = input.Button == MouseButton.Middle;
        var modifiers = input.Modifiers;
        Values.Send(() => pointer.Press(number, position, isMiddle, modifiers));
    }

    protected override void Drag(in InputEvent input)
    {
        var distance = input.Position - new Size(PressPosition);
        IsDragged |= Math.Abs(distance.X) >= DragDistance || Math.Abs(distance.Y) >= DragDistance;
        State = new GraphPointerState(input.Position, State.Press, IsDragged, (input.Modifiers & KeyModifiers.Ctrl) != 0);
    }

    protected override void EndDrag(in InputEvent input)
    {
        if (input.Button != MouseButton.Right)
        {
            // The place of the last movement, because a release on the title bar has no position.
            // Copied, because the next press can replace the state before the viewer reads it.
            var state = State;
            Values.Send(() => pointer.Release(state));
        }

        State = new GraphPointerState(PointerOver);

        if (IsDragged)
        {
            return;
        }

        if (input.Button == MouseButton.Right)
        {
            MenuRequested?.Invoke(input.Position);
        }
        else if (input.Button == MouseButton.Left && IsDoubleClick)
        {
            NodeOpened?.Invoke(input.Position);
        }
    }

    protected override void CancelDrag()
    {
        Values.Send(pointer.End);
        State = new GraphPointerState(PointerOver);
    }

    protected override bool PressKey(in InputEvent input)
    {
        if (input.IsMenuKey)
        {
            if (!input.IsRepeat && !IsPressed)
            {
                MenuRequested?.Invoke(null);
            }

            return true;
        }

        switch (input.Key)
        {
            case Key.Enter when input.Modifiers == KeyModifiers.None:
                if (!input.IsRepeat)
                {
                    NodeOpened?.Invoke(null);
                }

                return true;

            case Key.Escape when TakesEscape:
                MovesNodes.Set(false, pointer.PutBack);
                return true;

            default:
                return base.PressKey(input);
        }
    }
}
