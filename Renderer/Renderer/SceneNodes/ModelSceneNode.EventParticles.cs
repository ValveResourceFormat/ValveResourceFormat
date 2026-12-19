using ValveResourceFormat.Particles;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.SceneNodes
{
    /// <summary>
    /// Creates and stops the particle effects the animation events of the model call for.
    /// </summary>
    public partial class ModelSceneNode
    {
        /// <summary>
        /// Gets or sets whether the animation events of the model create particle effects.
        /// </summary>
        public bool CreatesEventParticles { get; set; }

        // Event is the clip event, or the data of the sequence event, that created the effect
        private sealed record EventParticle(ParticleSceneNode Node, AnimationPlayer.PlaybackClip Clip, object Event, bool StopOnSequenceChange, bool StopImmediately)
        {
            public bool Stopping { get; set; }
        }

        private readonly List<EventParticle> eventParticles = [];

        private void OnSequenceEvent(AnimationPlayer.PlaybackClip clip, AnimationEvent sequenceEvent)
        {
            var data = sequenceEvent.EventData;

            if (!CreatesEventParticles || data == null)
            {
                return;
            }

            switch (sequenceEvent.Name)
            {
                case "AE_CL_CREATE_PARTICLE_EFFECT":
                case "AE_CL_CREATE_PARTICLE_EFFECT_CFG":
                case "AE_SV_CREATE_PARTICLE_EFFECT_CFG":
                    var configuration = sequenceEvent.Name.EndsWith("_CFG", StringComparison.Ordinal) ? data.GetStringProperty("config") ?? string.Empty : null;

                    StartEventParticle(clip, data, data.GetStringProperty("name"), configuration,
                        [ReadEventAttachment(data, string.Empty), ReadEventAttachment(data, "_cp1")],
                        data.GetBooleanProperty("detach_from_owner"),
                        data.GetBooleanProperty("stop_on_seq_change"),
                        data.GetBooleanProperty("stop_immediately"));
                    break;

                case "AE_CL_STOP_PARTICLE_EFFECT":
                case "AE_SV_STOP_PARTICLE_EFFECT":
                    var particleName = data.GetStringProperty("name");
                    var immediately = data.GetBooleanProperty("stop_immediately");

                    foreach (var particle in eventParticles)
                    {
                        if (string.Equals(particle.Node.Name, particleName, StringComparison.OrdinalIgnoreCase))
                        {
                            StopEventParticle(particle, immediately);
                        }
                    }

                    break;
            }
        }

        private static (ParticleAttachment Type, string Point) ReadEventAttachment(KVObject data, string suffix)
            => (ParticleSceneNode.ParseAttachmentType(data.GetStringProperty("attachment_type" + suffix)) ?? ParticleAttachment.PATTACH_ABSORIGIN_FOLLOW,
                data.GetStringProperty("attachment_point" + suffix) ?? string.Empty);

        private void OnClipEvent(AnimationPlayer.PlaybackClip clip, Animation.Event clipEvent)
        {
            if (!CreatesEventParticles || clipEvent is not Animation.ParticleEvent particleEvent || particleEvent.Relevance == Animation.EventRelevance.ServerOnly)
            {
                return;
            }

            var configuration = particleEvent.Type == Animation.ParticleEvent.ParticleEventType.Create_CFG ? particleEvent.Config : null;

            StartEventParticle(clip, particleEvent, particleEvent.ParticleSystem, configuration,
                [(particleEvent.AttachmentType0, particleEvent.AttachmentPoint0), (particleEvent.AttachmentType1, particleEvent.AttachmentPoint1)],
                particleEvent.DetachFromOwner,
                stopOnSequenceChange: !particleEvent.DetachFromOwner,
                particleEvent.StopImmediately);
        }

        private void StartEventParticle(AnimationPlayer.PlaybackClip clip, object source, string? particleName, string? configuration,
            (ParticleAttachment Type, string Point)[] attachments, bool detached, bool stopOnSequenceChange, bool stopImmediately)
        {
            if (string.IsNullOrEmpty(particleName))
            {
                return;
            }

            // A looping clip crossing the event again replaces the effect it created the last time
            foreach (var particle in eventParticles)
            {
                if (particle.Event == source && ReferenceEquals(particle.Clip, clip))
                {
                    StopEventParticle(particle, immediately: false);
                }
            }

            var node = ParticleSceneNode.CreateForModelEvent(this, particleName, configuration, attachments, detached);

            if (node == null)
            {
                return;
            }

            node.Layers = [WorldLayer.Particles];

            if (EntityInstance is { } entity)
            {
                entity.AddNode(node, followsEntity: false);
            }
            else
            {
                Scene.Add(node, dynamic: true);
            }

            eventParticles.Add(new EventParticle(node, clip, source, stopOnSequenceChange, stopImmediately));
        }

        private static void StopEventParticle(EventParticle particle, bool immediately)
        {
            if (immediately)
            {
                particle.Node.Stop();
            }
            else if (!particle.Stopping)
            {
                particle.Node.PlayEndCap();
            }

            particle.Stopping = true;
        }

        /// <summary>
        /// Stops the effects whose clip stopped playing, if their event asks for it, and removes the effects
        /// that have finished or were stopped immediately.
        /// </summary>
        private void UpdateEventParticles()
        {
            for (var i = eventParticles.Count - 1; i >= 0; i--)
            {
                var particle = eventParticles[i];

                if (particle.StopOnSequenceChange && !particle.Stopping && !AnimationController.IsPlaying(particle.Clip))
                {
                    StopEventParticle(particle, particle.StopImmediately);
                }

                if (particle.Node.IsFinished || (particle.Stopping && !particle.Node.IsPlaying))
                {
                    RemoveEventParticle(particle.Node);
                    eventParticles.RemoveAt(i);
                }
            }
        }

        private void RemoveEventParticle(ParticleSceneNode node)
        {
            if (node.EntityInstance is { } entity)
            {
                entity.RemoveNode(node);
                return;
            }

            Scene.Remove(node, dynamic: true);
            node.Delete();
        }
    }
}
