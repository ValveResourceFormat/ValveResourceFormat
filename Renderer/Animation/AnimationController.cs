using System.Diagnostics;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.ResourceTypes.ModelFlex;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Drives a model's skeleton from whichever <see cref="AnimationPlayer"/> owns the animation being
    /// played: the model's own player, or the player of an external NM skeleton whose pose is remapped
    /// onto the model by bone name.
    /// </summary>
    public partial class AnimationController
    {
        private Action<AnimationBase?, int> updateHandler = (_, __) => { };

        /// <summary>
        /// The skeleton being animated.
        /// </summary>
        public Skeleton Skeleton { get; }

        /// <summary>
        /// The skeleton skinning bind pose.
        /// </summary>
        public Matrix4x4[] BindPose { get; }

        /// <summary>
        /// The skeleton inverse bind pose.
        /// </summary>
        public Matrix4x4[] InverseBindPose { get; }

        /// <summary>
        /// The flattened worldspace transform of each bone, according to the current animation frame.
        /// </summary>
        public Matrix4x4[] Pose { get; }

        private readonly AnimationPlayer modelPlayer;
        private readonly FlexController[] flexControllers;
        private readonly Dictionary<string, ExternalSkeleton> externalSkeletons = [];

        private readonly ClothRootPin[] clothRootPins;

        // The player producing the current pose; playback members forward to it.
        private AnimationPlayer player;

        // Retargets the current external player's pose onto the model skeleton, or null while the
        // model player is active.
        private SkeletonRetargeter? externalRetargeter;

        /// <summary>Gets or sets the playback speed multiplier applied to the animation timestep.</summary>
        public float FrametimeMultiplier { get; set; } = 1.0f;

        /// <summary>
        /// The parent animating transform.
        /// </summary>
        public Matrix4x4 Transform { get; set; } = Matrix4x4.Identity;

        /// <summary>Gets or sets the jiggle bones simulated on the pose on every update that advances time.</summary>
        public JiggleBoneSolver? JiggleBones
        {
            get;
            set
            {
                field = value;
                animatedPose = value == null ? [] : [.. Pose];
            }
        }

        // The pose before the jiggle bones moved it, which they start from again while the animation holds still
        private Matrix4x4[] animatedPose = [];

        /// <summary>Gets or sets the transform from model space to world space that the jiggle bones are simulated in.</summary>
        public Matrix4x4 ModelToWorld { get; set; } = Matrix4x4.Identity;

        /// <summary>
        /// Optional resolver from an attachment/bone name to a world position, used to place the sounds of
        /// animation events. TODO: rework this.
        /// </summary>
        public Func<string, Vector3?>? ResolvePosition
        {
            get => modelPlayer.ResolvePosition;
            set
            {
                modelPlayer.ResolvePosition = value;

                foreach (var external in externalSkeletons.Values)
                {
                    external.Player.ResolvePosition = value;
                }
            }
        }

        /// <summary>Gets or sets the sound event name of each tag that tagged sound events of the animations refer to.</summary>
        public IReadOnlyDictionary<string, string>? TaggedSounds
        {
            get => modelPlayer.TaggedSounds;
            set
            {
                modelPlayer.TaggedSounds = value;

                foreach (var external in externalSkeletons.Values)
                {
                    external.Player.TaggedSounds = value;
                }
            }
        }

        /// <summary>Raised for every animation graph clip event crossed by any of the controller's players, with the clip that crossed it.</summary>
        public event Action<AnimationPlayer.PlaybackClip, Animation.Event>? ClipEventFired;

        /// <summary>Raised for every sequence event crossed by any of the controller's players, with the clip that crossed it.</summary>
        public event Action<AnimationPlayer.PlaybackClip, AnimationEvent>? SequenceEventFired;

        private void ForwardEvents(AnimationPlayer eventPlayer)
        {
            eventPlayer.ClipEventFired += (clip, clipEvent) => ClipEventFired?.Invoke(clip, clipEvent);
            eventPlayer.SequenceEventFired += (clip, sequenceEvent) => SequenceEventFired?.Invoke(clip, sequenceEvent);
        }

        /// <summary>Gets or sets whether animations should loop when reaching the end.</summary>
        public bool Looping { get; set; } = true;

        /// <summary>
        /// Optional resolver from an animation or sequence name to the loaded <see cref="Animation"/>,
        /// used to resolve an auto layer's <see cref="AnimationAutoLayer.ReferencedAnimationName"/>.
        /// </summary>
        public Func<string, AnimationBase?>? AnimationLookup
        {
            get => modelPlayer.AnimationLookup;
            set
            {
                modelPlayer.AnimationLookup = value;

                foreach (var external in externalSkeletons.Values)
                {
                    external.Player.AnimationLookup = value;
                }
            }
        }

        /// <summary>Gets the currently active animation, or <see langword="null"/> if none is set.</summary>
        public AnimationBase? ActiveAnimation => player.ActiveAnimation;

        /// <summary>Gets the frame cache used to retrieve and interpolate frames on the model skeleton.</summary>
        public AnimationFrameCache FrameCache => modelPlayer.FrameCache;

        /// <summary>Gets the decoded animation frame data for the current tick, or <see langword="null"/> when no animation is active.</summary>
        public Frame? AnimationFrame { get; private set; }

        /// <summary>
        /// Takes the root motion the last <see cref="Update"/> advanced through, as a rigid transform to
        /// compose onto whatever the animation drives, and clears it. Identity when playback did not advance.
        /// </summary>
        public Matrix4x4 ConsumeRootMotionDelta() => player.ConsumeRootMotionDelta();

        /// <summary>Gets or sets whether animation playback is paused. Changing the value forces a pose update.</summary>
        public bool IsPaused
        {
            get => player.IsPaused;
            set => player.IsPaused = value;
        }

        /// <summary>
        /// Advances the attached animation graph by one step on the next update while <see cref="IsPaused"/>,
        /// as that frame's only update.
        /// </summary>
        /// <param name="timeStep">How far to advance, in seconds, before <see cref="FrametimeMultiplier"/>.</param>
        public void StepGraph(float timeStep) => player.StepGraph(timeStep * FrametimeMultiplier);

        /// <summary>Gets or sets whether the active animation is composed over the bind pose.</summary>
        public bool ApplyAdditive
        {
            get => player.ApplyAdditive;
            set => player.ApplyAdditive = value;
        }

        /// <summary>Gets or sets the current frame index of the active animation.</summary>
        public int Frame
        {
            get => player.Frame;
            set => player.Frame = value;
        }

        /// <summary>Gets or sets the current playback time in seconds.</summary>
        public float Time
        {
            get => player.Time;
            set => player.Time = value;
        }

        /// <summary>Gets whether the active animation clip has finished playing.</summary>
        public bool ActiveClipFinished => player.ActiveClipFinished;

        /// <summary>Gets the clips of the player currently driving the pose.</summary>
        public IReadOnlyDictionary<string, AnimationPlayer.PlaybackClip> Clips => player.Clips;

        /// <summary>Whether <paramref name="clip"/> is a clip of the player driving the pose, and has weight.</summary>
        internal bool IsPlaying(AnimationPlayer.PlaybackClip clip) => clip.Weight > 0f && player.HasClip(clip);

        /// <summary>
        /// Initializes a new <see cref="AnimationController"/> for the given skeleton and flex controllers,
        /// computing the bind pose and inverse bind pose matrices.
        /// </summary>
        /// <param name="skeleton">The skeleton whose bones define the rig.</param>
        /// <param name="flexControllers">The flex controllers used for facial/morph animation.</param>
        /// <param name="clothRootPins">The pins that hold procedural cloth roots to their animated anchor bones.</param>
        public AnimationController(Skeleton skeleton, FlexController[] flexControllers, ClothRootPin[] clothRootPins)
        {
            Skeleton = skeleton;
            this.flexControllers = flexControllers;
            this.clothRootPins = clothRootPins;
            BindPose = ComputeBindPose(skeleton);
            InverseBindPose = new Matrix4x4[skeleton.Bones.Length];
            Pose = [.. BindPose];

            foreach (var root in skeleton.Roots)
            {
                GetInverseBindPoseRecursive(root, Matrix4x4.Identity, InverseBindPose);
            }

            // The model player writes directly into our pose buffer.
            modelPlayer = new AnimationPlayer(skeleton, flexControllers, BindPose, Pose);
            player = modelPlayer;
            ForwardEvents(modelPlayer);
        }

        private static Matrix4x4[] ComputeBindPose(Skeleton skeleton)
        {
            var bindPose = new Matrix4x4[skeleton.Bones.Length];

            foreach (var root in skeleton.Roots)
            {
                Skeleton.ComputeWorldSubtree(root, Matrix4x4.Identity, null, bindPose);
            }

            return bindPose;
        }

        /// <summary>
        /// Advances the animation by <paramref name="timeStep"/> seconds and recomputes bone poses.
        /// </summary>
        /// <param name="timeStep">Elapsed time in seconds since the last update.</param>
        /// <returns><see langword="true"/> if the pose was updated; <see langword="false"/> if nothing changed.</returns>
        public bool Update(float timeStep)
        {
            if (BoneMergeParent is { } parent)
            {
                UpdateBoneMerge(parent);
                return true;
            }

            timeStep *= FrametimeMultiplier;

            // External skeletons are posed in their own space; Transform is applied during remapping below.
            if (!player.Update(timeStep, externalRetargeter == null ? Transform : Matrix4x4.Identity))
            {
                return StepJiggleBones(timeStep);
            }

            AnimationFrame = player.AnimationFrame;
            updateHandler(ActiveAnimation, Frame);

            if (externalRetargeter is { } retargeter)
            {
                Debug.Assert(player != modelPlayer, "Remapping from the model player would alias the pose buffer.");

                foreach (var root in Skeleton.Roots)
                {
                    if (root.IsProceduralCloth)
                    {
                        continue;
                    }

                    retargeter.RetargetSubtree(root, Transform, player.Pose, Pose);
                }
            }
            else if (AnimationFrame == null)
            {
                // The model player already wrote the bind pose into our buffer.
                return FinishPose(timeStep);
            }

            ApplyClothRootPose();
            return FinishPose(timeStep);
        }

        private bool FinishPose(float timeStep)
        {
            if (JiggleBones != null)
            {
                Pose.CopyTo(animatedPose, 0);
            }

            return EvaluateJiggleBones(timeStep);
        }

        /// <summary>
        /// Moves the jiggle bones from the stored animated pose, as the simulation steps them while the animation holds still.
        /// </summary>
        /// <returns><see langword="true"/> if the pose was updated.</returns>
        private bool StepJiggleBones(float timeStep)
        {
            if (JiggleBones == null || timeStep <= 0f)
            {
                return false;
            }

            animatedPose.CopyTo(Pose, 0);
            return EvaluateJiggleBones(timeStep);
        }

        private bool EvaluateJiggleBones(float timeStep)
        {
            if (JiggleBones != null && timeStep > 0f)
            {
                JiggleBones.Evaluate(Pose, ModelToWorld, timeStep);
            }

            ApplyInverseKinematics();
            return true;
        }

        /// <summary>
        /// Poses procedural cloth roots rigidly from the animated bone each one hangs from, so their
        /// skinning matrices equal that bone's.
        /// </summary>
        private void ApplyClothRootPose()
        {
            foreach (var pin in clothRootPins)
            {
                Pose[pin.Bone] = pin.Offset * Pose[pin.Anchor];
            }
        }

        /// <summary>
        /// Sets the active animation, resets playback to frame zero, and clears the frame cache.
        /// </summary>
        /// <param name="animation">The animation to activate, or <see langword="null"/> to clear.</param>
        public void SetAnimation(AnimationBase? animation)
        {
            SetAnimation(animation, 0f);
        }

        /// <summary>
        /// Sets the active animation with a blend-in time for smooth transitions, playing it on the
        /// external skeleton it targets when it has one.
        /// </summary>
        /// <param name="animation">The animation to activate, or <see langword="null"/> to clear.</param>
        /// <param name="blendTime">The time in seconds to blend from previous animations to the new animation.</param>
        /// <param name="warp">Whether re-activating the animation already playing should cross over
        /// into a second instance of it rather than restarting it in place.</param>
        public void SetAnimation(AnimationBase? animation, float blendTime, bool warp = false)
        {
            var newPlayer = modelPlayer;
            SkeletonRetargeter? newRetargeter = null;

            if (animation is ClipAnimation clipAnimation && externalSkeletons.TryGetValue(clipAnimation.Clip.SkeletonName, out var external))
            {
                newPlayer = external.Player;
                newRetargeter = external.Retargeter;
            }

            if (newPlayer != player)
            {
                newPlayer.IsPaused = player.IsPaused;
                player.ClearClips();
            }

            player = newPlayer;
            externalRetargeter = newRetargeter;

            player.SetAnimation(animation, blendTime, Looping, warp);
            updateHandler(ActiveAnimation, -1);
        }

        /// <summary>
        /// Attaches an animation graph as the pose source, playing it on the player of the skeleton the graph
        /// animates: the model's own, or an external one registered if needed. Pass <see langword="null"/>
        /// to detach the graph from the current player and return to clip playback.
        /// </summary>
        /// <param name="graph">The animation graph to play, or <see langword="null"/> to detach.</param>
        public void SetAnimationGraph(IAnimationGraph? graph)
        {
            if (graph == null)
            {
                player.SetGraph(null);
                return;
            }

            var newPlayer = modelPlayer;
            SkeletonRetargeter? newRetargeter = null;

            if (graph.SkeletonName.Length > 0)
            {
                if (!externalSkeletons.TryGetValue(graph.SkeletonName, out var external))
                {
                    RegisterExternalSkeleton(graph.SkeletonName, graph.Skeleton);
                    external = externalSkeletons[graph.SkeletonName];
                }

                newPlayer = external.Player;
                newRetargeter = external.Retargeter;
            }

            if (newPlayer != player)
            {
                newPlayer.IsPaused = player.IsPaused;
                player.ClearClips();
                player.SetGraph(null);
            }

            player = newPlayer;
            externalRetargeter = newRetargeter;

            player.SetGraph(graph);
            updateHandler(ActiveAnimation, -1);
        }

        /// <summary>Pauses playback and seeks to the last frame of the active animation.</summary>
        public void PauseLastFrame()
        {
            IsPaused = true;
            Frame = ActiveAnimation == null ? 0 : ActiveAnimation.FrameCount - 1;
        }

        /// <summary>
        /// Returns the animation frame for the current time, using exact frame lookup when paused or interpolation during playback.
        /// </summary>
        /// <returns>The current animation frame, or <see langword="null"/> if no animation is active.</returns>
        public Frame? GetFrame() => player.GetFrame();

        /// <summary>
        /// Registers a callback invoked each time the animation frame changes, receiving the active animation and frame index.
        /// </summary>
        /// <param name="handler">The callback to invoke on each animation update.</param>
        public void RegisterUpdateHandler(Action<AnimationBase?, int> handler)
        {
            updateHandler = handler;
        }

        /// <summary>
        /// The player driving the pose when an external skeleton's animation is active, or
        /// <see langword="null"/> while the model's own skeleton is being animated.
        /// </summary>
        public AnimationPlayer? CurrentPlayer => player == modelPlayer ? null : player;

        /// <summary>
        /// An external NM skeleton the model can be animated from, and the retargeter mapping its
        /// poses back onto the model skeleton.
        /// </summary>
        /// <param name="Player">The player animating the external skeleton.</param>
        /// <param name="Retargeter">Retargets the external skeleton's poses onto the model skeleton.</param>
        public readonly record struct ExternalSkeleton(AnimationPlayer Player, SkeletonRetargeter Retargeter)
        {
            /// <summary>The external skeleton.</summary>
            public Skeleton Skeleton => Player.Skeleton;
        }

        /// <summary>
        /// Gets the external skeletons registered for playback, indexed by skeleton name.
        /// </summary>
        public IReadOnlyDictionary<string, ExternalSkeleton> ExternalSkeletons => externalSkeletons;

        /// <summary>
        /// Whether the animation can play correctly on this controller.
        /// </summary>
        public bool IsPlayable(AnimationBase animation)
        {
            if (animation is ClipAnimation clipAnimation)
            {
                return externalSkeletons.ContainsKey(clipAnimation.TargetSkeletonName);
            }

            return true;
        }

        /// <summary>
        /// Registers an external skeleton animations can be played on, creating a bone remapping table.
        /// </summary>
        /// <param name="skeletonName">The name identifying the external skeleton.</param>
        /// <param name="skeleton">The external skeleton to register.</param>
        public void RegisterExternalSkeleton(string skeletonName, Skeleton skeleton)
        {
            var retargeter = new SkeletonRetargeter(Skeleton, skeleton);

            var bindPose = ComputeBindPose(skeleton);
            var externalPlayer = new AnimationPlayer(skeleton, [], bindPose, [.. bindPose])
            {
                ResolvePosition = ResolvePosition,
                TaggedSounds = TaggedSounds,
                AnimationLookup = AnimationLookup,
            };

            ForwardEvents(externalPlayer);
            externalSkeletons[skeletonName] = new(externalPlayer, retargeter);
        }

        /// <summary>
        /// Registers a bone mask for per-bone transform weighting.
        /// </summary>
        /// <param name="name">The name of the bone mask.</param>
        /// <param name="boneWeights">Dictionary mapping bone names to weight values (0.0 to 1.0).</param>
        /// <param name="skeletonName">Optional external skeleton to register the mask on.</param>
        public void RegisterBoneMask(string name, Dictionary<string, float> boneWeights, string? skeletonName = null)
        {
            var target = skeletonName != null && externalSkeletons.TryGetValue(skeletonName, out var external)
                ? external.Player
                : modelPlayer;

            target.RegisterBoneMask(name, boneWeights);
        }

        /// <summary>
        /// Registers a morph mask for per-flex-controller weighting on the model player.
        /// </summary>
        /// <param name="name">The name of the morph mask.</param>
        /// <param name="controllerWeights">Dictionary mapping flex controller names to weight values.</param>
        public void RegisterMorphMask(string name, Dictionary<string, float> controllerWeights) => modelPlayer.RegisterMorphMask(name, controllerWeights);

        /// <summary>
        /// Registers a pose parameter a blend sequence positions its animations along, on the model player.
        /// </summary>
        public void RegisterPoseParameter(PoseParameter parameter) => modelPlayer.RegisterPoseParameter(parameter);

        /// <summary>Gets the pose parameters registered on the model player.</summary>
        public IReadOnlyCollection<PoseParameter> PoseParameters => modelPlayer.PoseParameters;

        /// <summary>Sets the live value of a registered pose parameter, clamped to its range.</summary>
        public void SetPoseParameter(string name, float value) => modelPlayer.SetPoseParameter(name, value);

        /// <summary>Gets the live value of a pose parameter, or zero for one that was never set.</summary>
        public float GetPoseParameter(string name) => modelPlayer.GetPoseParameter(name);

        /// <summary>
        /// Sets the blend weight for a clip with the specified animation name.
        /// </summary>
        /// <param name="name">The name of the animation.</param>
        /// <param name="weight">The weight value (0.0 to 1.0).</param>
        /// <param name="restartIfNew">Whether to restart the animation if it's just now fading in.</param>
        public void SetAnimationWeight(string name, float weight, bool restartIfNew = false)
            => player.SetAnimationWeight(name, weight, restartIfNew);

        /// <summary>
        /// Sets properties for a clip with the specified animation name.
        /// </summary>
        /// <param name="name">The name of the animation.</param>
        /// <param name="time">Optional playback time to set.</param>
        /// <param name="looping">Optional looping flag to set.</param>
        /// <param name="boneMask">Optional bone mask name to set.</param>
        public void SetAnimationProperties(string name, float? time = null, bool? looping = null, string? boneMask = null)
            => player.SetAnimationProperties(name, time, looping, boneMask);

        /// <summary>
        /// Recursively computes the inverse bind pose matrix for each bone in the hierarchy.
        /// </summary>
        /// <param name="bone">The current bone to process.</param>
        /// <param name="parent">The accumulated inverse bind pose from the parent.</param>
        /// <param name="boneMatrices">The output array to store computed inverse bind pose matrices.</param>
        private static void GetInverseBindPoseRecursive(Bone bone, Matrix4x4 parent, Span<Matrix4x4> boneMatrices)
        {
            boneMatrices[bone.Index] = parent * bone.InverseBindPose;

            foreach (var child in bone.Children)
            {
                GetInverseBindPoseRecursive(child, boneMatrices[bone.Index], boneMatrices);
            }
        }
    }
}
