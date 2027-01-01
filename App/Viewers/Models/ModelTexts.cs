using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Texts over the picture about the level of detail of a model and the meshes that are drawn. Viewer thread only.</summary>
/// <param name="model">Model that the texts are about.</param>
/// <param name="node">Node of the model.</param>
internal sealed class ModelTexts(Model model, ModelSceneNode node)
{
    /// <summary>Largest number of draw calls whose materials are named for each mesh.</summary>
    private const int MaxNamedMaterials = 6;

    private readonly bool HasLevels = model.LodInfo.HasDistinctLevels;

    // State of the node that the texts are about
    private int Level = -1;
    private bool IsAutoLevel;
    private string? Skin;
    private readonly List<RenderableMesh> Meshes = [];

    /// <summary>Text of <see cref="GetMeshText"/>, or null after a change.</summary>
    private string? MeshText;

    /// <summary>Level of detail that is drawn, such as "LOD: Auto (2)", or null for a model without different levels.</summary>
    public string? LevelText { get; private set; }

    /// <summary>Follows the changes of the node. Call in each frame, after the update of the scene.</summary>
    public void Update()
    {
        if (node.ActiveLod != Level || node.IsAutoLod != IsAutoLevel)
        {
            Level = node.ActiveLod;
            IsAutoLevel = node.IsAutoLod;
            MeshText = null;

            if (HasLevels)
            {
                LevelText = IsAutoLevel ? $"LOD: Auto ({Level})" : $"LOD: {Level}";
            }
        }

        var drawnMeshes = CollectionsMarshal.AsSpan(node.RenderableMeshes);

        if (node.ActiveMaterialGroup != Skin || !drawnMeshes.SequenceEqual(CollectionsMarshal.AsSpan(Meshes)))
        {
            Skin = node.ActiveMaterialGroup;
            Meshes.Clear();
            Meshes.AddRange(drawnMeshes);
            MeshText = null;
        }
    }

    /// <summary>Gets the text with the size, buffers and materials of each mesh that is drawn.</summary>
    public string GetMeshText() => MeshText ??= CreateMeshText();

    private string CreateMeshText()
    {
        var text = new StringBuilder();

        if (LevelText != null)
        {
            text.Append(LevelText).Append('\n');
        }

        text.Append(CultureInfo.InvariantCulture, $"Mesh Count: {Meshes.Count}\n");

        foreach (var mesh in Meshes)
        {
            AppendMesh(text, mesh);
        }

        return text.ToString();
    }

    private static void AppendMesh(StringBuilder text, RenderableMesh mesh)
    {
        var drawCallCount = 0;
        var vertexCount = 0L;
        var triangleCount = 0L;
        var vertexBytes = 0L;
        var indexBytes = 0L;
        var materials = new StringBuilder();

        foreach (var drawCall in mesh.DrawCalls)
        {
            vertexCount += drawCall.VertexCount;
            triangleCount += drawCall.IndexCount / 3;
            vertexBytes += drawCall.VertexCount * drawCall.VertexBuffers.Sum(static buffer => buffer.ElementSizeInBytes);
            indexBytes += (long)drawCall.IndexCount * drawCall.IndexSizeInBytes;

            if (drawCallCount < MaxNamedMaterials)
            {
                AppendMaterial(materials, drawCall);
            }

            drawCallCount++;
        }

        if (drawCallCount > MaxNamedMaterials)
        {
            materials.Append("...");
        }

        // A mesh in a file of its own has only a path
        var name = mesh.Name[(mesh.Name.LastIndexOf(':', StringComparison.Ordinal) + 1)..];
        var size = mesh.BoundingBox.Size;

        text.Append(CultureInfo.InvariantCulture, $"\nMesh '{name}':\n");
        text.Append(CultureInfo.InvariantCulture, $"    Vertices  : {vertexCount:N0} | {HumanReadableByteSizeFormatter.Format(vertexBytes)}\n");
        text.Append(CultureInfo.InvariantCulture, $"    Triangles : {triangleCount:N0} | {HumanReadableByteSizeFormatter.Format(indexBytes)}\n");

        if (mesh.Meshlets.Count > 0)
        {
            long trianglesPerMeshlet = mesh.Meshlets[0].TriangleCount;

            if (trianglesPerMeshlet == 0)
            {
                trianglesPerMeshlet = triangleCount / mesh.Meshlets.Count;
            }

            text.Append(CultureInfo.InvariantCulture, $"    Meshlets  : {mesh.Meshlets.Count:N0} | {trianglesPerMeshlet:N0} triangles each\n");
        }

        if (mesh.MeshBoneCount > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"    Skinning  : {mesh.MeshBoneCount} bones, {mesh.BoneWeightCount} per vertex\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"    Drawcalls : {drawCallCount} ({materials})\n");
        text.Append(CultureInfo.InvariantCulture, $"    Size      : X: {size.X:0.##} | Y: {size.Y:0.##} | Z: {size.Z:0.##}\n\n");
    }

    /// <summary>Appends the name of a material in the tint color of the draw call, and goes back to white.</summary>
    private static void AppendMaterial(StringBuilder materials, DrawCall drawCall)
    {
        if (materials.Length > 0)
        {
            materials.Append(", ");
        }

        var tint = Color32.FromVector4(drawCall.TintColor).HexCode;
        var name = Path.GetFileNameWithoutExtension(drawCall.Material.Material.Name);
        materials.Append(CultureInfo.InvariantCulture, $"\\{tint}{name}\\{Color32.White.HexCode}");
    }
}
