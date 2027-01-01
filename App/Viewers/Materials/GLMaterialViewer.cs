using System.Drawing;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.Utils;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a material on a quad, a sphere, its preview model or a cable.</summary>
internal sealed class GLMaterialViewer : GLSingleNodeViewer
{
    private readonly record struct PreviewObject(string Name, SceneNode Node);

    /// <summary>Effect for the materials of cables, whose shader draws nothing else.</summary>
    private const string CableEffect = "particles/dev/dev_cables_preview.vpcf";

    /// <summary>Seconds until the cable, which starts out straight, has sagged.</summary>
    private const float CableSettleTime = 1f;

    /// <summary>Width and height of the quad in world units.</summary>
    private const float QuadSize = 32f;

    private readonly Resource File;

    /// <summary>Material of the quad, the sphere and the cable, set by the load. The preview model has copies of it.</summary>
    private RenderMaterial SharedMaterial = null!;

    /// <summary>Objects that the material can show on. Only the one at <see cref="ShownIndex"/> is visible.</summary>
    private readonly List<PreviewObject> Objects = [];

    private int ShownIndex;

    private Color Tint = Color.White;

    /// <summary>Whether the next frame puts the camera to the start for the shown object. The load doesn't know the size of the view yet.</summary>
    private bool PlacesCamera = true;

    /// <summary>Time of the scene in seconds when the camera goes to the side of the cable, or infinity.</summary>
    private float CableSettledAt = float.PositiveInfinity;

    /// <summary>Names of the objects that the material can show on. Set by the load.</summary>
    public string[] ObjectNames { get; private set; } = [];

    /// <summary>Index of the shown object in <see cref="ObjectNames"/>. Another one puts the camera to its start.</summary>
    public ViewerValue<int> ShownObject { get; }

    /// <summary>Tint of all objects but the cable, which ignores it.</summary>
    public ViewerValue<Color> RenderColor { get; }

    /// <summary>Name of the shader, as the file has it.</summary>
    public string ShaderName => ((Material)File.DataBlock!).ShaderName;

    /// <summary>Whether the files of the shader were found in the game. Set by the load.</summary>
    public bool HasShaderFiles { get; private set; }

    /// <summary>Parameters of the material and its shader, which change all objects. Set by the load.</summary>
    public MaterialSection[] Parameters { get; private set; } = [];

    protected override bool ShowsGrid => false;

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="file">Material, which stays open until the viewer has ended.</param>
    public GLMaterialViewer(ViewerSetup setup, Resource file) : base(setup)
    {
        File = file;
        Input.OrbitModeAlways = true;

        // From the front of the quad at a flat angle
        SunAngles = new Vector2(19f, 196f);

        ShownObject = Value(() => ShownIndex, ShowObject);
        RenderColor = Value(() => Tint, SetTint);
    }

    protected override void LoadScene()
    {
        SharedMaterial = RendererContext.MaterialLoader.LoadMaterial(File, Scene.RenderAttributes);

        // There is no surface below it
        SharedMaterial.IsOverlay = false;

        if (SharedMaterial.ShaderName != "cables.vfx" || !AddCable())
        {
            AddQuad();
            AddSphere();
            AddPreviewModel();
        }

        Objects[ShownIndex].Node.Visible = true;
        ObjectNames = [.. Objects.Select(static item => item.Name)];

        // The context of the file closes the shader files
        var features = RendererContext.FileLoader.LoadShader(ShaderName).Features;
        HasShaderFiles = features != null;

        var copies = Objects.Select(static item => item.Node).OfType<ModelSceneNode>()
            .SelectMany(static node => node.RenderableMeshes)
            .SelectMany(static mesh => mesh.DrawCalls)
            .Select(static drawCall => drawCall.Material);

        Parameters = new MaterialParameters(Values, SharedMaterial, copies, features).Sections;
    }

    private void AddObject(string name, SceneNode node)
    {
        // The scene writes the tint of static nodes only once
        Scene.Add(node, dynamic: true);

        node.Visible = false;
        Objects.Add(new PreviewObject(name, node));
    }

    private bool AddCable()
    {
        if (RendererContext.FileLoader.LoadFileCompiled(CableEffect)?.DataBlock is not ParticleSystem effect)
        {
            return false;
        }

        // The endcap would remove the cable as soon as it is there
        var cable = new ParticleSceneNode(Scene, effect, preview: true) { PlaybackMode = ParticlePlaybackMode.Normal };
        cable.SetMaterialOverride(SharedMaterial);
        AddObject("Cable", cable);
        return true;
    }

    private void AddQuad()
    {
        var quad = MeshSceneNode.CreateMaterialPreviewQuad(Scene, SharedMaterial, new Vector2(QuadSize));
        quad.Transform = Matrix4x4.CreateRotationZ(float.DegreesToRadians(90f));

        if (!SharedMaterial.IsCs2Water)
        {
            quad.Transform *= Matrix4x4.CreateRotationY(float.DegreesToRadians(90f));
        }

        AddObject("Quad", quad);
    }

    private void AddSphere() => AddObject("Sphere", MeshSceneNode.CreateMaterialPreviewSphere(Scene, SharedMaterial, radius: 8f));

    /// <summary>Adds and chooses the preview model of the material. Does nothing when the game has none.</summary>
    private void AddPreviewModel()
    {
        if (!SharedMaterial.Material.StringAttributes.TryGetValue("PreviewModel", out var path))
        {
            return;
        }

        if (RendererContext.FileLoader.LoadFileCompiled(path)?.DataBlock is not Model model)
        {
            return;
        }

        var node = new ModelSceneNode(Scene, model);

        foreach (var mesh in node.RenderableMeshes)
        {
            mesh.SetMaterialForMaterialViewer(File);
        }

        ShownIndex = Objects.Count;
        AddObject("CustomModel", node);
    }

    private void ShowObject(int index)
    {
        Objects[ShownIndex].Node.Visible = false;
        Objects[index].Node.Visible = true;
        ShownIndex = index;
        PlacesCamera = true;
    }

    private void SetTint(Color color)
    {
        Tint = color;
        var tint = MaterialParameter.ToVector(color);

        foreach (var (_, node) in Objects)
        {
            node.Tint = tint;
        }
    }

    protected override void OnUpdate(float frameTime)
    {
        if (PlacesCamera)
        {
            PlacesCamera = false;
            PlaceCamera();
        }

        if (Renderer.Uptime >= CableSettledAt)
        {
            CableSettledAt = float.PositiveInfinity;
            PlaceCameraBesideCable();
        }

        base.OnUpdate(frameTime);
    }

    /// <summary>Puts the camera to the start for the shown object, at the distance where it fits into the view.</summary>
    private void PlaceCamera()
    {
        var camera = Input.Camera;
        var node = Objects[ShownIndex].Node;
        var target = Vector3.Zero;

        if (node is ModelSceneNode)
        {
            var size = node.BoundingBox.Size;
            var direction = CameraPlacement.PreferredDirection(size);
            target = node.BoundingBox.Center;
            camera.SetLocation(target + direction * camera.GetFramingDistance(size, -direction));
            camera.LookAt(target);
        }
        else if (SharedMaterial.IsCs2Water)
        {
            camera.FrameObjectFromAngle(target, new Vector3(QuadSize, QuadSize, 0f), yaw: 0f, pitch: float.DegreesToRadians(90f));
        }
        else
        {
            camera.FrameObjectFromAngle(target, new Vector3(0f, QuadSize, QuadSize), yaw: float.DegreesToRadians(180f), pitch: 0f);
        }

        if (node is ParticleSceneNode)
        {
            CableSettledAt = Renderer.Uptime + CableSettleTime;
        }

        Input.OrbitTarget = target;
    }

    /// <summary>Looks at the whole cable, which runs along the X axis.</summary>
    private void PlaceCameraBesideCable()
    {
        var bounds = Objects[ShownIndex].Node.BoundingBox;
        Input.Camera.FrameObjectFromAngle(bounds.Center, bounds.Size, yaw: float.DegreesToRadians(-90f), pitch: float.DegreesToRadians(15f));
        Input.OrbitTarget = bounds.Center;
    }
}
