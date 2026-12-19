using System.Threading;
using ValveResourceFormat.Renderer.Editor.ToolRender;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace ValveResourceFormat.Renderer.Editor;

/// <summary>
/// Transform gizmos that edit the vector and target parameters of an animation graph.
/// </summary>
internal sealed class AnimationGraphGizmos
{
    public sealed class Binding(string parameterName, bool isTarget)
    {
        public string ParameterName { get; } = parameterName;
        public bool IsTarget { get; } = isTarget;
        public TransformGizmos.Gizmo Gizmo { get; } = new(parameterName, allowRotation: isTarget);
        public Action<Vector3>? VectorChanged { get; set; }
        public bool IsWorldSpace { get; set; }
        public volatile bool Initialized;
        public volatile bool ResetPending;
    }

    private readonly TransformGizmos gizmos = new();

    // Synced into the gizmos on the render thread
    private List<Binding>? shownBindings;

    // Written on the UI thread, read by the render loop
    private long pointerPosition;
    private volatile bool pressPending;
    private volatile bool dragging;

    public void SetPointerPosition(int x, int y)
        => Interlocked.Exchange(ref pointerPosition, ((long)x << 32) | (uint)y);

    public bool Press(int x, int y)
    {
        if (gizmos.HoveredGizmo == null)
        {
            return false;
        }

        SetPointerPosition(x, y);
        pressPending = true;
        dragging = true;
        return true;
    }

    public bool Release()
    {
        if (!dragging)
        {
            return false;
        }

        dragging = false;
        return true;
    }

    public void Update(ToolRenderContext context, Camera camera, AnimationGraph graph, List<Binding> bindings, Matrix4x4 nodeTransform, bool pointerOver)
    {
        if (shownBindings != bindings)
        {
            shownBindings = bindings;
            gizmos.EndDrag();
            gizmos.Gizmos.Clear();

            foreach (var binding in bindings)
            {
                gizmos.Gizmos.Add(binding.Gizmo);
            }
        }

        var packedMouse = Interlocked.Read(ref pointerPosition);
        var mouse = new Vector2((int)(packedMouse >> 32), (int)(packedMouse & 0xFFFFFFFF));

        if (!Matrix4x4.Invert(nodeTransform, out var nodeInverse))
        {
            return;
        }

        foreach (var binding in bindings)
        {
            if (binding.Gizmo != gizmos.ActiveGizmo)
            {
                ReadGizmoFromParameter(graph, binding, nodeTransform);
            }
        }

        if (pressPending)
        {
            pressPending = false;
            gizmos.BeginDrag(camera, mouse);
        }

        if (dragging && gizmos.ActiveGizmo is { } activeGizmo)
        {
            gizmos.Drag(camera, mouse);

            var binding = FindBinding(bindings, activeGizmo);
            WriteParameterFromGizmo(graph, binding, nodeInverse);
        }
        else
        {
            if (gizmos.ActiveGizmo is { } releasedGizmo)
            {
                gizmos.EndDrag();
                NotifyVectorChanged(graph, FindBinding(bindings, releasedGizmo));
            }

            var hoverMouse = pointerOver ? mouse : new Vector2(float.MinValue);
            gizmos.UpdateHover(camera, hoverMouse);
        }

        gizmos.Draw(context, camera);
    }

    private static Binding FindBinding(List<Binding> bindings, TransformGizmos.Gizmo gizmo)
    {
        foreach (var binding in bindings)
        {
            if (binding.Gizmo == gizmo)
            {
                return binding;
            }
        }

        throw new InvalidOperationException($"No binding for gizmo {gizmo.Name}");
    }

    private static void NotifyVectorChanged(AnimationGraph graph, Binding binding)
        => binding.VectorChanged?.Invoke(graph.VectorParameters[binding.ParameterName].AsVector3());

    private static void ReadGizmoFromParameter(AnimationGraph graph, Binding binding, Matrix4x4 nodeTransform)
    {
        var gizmo = binding.Gizmo;
        var hasHint = graph.ParameterHints.TryGetValue(binding.ParameterName, out var hint);
        binding.IsWorldSpace = hasHint && hint.IsWorldSpace;

        FrameBone parameterValue;

        if (binding.IsTarget)
        {
            if (graph.TargetParameters.GetValueOrDefault(binding.ParameterName) is { } target)
            {
                parameterValue = target;
            }
            else if (hasHint)
            {
                parameterValue = hint.Transform;
            }
            else
            {
                gizmo.HasValue = false;
                return;
            }
        }
        else
        {
            if (!hasHint)
            {
                gizmo.HasValue = false;
                return;
            }

            // Look-at targets start ahead of the head rather than at the origin
            if (binding.ResetPending || !binding.Initialized)
            {
                binding.ResetPending = false;
                binding.Initialized = true;
                graph.VectorParameters[binding.ParameterName] = new Vector4(hint.Transform.Position, 0f);
                NotifyVectorChanged(graph, binding);
            }

            var vector = graph.VectorParameters[binding.ParameterName];
            parameterValue = new FrameBone(vector.AsVector3(), 1f, Quaternion.Identity);
        }

        var characterValue = binding.IsWorldSpace ? parameterValue * graph.WorldTransform.Inverse() : parameterValue;

        if (!Matrix4x4.Decompose(characterValue.ToMatrix() * nodeTransform, out _, out var rotation, out var position))
        {
            gizmo.HasValue = false;
            return;
        }

        gizmo.Position = position;
        gizmo.Rotation = rotation;
        gizmo.HasValue = true;
    }

    private static void WriteParameterFromGizmo(AnimationGraph graph, Binding binding, Matrix4x4 nodeInverse)
    {
        var gizmo = binding.Gizmo;
        var scene = Matrix4x4.CreateFromQuaternion(gizmo.Rotation) * Matrix4x4.CreateTranslation(gizmo.Position);

        if (!Matrix4x4.Decompose(scene * nodeInverse, out _, out var rotation, out var position))
        {
            return;
        }

        var characterValue = new FrameBone(position, 1f, rotation);
        var parameterValue = binding.IsWorldSpace ? characterValue * graph.WorldTransform : characterValue;

        if (binding.IsTarget)
        {
            graph.TargetParameters[binding.ParameterName] = parameterValue;
        }
        else
        {
            graph.VectorParameters[binding.ParameterName] = new Vector4(parameterValue.Position, 0f);
        }
    }
}
