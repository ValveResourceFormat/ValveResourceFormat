using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.Audio;

/// <summary>
/// A sound event definition with its properties parsed out of the key-values once.
/// Also carries mutable per-event playback state (last picked track, last play time).
/// </summary>
public sealed class SoundEventDefinition
{
    /// <summary>Gets the sound event name this definition was loaded under.</summary>
    public string Name { get; }

    /// <summary>Gets the underlying key-values, with the "base" chain already merged in.</summary>
    public KVObject Data { get; }

    /// <summary>Gets the sound event type ("csgo_mega"), empty when the definition has none.</summary>
    public string Type { get; }

    /// <summary>Gets the position, or null when all zero (an authoring placeholder).</summary>
    public Vector3? Position { get; }

    /// <summary>
    /// Gets whether child events play at this event's position ("set_child_position", e.g. a footstep's gear
    /// rustle follows the player), on by default for "csgo_mega". When false, children use their own authored positions.
    /// Read by the base <see cref="SoundEvent.StartAsChild"/>, so it lives here regardless of event type.
    /// </summary>
    public bool SetChildPosition { get; }

    /// <summary>Gets the offset added to the position (e.g. footsteps play 20 units above the ground).</summary>
    public Vector3 PositionOffset { get; }

    /// <summary>
    /// Gets the base volume, replaced by <see cref="SoundEvent.VolumeOverride"/> when set. Unit depends on the
    /// sub type: CS2 events author this linear (0-1); Deadlock events author it in decibels.
    /// </summary>
    public float Volume { get; }

    /// <summary>Gets the base playback rate multiplier.</summary>
    public float Pitch { get; }

    /// <summary>Gets the delay in seconds before the sound starts.</summary>
    public float Delay { get; }

    /// <summary>Gets the fade-in length in seconds, zero to start at full volume.</summary>
    public float FadeIn { get; }

    /// <summary>Gets the stop-fade length in seconds, zero to use the caller's fallback.</summary>
    public float FadeOut { get; }

    /// <summary>
    /// Gets how strongly geometry between the listener and the sound attenuates it
    /// ("occlusion_intensity", or "occlusion_scale" in hlvr): 0 (the default) is
    /// not occludable, 1 is fully muted when blocked.
    /// </summary>
    public float OcclusionIntensity { get; }

    /// <summary>
    /// Gets whether replays within <see cref="BlockDuration"/> are dropped ("block_matching_events",
    /// or "block_match_this_event" in hlvr).
    /// </summary>
    public bool BlockMatchingEvents { get; }
    /// <summary>Gets how long replays are blocked for, in seconds.</summary>
    public float BlockDuration { get; }

    /// <summary>Gets how close to the earlier play a replay has to be to get blocked, or zero to block it anywhere ("block_distance").</summary>
    public float BlockDistance { get; }

    /// <summary>
    /// Gets whether a replay is only blocked by an earlier play of the same entity ("block_match_entity"), as footsteps are.
    /// </summary>
    public bool BlockMatchEntity { get; }

    /// <summary>
    /// Gets whether the sound stays where it started ("use_world_position") rather than following the entity that makes it.
    /// </summary>
    public bool UseWorldPosition { get; }

    /// <summary>
    /// Gets whether the sound follows the player even with <see cref="UseWorldPosition"/> ("use_entity_position_if_local_player").
    /// </summary>
    public bool FollowsLocalPlayer { get; }

    /// <summary>Gets whether the event replays itself on an interval.</summary>
    public bool EnableRetrigger { get; }
    /// <summary>Gets the lower bound of the retrigger interval, in seconds.</summary>
    public float RetriggerIntervalMin { get; }
    /// <summary>Gets the upper bound of the retrigger interval, in seconds.</summary>
    public float RetriggerIntervalMax { get; }

    /// <summary>
    /// The last track index picked for this event, or -1 when it has never played.
    /// Kept here rather than in a table keyed by the definition so repeat plays touch nothing but this field.
    /// </summary>
    internal int LastTrackIndex = -1;

    /// <summary>Stopwatch timestamp and position of a play.</summary>
    internal record struct PlayRecord(long Timestamp, Vector3 Position);

    /// <summary>The last play, for <see cref="BlockMatchingEvents"/>.</summary>
    internal PlayRecord LastPlayed;

    /// <summary>
    /// The last play by each entity, for <see cref="BlockMatchEntity"/>. Created on the first such play.
    /// </summary>
    internal ConditionalWeakTable<BaseEntity, StrongBox<PlayRecord>>? LastPlayedByEntity;

    /// <summary>
    /// Child definitions, resolved through the bank on first play and cached for every instance and retrigger.
    /// </summary>
    internal SoundEventDefinition?[]? ChildDefinitions;

    /// <summary>
    /// Stopped instances of this definition, reused by the next <see cref="SoundEventPlayer.Play"/> instead of
    /// building a new provider tree per play. Created on first play, grows to peak concurrency and stays there.
    /// Lock the list itself: instances return from the mixing thread (a sound running dry mid-read) and the
    /// game thread (explicit stops).
    /// </summary>
    internal List<SoundEvent>? IdlePool;

    internal SoundEventDefinition(string name, KVObject data)
    {
        Name = name;
        Data = data;

        Type = data.GetStringProperty("type", string.Empty);
        SetChildPosition = data.GetSoundBool("set_child_position", defaultValue: Type == "csgo_mega");

        // An all-zero position is an authoring placeholder (see "position_N" metadata) that the
        // map or game code is expected to fill in, not a real world position
        var position = data.GetSoundVector3("position");

        if (position != Vector3.Zero)
        {
            Position = position;
        }

        PositionOffset = data.GetSoundVector3("position_offset");

        Volume = data.GetSoundFloat("volume", 1f);
        Pitch = data.GetSoundFloat("pitch", 1f);
        Delay = data.GetSoundFloat("delay");
        FadeIn = data.GetSoundFloat("volume_fade_in");
        FadeOut = data.GetSoundFloat("volume_fade_out");
        // TODO: Deadlock types and "hlvr_2d_w_occlusion" default "occlusion_scale" to 1, which is not applied
        // because a blocked trace here mutes fully; confirm how strongly those types attenuate when occluded
        OcclusionIntensity = data.ContainsKey("occlusion_intensity")
            ? data.GetSoundFloat("occlusion_intensity")
            : data.GetSoundFloat("occlusion_scale");

        // TODO: "choreo_3d" defaults "block_matching_events" to on too, for 1s
        var isMega = Type == "csgo_mega";
        BlockMatchingEvents = data.GetSoundBool("block_matching_events", defaultValue: isMega) || data.GetSoundBool("block_match_this_event");
        BlockDuration = data.GetSoundFloat("block_duration", isMega ? 0.01f : 0f);
        BlockDistance = data.GetSoundFloat("block_distance", isMega ? 12f : 0f);
        BlockMatchEntity = data.GetSoundBool("block_match_entity", defaultValue: isMega);

        UseWorldPosition = data.GetSoundBool("use_world_position");
        FollowsLocalPlayer = data.GetSoundBool("use_entity_position_if_local_player");

        EnableRetrigger = data.GetSoundBool("enable_retrigger");
        RetriggerIntervalMin = data.GetSoundFloat("retrigger_interval_min", 1f);
        RetriggerIntervalMax = data.GetSoundFloat("retrigger_interval_max", 1f);
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} ({Type})");
}
