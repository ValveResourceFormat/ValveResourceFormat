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

    private readonly ulong name;
    private readonly ulong tags;
    private bool collidesWithAll;

    /// <summary>Creates a group.</summary>
    /// <param name="name">The name that shapes can exclude.</param>
    /// <param name="tags">Interaction tags to collide with, such as <c>passbullets</c>, besides untagged geometry.</param>
    public CollisionGroup(string name, params string[] tags)
    {
        Name = name;
        this.name = InteractMask.GetBits([name]);
        this.tags = InteractMask.GetBits(tags);
    }

    /// <summary>Gets the name that shapes can exclude.</summary>
    public string Name { get; }

    /// <summary>Gets whether to pass through untagged geometry.</summary>
    public bool OnlyTagged { get; init; }

#pragma warning disable CA1065, CA2225 // Only here so that code passing a name still compiles
    /// <summary>Gets a built-in group by name.</summary>
    /// <param name="name">The name of the group.</param>
    [Obsolete("Use CollisionGroup.Player and the other groups.")]
    public static implicit operator CollisionGroup(string name) => name switch
    {
        "default" => Default,
        "decal" => Decal,
        "player" => Player,
        "footstep" => Footstep,
        "grenade" => Grenade,
        "ladder" => Ladder,
        "water" => Water,
        _ => throw new ArgumentException($"Unknown collision group '{name}'.", nameof(name)),
    };
#pragma warning restore CA1065, CA2225

    internal bool Collides(InteractMask shape)
    {
        if (collidesWithAll)
        {
            return true;
        }

        if ((shape.Exclude & name) != 0)
        {
            return false;
        }

        return (shape.As & tags) != 0 || (shape.IsUntagged && !OnlyTagged);
    }
}
