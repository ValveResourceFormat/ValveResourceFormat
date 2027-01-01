using ValveResourceFormat.Renderer.Audio;
using ValveResourceFormat.Renderer.Entities;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Entry point for sound event playback in a <see cref="RendererContext"/>; does nothing while no <see cref="SoundEventPlayer"/> exists.
/// </summary>
public sealed class Sound
{
    /// <summary>Gets the sound event player of the context, or null for silence. The newest <see cref="SoundEventPlayer"/> sets itself here until it is disposed.</summary>
    public SoundEventPlayer? Player { get; internal set; }

    /// <summary>
    /// Plays a sound event by name.
    /// </summary>
    /// <param name="soundEventName">Name of the sound event, e.g. "Base.Footstep".</param>
    /// <param name="position">World position of the sound, or null for non-spatialized playback.</param>
    /// <param name="channel">Optional channel name (e.g. "player"). Playing on a channel stops whatever was playing on that channel before.</param>
    /// <param name="volume">Optional programmatic volume, replacing the definition's volume property.</param>
    /// <returns>A handle to this play, or an inert one when no player exists or the event could not be played.</returns>
    public SoundHandle Play(string soundEventName, Vector3? position = null, string? channel = null, float? volume = null)
        => Player?.Play(soundEventName, position, channel, volume) is { } soundEvent ? new SoundHandle(soundEvent) : default;

    /// <summary>
    /// Plays a sound event at an entity. The sound follows the entity unless the event asks to stay where it started, and
    /// an event that blocks repeats only blocks those of the same entity.
    /// </summary>
    /// <param name="soundEventName">Name of the sound event, e.g. "Base.Footstep".</param>
    /// <param name="emitter">The entity that makes the sound.</param>
    /// <param name="volume">Optional programmatic volume, replacing the definition's volume property.</param>
    /// <returns>A handle to this play, or an inert one when no player exists or the event could not be played.</returns>
    public SoundHandle Play(string soundEventName, BaseEntity emitter, float? volume = null)
    {
        ArgumentNullException.ThrowIfNull(emitter);

        return Player?.Play(soundEventName, emitter.SoundOrigin, volume: volume, emitter: emitter) is { } soundEvent ? new SoundHandle(soundEvent) : default;
    }

    /// <summary>
    /// Stops the sound currently playing on the given channel, if any.
    /// </summary>
    public void StopChannel(string channel) => Player?.StopChannel(channel);

    /// <summary>Queues background decodes for every vsnd a sound event could play. Returns immediately.</summary>
    public void Cache(string soundEventName) => Player?.Cache(soundEventName);

    /// <summary>Registers a soundscape region playing a single sound event, or null when there is no player.</summary>
    public SoundEventPlayer.Soundscape? AddSoundscape(Vector3 position, float radius, string? soundEventName)
        => Player?.AddSoundscape(position, radius, soundEventName);

    /// <summary>Registers a classic scripted soundscape region, or null when there is no player.</summary>
    public SoundEventPlayer.Soundscape? AddScriptedSoundscape(Vector3 position, float radius, string? soundscapeName)
        => Player?.AddScriptedSoundscape(position, radius, soundscapeName);
}
