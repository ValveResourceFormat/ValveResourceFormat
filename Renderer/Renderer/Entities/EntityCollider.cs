using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer.Entities;

/// <summary>
/// A brush entity's collision shape: the <see cref="Rubikon"/> built from its model, plus a rigid
/// transform placing it in the world. Queries run in the shape's local space and are mapped back out.
/// </summary>
/// <remarks>
/// The swept hull stays axis-aligned in the shape's local frame instead of being re-fitted to a
/// world-axis box, so a rotated shape is only approximated.
/// </remarks>
public sealed class EntityCollider
{
    private Matrix4x4 transform = Matrix4x4.Identity;
    private Matrix4x4 inverseTransform = Matrix4x4.Identity;

    /// <summary>Gets the collision shape, in the entity's local space.</summary>
    public Rubikon Shape { get; }

    /// <summary>Gets the shape's bounds in local space.</summary>
    public AABB LocalBounds { get; }

    /// <summary>Gets the shape's bounds in world space, refreshed whenever <see cref="Transform"/> changes.</summary>
    public AABB WorldBounds { get; private set; }

    /// <summary>Gets a value indicating whether the shape has any geometry to trace against.</summary>
    public bool IsEmpty { get; }

    /// <summary>Gets or sets the rigid transform from the shape's local space into the world.</summary>
    public Matrix4x4 Transform
    {
        get => transform;
        set
        {
            transform = value;

            if (!Matrix4x4.Invert(value, out inverseTransform))
            {
                inverseTransform = Matrix4x4.Identity;
            }

            WorldBounds = LocalBounds.Transform(value);
        }
    }

    /// <summary>Builds a collider from a brush entity's compiled physics.</summary>
    /// <param name="physics">The entity model's physics aggregate.</param>
    public EntityCollider(PhysAggregateData physics)
    {
        Shape = new Rubikon(physics);
        var bounds = UnionBounds(null, Shape.Hulls, Shape.Meshes);

        foreach (var compound in Shape.Compounds)
        {
            bounds = UnionBounds(bounds, compound.Hulls, compound.Meshes);
        }

        LocalBounds = bounds ?? new AABB(Vector3.Zero, Vector3.Zero);
        IsEmpty = bounds == null;
        Transform = Matrix4x4.Identity;
    }

    private static AABB? UnionBounds(AABB? bounds, Rubikon.PhysicsHullData[] hulls, Rubikon.PhysicsMeshData[] meshes)
    {
        foreach (var hull in hulls)
        {
            var hullBounds = new AABB(hull.Min, hull.Max);
            bounds = bounds?.Union(hullBounds) ?? hullBounds;
        }

        foreach (var mesh in meshes)
        {
            foreach (var vertex in mesh.VertexPositions)
            {
                bounds = bounds?.Encapsulate(vertex) ?? new AABB(vertex, vertex);
            }
        }

        return bounds;
    }

    /// <summary>Sweeps an axis-aligned box through this shape.</summary>
    /// <param name="from">Sweep start, the box centre in world space.</param>
    /// <param name="to">Sweep end in world space.</param>
    /// <param name="halfExtents">Half-extents of the swept box.</param>
    /// <param name="detectStartSolid">Whether an overlap at <paramref name="from"/> reports as start-solid.</param>
    /// <returns>The hit, in world space.</returns>
    public Rubikon.TraceResult TraceAABB(Vector3 from, Vector3 to, Vector3 halfExtents, bool detectStartSolid = false)
    {
        if (IsEmpty)
        {
            return new Rubikon.TraceResult();
        }

        var localFrom = Vector3.Transform(from, inverseTransform);
        var localTo = Vector3.Transform(to, inverseTransform);

        var result = Shape.TraceAABB(localFrom, localTo, halfExtents, CollisionGroup.Player, detectStartSolid);

        if (!result.Hit)
        {
            return result;
        }

        result.HitPosition = Vector3.Transform(result.HitPosition, transform);
        result.ContactPoint = Vector3.Transform(result.ContactPoint, transform);
        result.HitNormal = Vector3.Normalize(Vector3.TransformNormal(result.HitNormal, transform));

        // Distance survives the round trip because the transform is rigid
        return result;
    }

    /// <summary>Traces a ray against this shape, for point queries such as the player's reach test.</summary>
    /// <param name="from">Ray start in world space.</param>
    /// <param name="to">Ray end in world space.</param>
    /// <param name="group">What to collide with.</param>
    /// <returns>The hit, in world space.</returns>
    public Rubikon.TraceResult TraceRay(Vector3 from, Vector3 to, CollisionGroup group)
    {
        if (IsEmpty || !MightHit(from, to, Vector3.Zero))
        {
            return new Rubikon.TraceResult();
        }

        var result = Shape.TraceRay(Vector3.Transform(from, inverseTransform), Vector3.Transform(to, inverseTransform), group);

        if (!result.Hit)
        {
            return result;
        }

        result.HitPosition = Vector3.Transform(result.HitPosition, transform);
        result.HitNormal = Vector3.Normalize(Vector3.TransformNormal(result.HitNormal, transform));

        return result;
    }

    /// <summary>Tests a resting axis-aligned box against this shape's solid volume, containment included.</summary>
    /// <param name="center">Center of the box.</param>
    /// <param name="halfExtents">Half-extents of the box.</param>
    /// <param name="group">What to collide with, or <see langword="null"/> for <see cref="CollisionGroup.Player"/>.</param>
    public bool OverlapsVolume(Vector3 center, Vector3 halfExtents, CollisionGroup? group = null)
    {
        if (IsEmpty || !WorldBounds.Intersects(new AABB(center - halfExtents, center + halfExtents)))
        {
            return false;
        }

        return Shape.IntersectsAABB(Vector3.Transform(center, inverseTransform), halfExtents, group ?? CollisionGroup.Player);
    }

    /// <summary>Tests whether a world-space point is inside this shape's solid volume.</summary>
    public bool ContainsPoint(Vector3 point)
    {
        if (IsEmpty || !WorldBounds.Contains(point))
        {
            return false;
        }

        return Shape.ContainsPoint(Vector3.Transform(point, inverseTransform));
    }

    /// <summary>Cheap broad-phase test of whether a world-space swept box could reach this collider.</summary>
    /// <param name="from">Sweep start.</param>
    /// <param name="to">Sweep end.</param>
    /// <param name="halfExtents">Half-extents of the swept box.</param>
    /// <returns><see langword="true"/> when the sweep's bounds overlap <see cref="WorldBounds"/>.</returns>
    public bool MightHit(Vector3 from, Vector3 to, Vector3 halfExtents)
    {
        if (IsEmpty)
        {
            return false;
        }

        var sweep = new AABB(Vector3.Min(from, to) - halfExtents, Vector3.Max(from, to) + halfExtents);
        return WorldBounds.Intersects(sweep);
    }
}
