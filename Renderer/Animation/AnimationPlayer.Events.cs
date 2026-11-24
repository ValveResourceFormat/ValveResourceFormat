using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Fires the events of the clips the player advances, and plays the sounds of sound events.
    /// </summary>
    public partial class AnimationPlayer
    {
        /// <summary>
        /// Raised for every event of an animation graph clip crossed while the player advances its clips, on the
        /// thread that updates it, which may be a worker. Consumers filter for the event types they handle.
        /// </summary>
        public event Action<Animation.Event>? ClipEventFired;

        /// <summary>
        /// Raised for every event of a sequence animation crossed while the player advances its clips.
        /// Separate from <see cref="ClipEventFired"/> because sequence events are structs.
        /// Passing one to a delegate of their shared interface would box it on every fire.
        /// </summary>
        public event Action<AnimationEvent>? SequenceEventFired;

        /// <summary>
        /// Fires the events of a clip crossed while it advanced from <paramref name="previousTime"/> to
        /// <paramref name="newTime"/>. Events of a clip blended out to zero weight are not raised.
        /// </summary>
        /// <param name="clip">The clip that advanced.</param>
        /// <param name="previousTime">The clip's playback time in seconds before the update.</param>
        /// <param name="newTime">The clip's playback time in seconds after the update.</param>
        /// <param name="finished">Whether this was the last update of a non looping clip, see <see cref="SampledAnimationEvents{T}"/>.</param>
        private void SampleEvents(PlaybackClip clip, float previousTime, float newTime, bool finished)
        {
            if (clip.Weight <= 0f)
            {
                return;
            }

            var duration = clip.Animation.Duration;

            if (clip.Animation is ClipAnimation clipAnimation)
            {
                var clipHandler = ClipEventFired;

                foreach (var clipEvent in new SampledAnimationEvents<Animation.Event>(clipAnimation.Events, duration, previousTime, newTime, finished))
                {
                    clipHandler?.Invoke(clipEvent);

                    if (clipEvent is Animation.SoundEvent { Relevance: not Animation.EventRelevance.ServerOnly } soundEvent)
                    {
                        pendingClipSounds.Add((clip, soundEvent, newTime, finished));
                    }
                }
            }
            else if (clip.Animation is SequenceAnimation sequence)
            {
                var sequenceHandler = SequenceEventFired;

                foreach (var sequenceEvent in new SampledAnimationEvents<AnimationEvent>(sequence.Events, duration, previousTime, newTime, finished))
                {
                    sequenceHandler?.Invoke(sequenceEvent);

                    if (IsPlaySoundEvent(sequenceEvent))
                    {
                        pendingSequenceSounds.Add(sequenceEvent);
                    }
                }
            }
        }

        #region Sounds

        /// <summary>Gets or sets the resolver from an attachment name to a world position, an empty name being the model itself.</summary>
        public Func<string, Vector3?>? ResolvePosition { get; set; }

        /// <summary>Gets or sets the sound event name of each tag that tagged sound events of the animations refer to.</summary>
        public IReadOnlyDictionary<string, string>? TaggedSounds { get; set; }

        private readonly record struct ActiveClipSound(
            Audio.SoundHandle Handle,
            PlaybackClip Clip,
            Animation.SoundEvent Event,
            float FireTime);

        private readonly List<ActiveClipSound> activeClipSounds = [];

        // Sound events the updates crossed, played by PlayEventSounds as the sound player is not thread safe
        private readonly List<(PlaybackClip Clip, Animation.SoundEvent Event, float NewTime, bool Finished)> pendingClipSounds = [];
        private readonly List<AnimationEvent> pendingSequenceSounds = [];

        // Whether the clips advanced since the active clip sounds were last checked for interruption
        private bool clipSoundsAdvanced;

        /// <summary>Gets whether <see cref="PlayEventSounds"/> has sounds to start or stop.</summary>
        public bool HasEventSounds => pendingClipSounds.Count > 0 || pendingSequenceSounds.Count > 0
            || (clipSoundsAdvanced && activeClipSounds.Count > 0);

        /// <summary>
        /// Plays the sounds of the events the last update crossed, and stops clip sounds it interrupted. Updates may
        /// run on worker threads, so this is called after them on the thread that owns the sound player.
        /// </summary>
        public void PlayEventSounds()
        {
            foreach (var (clip, soundEvent, newTime, finished) in pendingClipSounds)
            {
                PlayEventSound(clip, soundEvent, newTime, finished);
            }

            foreach (var sequenceEvent in pendingSequenceSounds)
            {
                PlayEventSound(sequenceEvent);
            }

            pendingClipSounds.Clear();
            pendingSequenceSounds.Clear();

            if (clipSoundsAdvanced)
            {
                clipSoundsAdvanced = false;
                UpdateActiveClipSounds();
            }
        }

        private void PlayEventSound(PlaybackClip clip, Animation.SoundEvent soundEvent, float newTime, bool finished)
        {
            var soundName = ResolveSoundName(soundEvent, TaggedSounds);

            if (soundName == null)
            {
                return;
            }

            var duration = clip.Animation.Duration;
            var currentTime = duration > 0f ? newTime % duration : newTime;

            var fireTime = finished && soundEvent.StartSeconds >= currentTime
                ? newTime
                : newTime - ((currentTime - soundEvent.StartSeconds + duration) % duration);

            // The eye position is the listener itself, play it unspatialized; the entity position plays at the entity
            var position = soundEvent.Position == Animation.SoundEvent.PositionType.EntityPos
                ? ResolvePosition?.Invoke(soundEvent.AttachmentName)
                : null;

            var handle = Sound.Play(soundName, position);

            if (handle.IsValid && soundEvent.DurationSeconds > 0f)
            {
                activeClipSounds.Add(new ActiveClipSound(handle, clip, soundEvent, fireTime));
            }
        }

        private static string? ResolveSoundName(Animation.SoundEvent soundEvent, IReadOnlyDictionary<string, string>? taggedSounds)
        {
            if (soundEvent is not Animation.TaggedSoundEvent)
            {
                return soundEvent.Name;
            }

            return taggedSounds?.GetValueOrDefault(soundEvent.Name);
        }

        private static bool IsPlaySoundEvent(AnimationEvent sequenceEvent)
            => sequenceEvent.Name is "AE_CL_PLAYSOUND" or "AE_CL_PLAYSOUND_ATTACHMENT" or "AE_CL_PLAYSOUND_POSITION";

        private void PlayEventSound(AnimationEvent sequenceEvent)
        {
            // The sound name is the "name" key of m_EventData, m_sOptions is unused for this event type
            var soundName = sequenceEvent.EventData?.GetStringProperty("name");

            if (string.IsNullOrEmpty(soundName))
            {
                return;
            }

            var isAttachment = sequenceEvent.Name == "AE_CL_PLAYSOUND_ATTACHMENT";
            var attachmentName = isAttachment ? sequenceEvent.EventData!.GetStringProperty("attachment") : string.Empty;

            Sound.Play(soundName, ResolvePosition?.Invoke(attachmentName));
        }

        private void UpdateActiveClipSounds()
        {
            for (var i = activeClipSounds.Count - 1; i >= 0; i--)
            {
                var (handle, clip, soundEvent, fireTime) = activeClipSounds[i];

                if (!handle.Started)
                {
                    activeClipSounds.RemoveAt(i);
                    continue;
                }

                // Clip removed, blended out, or restarted (time jumped backwards) counts as an interruption
                var interrupted = !clips.ContainsValue(clip) || clip.Weight <= 0f || clip.Time < fireTime;
                var elapsed = clip.Time - fireTime;

                if (interrupted)
                {
                    if (elapsed < soundEvent.DurationSeconds * soundEvent.DurationInterruptionThreshold)
                    {
                        handle.Stop();
                    }

                    activeClipSounds.RemoveAt(i);
                }
                else if (elapsed >= soundEvent.DurationSeconds)
                {
                    if (!soundEvent.ContinuePlayingSoundAtDurationEnd)
                    {
                        handle.Stop();
                    }

                    activeClipSounds.RemoveAt(i);
                }
            }
        }

        /// <summary>Pre-decodes every sound the animation's events can play. Call when the animation is loaded.</summary>
        public static void PrewarmAnimationSounds(AnimationBase animation, IReadOnlyDictionary<string, string>? taggedSounds)
        {
            PrewarmClipSounds(animation, taggedSounds);
            PrewarmLegacyAnimationEventSounds(animation);
        }

        private static void PrewarmClipSounds(AnimationBase animation, IReadOnlyDictionary<string, string>? taggedSounds)
        {
            if (animation is not ClipAnimation clipAnimation)
            {
                return;
            }

            foreach (var clipEvent in clipAnimation.Events)
            {
                if (clipEvent is not Animation.SoundEvent soundEvent)
                {
                    continue;
                }

                var soundName = ResolveSoundName(soundEvent, taggedSounds);

                if (soundName != null)
                {
                    Sound.Cache(soundName);
                }
            }
        }

        private static void PrewarmLegacyAnimationEventSounds(AnimationBase animation)
        {
            if (animation is not SequenceAnimation sequence)
            {
                return;
            }

            foreach (var sequenceEvent in sequence.Events)
            {
                if (!IsPlaySoundEvent(sequenceEvent))
                {
                    continue;
                }

                var soundName = sequenceEvent.EventData?.GetStringProperty("name");

                if (!string.IsNullOrEmpty(soundName))
                {
                    Sound.Cache(soundName);
                }
            }
        }

        #endregion
    }
}
