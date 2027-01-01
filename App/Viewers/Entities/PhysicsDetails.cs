using System.Globalization;
using System.Linq;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Rows about the collision of an object. Reads the shapes, which is slow for a whole map, so call in the background.</summary>
internal static class PhysicsDetails
{
    /// <summary>Reads mass, joints and all collision groups of a model.</summary>
    /// <param name="physics">Collision of the model.</param>
    /// <param name="fileLoader">Loader with the files of the game, for the names of the surfaces.</param>
    public static List<EntityProperty> ReadModel(PhysAggregateData physics, IFileLoader fileLoader)
    {
        var rows = new List<EntityProperty>();
        var mass = 0f;

        foreach (var part in physics.Parts)
        {
            mass += part.Mass;
        }

        if (mass > 0f)
        {
            rows.Add(new EntityProperty("Physics Mass", mass.ToString("G6", CultureInfo.InvariantCulture)));
        }

        if (physics.Joints.Length > 0)
        {
            rows.Add(new EntityProperty("Physics Joints", physics.Joints.Length.ToString(CultureInfo.InvariantCulture)));
        }

        for (var group = 0; group < physics.CollisionAttributes.Count; group++)
        {
            rows.AddRange(ReadGroup(physics, group, fileLoader));
        }

        return rows;
    }

    /// <summary>Reads one collision group.</summary>
    /// <param name="physics">Collision with the group.</param>
    /// <param name="group">Index into <see cref="PhysAggregateData.CollisionAttributes"/>.</param>
    /// <param name="fileLoader">Loader with the files of the game, for the names of the surfaces.</param>
    public static List<EntityProperty> ReadGroup(PhysAggregateData physics, int group, IFileLoader fileLoader)
    {
        var rows = new List<EntityProperty>();
        var attributes = physics.CollisionAttributes[group];

        rows.Add(new EntityProperty("Collision Group", attributes.GetStringProperty("m_CollisionGroupString") ?? string.Empty));
        AddList(rows, "Interact As", PhysAggregateData.GetInteractAsTags(attributes));
        AddList(rows, "Interact With", attributes.GetArray<string>("m_InteractWithStrings") ?? []);
        AddList(rows, "Interact Exclude", attributes.GetArray<string>("m_InteractExcludeStrings") ?? []);

        var shapes = physics.Parts.Select(static part => part.Shape).ToArray();
        var spheres = shapes.SelectMany(static shape => shape.GetAllSpheres()).Where(sphere => sphere.CollisionAttributeIndex == group).ToArray();
        var capsules = shapes.SelectMany(static shape => shape.GetAllCapsules()).Where(capsule => capsule.CollisionAttributeIndex == group).ToArray();
        var hulls = shapes.SelectMany(static shape => shape.GetAllHulls()).Where(hull => hull.CollisionAttributeIndex == group).ToArray();
        var meshes = shapes.SelectMany(static shape => shape.GetAllMeshes()).Where(mesh => mesh.CollisionAttributeIndex == group).ToArray();

        var counts = new List<string>();
        AddCount(counts, spheres.Length, "sphere", "spheres");
        AddCount(counts, capsules.Length, "capsule", "capsules");
        AddCount(counts, hulls.Length, "hull", "hulls");
        AddCount(counts, meshes.Length, "mesh", "meshes");
        AddCount(counts, meshes.Sum(static mesh => mesh.Shape.TriangleCount), "mesh triangle", "mesh triangles");
        AddList(rows, "Shapes", counts);

        var surfaces = new HashSet<int>();
        surfaces.UnionWith(spheres.Select(static sphere => sphere.SurfacePropertyIndex));
        surfaces.UnionWith(capsules.Select(static capsule => capsule.SurfacePropertyIndex));
        surfaces.UnionWith(hulls.Select(static hull => hull.SurfacePropertyIndex));

        foreach (var mesh in meshes)
        {
            if (mesh.Shape.Materials.Length == 0)
            {
                surfaces.Add(mesh.SurfacePropertyIndex);
            }
            else
            {
                surfaces.UnionWith(mesh.Shape.Materials);
            }
        }

        // Different indices can have the same name
        var surfaceNames = physics.GetSurfacePropertyNames(fileLoader.GetSurfacePropertyNames());
        AddList(rows, "Surface Properties", [.. surfaces.Select(index => surfaceNames[index]).Distinct().Order()]);
        return rows;
    }

    private static void AddList(List<EntityProperty> rows, string name, IReadOnlyCollection<string> values)
    {
        if (values.Count > 0)
        {
            rows.Add(new EntityProperty(name, string.Join(", ", values)));
        }
    }

    private static void AddCount(List<string> counts, int count, string singular, string plural)
    {
        if (count > 0)
        {
            var name = count == 1 ? singular : plural;
            counts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {name}"));
        }
    }
}
