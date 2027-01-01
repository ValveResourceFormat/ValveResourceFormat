using System.Drawing;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Editor.ToolRender;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Handles in the picture of a model that move the vectors and targets of the animation graph that plays.
/// All public methods are for the viewer thread.
/// </summary>
internal sealed class GraphGizmos
{
    private readonly ViewerValues Values;

    /// <summary>Whether the pointer is over a handle, which takes the next press of the left button.</summary>
    private readonly ViewerValue<bool> IsPointedAt;

    private readonly AnimationGraphGizmos Gizmos = new();

    /// <summary>Pixel of the picture under the pointer in the last frame, or the last one before the pointer left.</summary>
    private Point Pointer;

    /// <summary>Graph with the vectors and targets, or null when none plays that has any.</summary>
    private ModelGraph? Graph;

    /// <param name="values">Values of the viewer.</param>
    /// <param name="input">Input of the view with the presses.</param>
    public GraphGizmos(ViewerValues values, ViewerInput input)
    {
        Values = values;
        IsPointedAt = values.Add(() => Graph != null && Gizmos.IsHovered);

        input.PressHandle = Press;
        input.HandleReleased += OnReleased;
    }

    /// <summary>Ends a drag, which keeps the value, and shows the gizmos of another graph.</summary>
    /// <param name="graph">Graph that plays, or null for none.</param>
    public void Show(ModelGraph? graph)
    {
        Gizmos.Release();
        Graph = graph is { Parameters.Gizmos.Count: > 0 } ? graph : null;
    }

    /// <summary>
    /// Moves the held gizmo and adds all checked ones to the picture. Call in each frame, after the update of the scene.
    /// Also resets vectors and sets the first value of each, even without a visible gizmo.
    /// </summary>
    /// <param name="context">Receiver of the lines.</param>
    /// <param name="camera">Camera of the frame.</param>
    /// <param name="transform">Place of the model in the scene.</param>
    /// <param name="pointer">Pixel of the picture under the pointer, or null for no handle.</param>
    public void Update(ToolRenderContext context, Camera camera, Matrix4x4 transform, Point? pointer)
    {
        if (Graph == null)
        {
            return;
        }

        if (pointer is { } position)
        {
            Pointer = position;
            Gizmos.SetPointerPosition(position.X, position.Y);
        }

        Gizmos.Update(context, camera, Graph.Graph, Graph.Parameters.Gizmos, transform, pointerOver: pointer != null);
    }

    private bool Press()
    {
        if (!IsPointedAt.Value)
        {
            return false;
        }

        Values.Send(() =>
        {
            if (Graph != null)
            {
                Gizmos.Press(Pointer.X, Pointer.Y);
            }
        });
        return true;
    }

    private void OnReleased(bool isCancelled) => Values.Send(() =>
    {
        if (isCancelled && Graph != null)
        {
            Gizmos.Cancel(Graph.Graph);
        }
        else
        {
            Gizmos.Release();
        }
    });
}
