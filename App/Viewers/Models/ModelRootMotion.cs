using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.Renderer.SceneNodes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Moves a model through the scene as its animation says, and the camera by the same distance. All methods are for the viewer thread.</summary>
internal sealed class ModelRootMotion
{
    private readonly UserInput Input;

    private AnimationController Controller;

    /// <summary>Nodes that stand at <see cref="Transform"/>.</summary>
    private SceneNode[] Nodes;

    /// <summary>Whether the model moves, published as <see cref="IsShown"/>.</summary>
    private bool IsOn;

    /// <summary>Root motion since the start at the origin. The camera has moved by the same translation.</summary>
    private Matrix4x4 Transform = Matrix4x4.Identity;

    /// <summary>Whether the model moves. A change by the user moves model and camera back to their start.</summary>
    public ViewerValue<bool> IsShown { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="input">Input with the camera and the point that it orbits.</param>
    /// <param name="controller">Controller of the animation.</param>
    /// <param name="nodes">Nodes at the origin that move together.</param>
    public ModelRootMotion(ViewerValues values, UserInput input, AnimationController controller, SceneNode[] nodes)
    {
        Input = input;
        Controller = controller;
        Nodes = nodes;
        IsShown = values.Add(() => IsOn, Restart);
    }

    /// <summary>Goes on with another model. Call <see cref="Restart"/> once the new animation plays.</summary>
    /// <param name="controller">Controller of the animation.</param>
    /// <param name="nodes">Nodes at the origin that move together.</param>
    public void SetController(AnimationController controller, SceneNode[] nodes)
    {
        Controller = controller;
        Nodes = nodes;
    }

    /// <summary>Moves the model back to the origin, and the camera back by the same distance. Movements of the camera by the user stay.</summary>
    /// <param name="isOn">Whether the model moves from now on.</param>
    public void Restart(bool isOn)
    {
        IsOn = isOn;
        MoveTo(Matrix4x4.Identity);
        Controller.ConsumeRootMotionDelta();
    }

    /// <summary>Moves the model and the camera on. Call in each frame before the tick of <see cref="UserInput"/>, which applies the camera.</summary>
    public void Update()
    {
        // Also taken while off, or the model would jump once the user turns it on
        var delta = Controller.ConsumeRootMotionDelta();

        if (IsOn && !delta.IsIdentity)
        {
            MoveTo(Transform * delta);
        }
    }

    private void MoveTo(Matrix4x4 transform)
    {
        var distance = transform.Translation - Transform.Translation;
        Transform = transform;

        foreach (var node in Nodes)
        {
            node.Transform = transform;
        }

        Input.Camera.Location += distance;

        // After the camera, because the setter measures the distance to it
        if (Input.OrbitTarget is { } target)
        {
            Input.OrbitTarget = target + distance;
        }
    }
}
