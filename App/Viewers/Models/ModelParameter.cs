using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Number that changes the pose or the face of a model, such as a flex controller.</summary>
/// <param name="Name">Name from the file.</param>
/// <param name="Min">Lower limit of <paramref name="Value"/>.</param>
/// <param name="Max">Upper limit of <paramref name="Value"/>.</param>
/// <param name="Value">Number from the user inside of the range, or the initial one.</param>
internal sealed record ModelParameter(string Name, float Min, float Max, ViewerValue<float> Value)
{
    /// <summary>
    /// Creates the flex controllers of a model in the order of the file. Animations no longer move one that the user has set.
    /// Until then it shows the value at rest. Call on the viewer thread during the load.
    /// </summary>
    /// <param name="values">Values of the viewer.</param>
    /// <param name="node">Node of the model.</param>
    public static ModelParameter[] CreateFlexControllers(ViewerValues values, ModelSceneNode node)
    {
        var flexControllers = node.Model.FlexControllers;
        var parameters = new ModelParameter[flexControllers.Length];

        for (var i = 0; i < parameters.Length; i++)
        {
            var index = i;
            var controller = flexControllers[i];
            var value = values.Add(() => node.GetFlexControllerOverride(index), value => node.SetFlexControllerOverride(index, value));
            parameters[i] = new ModelParameter(controller.Name, controller.Min, controller.Max, value);
        }

        return parameters;
    }

    /// <summary>Creates the pose parameters, by which some sequences blend, such as the direction of walking. Call on the viewer thread during the load.</summary>
    /// <param name="values">Values of the viewer.</param>
    /// <param name="controller">Controller of the animations.</param>
    public static ModelParameter[] CreatePoseParameters(ViewerValues values, AnimationController controller)
    {
        var parameters = new List<ModelParameter>();

        foreach (var (name, min, max, _, _) in controller.PoseParameters)
        {
            var value = values.Add(() => controller.GetPoseParameter(name), value => controller.SetPoseParameter(name, value));
            parameters.Add(new ModelParameter(name, min, max, value));
        }

        return [.. parameters];
    }
}
