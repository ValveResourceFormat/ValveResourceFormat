using System.Linq;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.ResourceTypes.ModelData;

namespace ValveResourceFormat.Renderer.SceneNodes
{
    /// <summary>
    /// Scene node that visualizes model hitbox sets for debugging.
    /// </summary>
    public class HitboxSetSceneNode : SceneNode
    {
        class HitboxSetData
        {
            public required Hitbox[] HitboxSet { get; init; }
            public required HitboxSceneNode[] SceneNodes { get; init; }
            public required int[] HitboxBoneIndexes { get; init; }
        }

        readonly AnimationController animationController;

        readonly Dictionary<string, HitboxSetData> hitboxSets = [];
        HitboxSetData? currentSet;
        Skeleton skeleton => animationController.FrameCache.Skeleton;

        /// <summary>
        /// Builds scene nodes for all hitbox sets.
        /// </summary>
        /// <param name="scene">The scene this node belongs to.</param>
        /// <param name="animationController">The animation controller providing bone pose data.</param>
        /// <param name="hitboxSets">Named sets of hitboxes to visualize.</param>
        public HitboxSetSceneNode(Scene scene, AnimationController animationController, Dictionary<string, Hitbox[]> hitboxSets)
            : base(scene)
        {
            this.animationController = animationController;

            var boneIndexes = skeleton.Bones.Index()
                                            .ToDictionary(p => p.Item.Name.ToLowerInvariant(), p => p.Index);

            foreach (var pair in hitboxSets)
            {
                AddHitboxSet(pair.Key, pair.Value, boneIndexes);
            }
        }

        private void AddHitboxSet(string name, Hitbox[] hitboxSet, Dictionary<string, int> boneIndexes)
        {
            var sceneNodes = new HitboxSceneNode[hitboxSet.Length];
            var hitboxBoneIndexes = new int[hitboxSet.Length];

            for (var i = 0; i < hitboxSet.Length; i++)
            {
                var hitbox = hitboxSet[i];
                var sceneNode = HitboxSceneNode.Create(Scene, hitbox);

                // Added to the scene so the hitbox node gets an instance slot for its transform. This node updates and shows it
                sceneNode.Parent = this;
                sceneNode.Visible = false;
                Scene.Add(sceneNode, true);

                sceneNodes[i] = sceneNode;

                if (string.IsNullOrEmpty(hitbox.BoneName) || !boneIndexes.TryGetValue(hitbox.BoneName.ToLowerInvariant(), out var boneIndex))
                {
                    hitboxBoneIndexes[i] = -1;
                }
                else
                {
                    hitboxBoneIndexes[i] = boneIndex;
                }
            }

            var data = new HitboxSetData
            {
                HitboxSet = hitboxSet,
                HitboxBoneIndexes = hitboxBoneIndexes,
                SceneNodes = sceneNodes
            };

            hitboxSets.Add(name, data);
        }

        /// <summary>
        /// Activates the named hitbox set for rendering, or clears the active set when <paramref name="set"/> is <see langword="null"/>.
        /// </summary>
        public void SetHitboxSet(string? set)
        {
            SetVisible(currentSet, false);
            currentSet = set == null ? null : hitboxSets[set];
            SetVisible(currentSet, true);
        }

        private static void SetVisible(HitboxSetData? hitboxSetData, bool visible)
        {
            if (hitboxSetData == null)
            {
                return;
            }

            foreach (var node in hitboxSetData.SceneNodes)
            {
                node.Visible = visible;
            }
        }

        private static void UpdateHitboxSet(HitboxSetData hitboxSetData, ReadOnlySpan<Matrix4x4> boneMatrices, in Matrix4x4 worldTransform)
        {
            var hitboxSet = hitboxSetData.HitboxSet;
            for (var i = 0; i < hitboxSet.Length; i++)
            {
                var shape = hitboxSetData.SceneNodes[i];
                var hitbox = hitboxSet[i];
                var boneId = hitboxSetData.HitboxBoneIndexes[i];
                var targetTransform = boneId == -1 ? Matrix4x4.Identity : boneMatrices[boneId];

                if (hitbox.TranslationOnly)
                {
                    targetTransform = Matrix4x4.CreateTranslation(targetTransform.Translation);
                }

                shape.Transform = targetTransform * worldTransform;
            }
        }

        // Reads the pose of a model that another worker may be placing
        /// <inheritdoc/>
        protected internal override bool UpdatesInParallel => false;

        /// <inheritdoc/>
        public override void Update(Scene.UpdateContext context)
        {
            if (currentSet == null)
            {
                return;
            }

            UpdateHitboxSet(currentSet, animationController.Pose, Transform);
        }
    }
}
