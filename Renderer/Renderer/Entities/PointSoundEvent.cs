using ValveResourceFormat.Renderer.Audio;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.Entities;

/// <summary>
/// <c>point_soundevent</c>. Plays a sound event, either the moment the map starts or whenever entity I/O
/// tells it to.
/// </summary>
/// <seealso href="https://s2v.app/SchemaExplorer/cs2/server/CSoundEventEntity">CSoundEventEntity</seealso>
public sealed partial class PointSoundEvent : BaseEntity
{
    /// <summary>Gets the sound event this plays.</summary>
    public string? SoundName { get; private set; }

    /// <summary>Gets whether the sound is playing.</summary>
    public bool IsPlaying => playing.Playing;

    private SoundHandle playing;

    /// <summary>Initializes a <c>point_soundevent</c> from its keyvalues.</summary>
    public PointSoundEvent(EntitySystem system, EntitySpawnInfo spawnInfo) : base(system, spawnInfo)
    {
    }

    /// <inheritdoc/>
    public override void Spawn()
    {
        base.Spawn();

        SoundName = KeyValues.GetStringProperty("soundname");
    }

    /// <inheritdoc/>
    public override void Activate()
    {
        if (!KeyValues.GetBooleanProperty("startonspawn"))
        {
            return;
        }

        // Starts on the first tick, not here: entities activate while the map is still loading and it
        // should not be audible before it is on screen
        SetNextThink(EntitySystem.CurrentTime + EntitySystem.TickInterval);
    }

    /// <inheritdoc/>
    public override void Think() => StartSound();

    /// <summary>Starts the sound, restarting it if it was already going.</summary>
    public void StartSound()
    {
        if (string.IsNullOrEmpty(SoundName))
        {
            return;
        }

        StopSound();

        playing = PlayAtSource(SoundName);
    }

    /// <summary>Stops the sound, if it is playing.</summary>
    public void StopSound()
    {
        playing.Stop();
        playing = default;
    }

    /// <inheritdoc/>
    protected override void OnRemove()
    {
        StopSound();

        base.OnRemove();
    }

    [EntityInput("StartSound")]
    private void InputStartSound(EntityInputData data) => StartSound();

    [EntityInput("StopSound")]
    private void InputStopSound(EntityInputData data) => StopSound();

    // At the source entity or its attachment, else at this entity
    private SoundHandle PlayAtSource(string soundName)
    {
        if (KeyValues.GetBooleanProperty("tolocalplayer"))
        {
            return Sound.Play(soundName);
        }

        var sourceEntityName = KeyValues.GetStringProperty("sourceentityname");
        var source = string.IsNullOrEmpty(sourceEntityName) ? null : EntitySystem.FindByTargetName(sourceEntityName);

        if (source == null)
        {
            return Sound.Play(soundName, this);
        }

        var attachmentName = KeyValues.GetStringProperty("sourceentityattachment");

        if (!string.IsNullOrEmpty(attachmentName)
            && source.RootNode is ModelSceneNode sourceModel
            && sourceModel.Attachments.ContainsKey(attachmentName))
        {
            return Sound.Play(soundName, sourceModel.GetAttachmentTransform(attachmentName).Translation);
        }

        // The offset is relative to the source, and this entity is already placed at the source plus the offset
        return Sound.Play(soundName, KeyValues.GetBooleanProperty("uselocaloffset") ? this : source);
    }
}
