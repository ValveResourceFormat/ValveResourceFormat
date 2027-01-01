using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes.ModelFlex;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Flex controller of a model, which animations no longer move once the user has set it.</summary>
/// <param name="Controller">Name and range of the controller.</param>
/// <param name="Value">Value of the user inside of the range, or else the value at rest.</param>
internal sealed record ModelFlexController(FlexController Controller, ViewerValue<float> Value)
{
    /// <summary>Creates all controllers of a model in the order of the file. Call on the viewer thread during the load.</summary>
    /// <param name="values">Values of the viewer.</param>
    /// <param name="node">Node of the model.</param>
    public static ModelFlexController[] CreateAll(ViewerValues values, ModelSceneNode node)
    {
        var flexControllers = node.Model.FlexControllers;
        var controllers = new ModelFlexController[flexControllers.Length];

        for (var i = 0; i < controllers.Length; i++)
        {
            var index = i;
            var value = values.Add(() => node.GetFlexControllerOverride(index), value => node.SetFlexControllerOverride(index, value));
            controllers[i] = new ModelFlexController(flexControllers[i], value);
        }

        return controllers;
    }
}
