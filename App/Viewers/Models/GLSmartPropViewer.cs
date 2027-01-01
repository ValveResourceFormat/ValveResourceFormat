using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for the models of a smart prop, which all stand at the origin. Shows every model of a choice.</summary>
/// <param name="setup">Objects of the app that the viewer needs.</param>
/// <param name="smartProp">Smart prop, whose file stays open until the viewer has ended.</param>
internal sealed class GLSmartPropViewer(ViewerSetup setup, SmartProp smartProp) : GLSingleNodeViewer(setup)
{
    private const string ModelClass = "CSmartPropElement_Model";

    protected override void LoadScene()
    {
        foreach (var element in GetChildren(smartProp.Data.Root))
        {
            var className = element.GetStringProperty("_class");

            switch (className)
            {
                case ModelClass:
                    AddModel(element);
                    break;

                case "CSmartPropElement_SmartProp":
                    // TODO: Show the smart prop in m_sSmartProp
                    break;

                case "CSmartPropElement_Group" or "CSmartPropElement_PickOne":
                    AddModels(element);
                    break;

                default:
                    WarnUnhandled(className);
                    break;
            }
        }
    }

    /// <summary>Gets the elements directly in the file, a group or a choice, which has no list when it is empty.</summary>
    private static IReadOnlyList<KVObject> GetChildren(KVObject parent) => parent.GetArray("m_Children") ?? [];

    /// <summary>Adds the models directly in a group or a choice.</summary>
    private void AddModels(KVObject parent)
    {
        // TODO: Show groups and choices inside of others
        foreach (var element in GetChildren(parent))
        {
            var className = element.GetStringProperty("_class");

            if (className == ModelClass)
            {
                AddModel(element);
            }
            else
            {
                WarnUnhandled(className);
            }
        }
    }

    private void AddModel(KVObject element)
    {
        var path = element.GetStringProperty("m_sModelName");
        var file = RendererContext.FileLoader.LoadFileCompiled(path) ?? throw LinkedFile.CreateMissingError(path);

        Scene.Add(new ModelSceneNode(Scene, (Model)file.DataBlock!), dynamic: true);
    }

    private static void WarnUnhandled(string className)
        => Log.Warn(nameof(GLSingleNodeViewer), $"Unhandled smart prop class {className}");

    protected override bool HasContent() => Scene.AllNodes.OfType<ModelSceneNode>().Any();
}
