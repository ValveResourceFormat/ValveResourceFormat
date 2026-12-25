namespace ValveResourceFormat.Renderer;

/// <summary>What a trace or an overlap test collides with.</summary>
public sealed class CollisionGroup
{
    /// <summary>Gets or sets the group of solid geometry, which closely resembles the render mesh.</summary>
    public static CollisionGroup Default { get; set; } = new("default");

    /// <summary>Gets or sets the group of decals. Includes glass and fences.</summary>
    public static CollisionGroup Decal { get; set; } = new("decal", "passbullets");

    /// <summary>Gets or sets the group of players.</summary>
    public static CollisionGroup Player { get; set; } = new("player", "playerclip", "passbullets", "window");

    /// <summary>Gets or sets the group of footsteps. Leaves out player clips.</summary>
    public static CollisionGroup Footstep { get; set; } = new("footstep", "passbullets", "window");

    /// <summary>Gets or sets the group of grenades.</summary>
    public static CollisionGroup Grenade { get; set; } = new("grenade", "csgo_grenadeclip", "passbullets", "window");

    /// <summary>Gets or sets the group that only collides with ladders.</summary>
    public static CollisionGroup Ladder { get; set; } = new("ladder", "ladder") { OnlyTagged = true };

    /// <summary>Gets or sets the group that only collides with water.</summary>
    public static CollisionGroup Water { get; set; } = new("water", "water") { OnlyTagged = true };

    internal static CollisionGroup Everything { get; } = new("everything") { collidesWithAll = true };

    private readonly string[] tags;
    private bool collidesWithAll;

    /// <summary>Creates a group.</summary>
    /// <param name="name">The name that shapes can exclude.</param>
    /// <param name="tags">Interaction tags to collide with, such as <c>passbullets</c>, besides untagged geometry.</param>
    public CollisionGroup(string name, params string[] tags)
    {
        Name = name;
        this.tags = tags;
    }

    /// <summary>Gets the name that shapes can exclude.</summary>
    public string Name { get; }

    /// <summary>Gets the hashes of surface properties to pass through.</summary>
    public IReadOnlySet<uint>? IgnoredSurfaces { get; init; }

    /// <summary>Gets whether to pass through untagged geometry.</summary>
    public bool OnlyTagged { get; init; }

    internal bool Ignores(uint surfacePropertyHash) => IgnoredSurfaces != null && IgnoredSurfaces.Contains(surfacePropertyHash);

    internal bool Collides(string[] interactAs, string[] interactExclude)
    {
        if (collidesWithAll)
        {
            return true;
        }

        if (interactExclude.AsSpan().Contains(Name))
        {
            return false;
        }

        // Older assets tag plain solid geometry CONTENTS_SOLID, which counts as untagged
        if (!OnlyTagged && (interactAs.Length == 0 || interactAs.AsSpan().Contains("CONTENTS_SOLID")))
        {
            return true;
        }

        foreach (var tag in tags)
        {
            if (interactAs.AsSpan().Contains(tag))
            {
                return true;
            }
        }

        return false;
    }
}
