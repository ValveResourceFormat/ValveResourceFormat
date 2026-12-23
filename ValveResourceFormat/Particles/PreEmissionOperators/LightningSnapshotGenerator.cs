using System.Collections;
using ValveResourceFormat.Animation;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Particles.Utils;

namespace ValveResourceFormat.Particles.PreEmissionOperators
{
    /// <summary>
    /// Builds a branching lightning bolt along a path between two control points and publishes it as a
    /// snapshot on a control point, for snapshot emitters and initializers to spawn one particle per
    /// bolt row.
    /// </summary>
    /// <remarks>
    /// The bolt is one flat list of rows. Each pass inserts a jittered midpoint between every pair of
    /// connected neighbours, and a midpoint may split off a branch, which is appended to the end of
    /// the list and subdivided by the passes that follow. Every run of connected rows is closed by
    /// separator rows with zero radius and an <see cref="ParticleField.AlphaAlternate"/> of 0, so a
    /// rope drawn through all of them in order draws the joins between runs at zero width.
    ///
    /// <para>The bolt is built along the straight line between the ends of <c>m_PathParams</c>, then
    /// bent onto the path when its midpoint is off the center of that line.</para>
    ///
    /// <para>The snapshot carries position, radius, the connected flag as alpha2 and a parametric
    /// texture coordinate as scratch float. <c>m_bSaveOffset</c> adds the path parameter and the
    /// control point pair as hitbox offset. It is padded to the row count of the first bolt (or
    /// <c>m_flDedicatedPool</c>) with separator rows at the end point, and capped at the system's
    /// particle limit.</para>
    /// </remarks>
    /// <seealso href="https://s2v.app/SchemaExplorer/cs2/particles/C_OP_LightningSnapshotGenerator">C_OP_LightningSnapshotGenerator</seealso>
    class LightningSnapshotGenerator : ParticleFunctionPreEmissionOperator
    {
        private const float MaxSegments = 8f;

        private readonly int snapshotControlPoint;
        private readonly ParticlePathParameters pathParams;
        private readonly bool saveOffset;

        private readonly INumberProvider segments = new LiteralNumberProvider(4f);
        private readonly INumberProvider offset = new LiteralNumberProvider(32f);
        private readonly INumberProvider offsetDecay = new LiteralNumberProvider(0.5f);
        private readonly INumberProvider recalcRate = new LiteralNumberProvider(-1f);
        private readonly INumberProvider uvScale = new LiteralNumberProvider(100f);
        private readonly INumberProvider uvOffset = new LiteralNumberProvider(0f);
        private readonly INumberProvider splitRate = new LiteralNumberProvider(0.25f);
        private readonly INumberProvider recursionSplitScale = new LiteralNumberProvider(1f);
        private readonly bool scaleBranchDistance;
        private readonly INumberProvider branchDistanceScale = new LiteralNumberProvider(1f);
        private readonly bool scaleBranchOffset;
        private readonly INumberProvider branchOffsetScale = new LiteralNumberProvider(1f);
        private readonly INumberProvider branchTwist = new LiteralNumberProvider(0.5f);
        private readonly ParticleLightningBranchBehavior branchBehavior;
        private readonly INumberProvider radiusStart = new LiteralNumberProvider(10f);
        private readonly INumberProvider radiusEnd = new LiteralNumberProvider(0f);
        private readonly INumberProvider dedicatedPool = new LiteralNumberProvider(-1f);

        private readonly BoltBuilder builder = new();

        private ParticleSnapshot? snapshot;
        private Vector3[] positions = [];
        private float[] radii = [];
        private float[] connected = [];
        private float[] textureCoordinates = [];
        private Vector3[] pathOffsets = [];

        private float nextGenerationTime;
        private int poolSize = -1;

        public LightningSnapshotGenerator(ParticleDefinitionParser parse) : base(parse)
        {
            snapshotControlPoint = parse.Int32("m_nCPSnapshot", snapshotControlPoint);
            pathParams = new ParticlePathParameters(parse, defaultEndControlPoint: 1);
            saveOffset = parse.Boolean("m_bSaveOffset", saveOffset);
            segments = parse.NumberProvider("m_flSegments", segments);
            offset = parse.NumberProvider("m_flOffset", offset);
            offsetDecay = parse.NumberProvider("m_flOffsetDecay", offsetDecay);
            recalcRate = parse.NumberProvider("m_flRecalcRate", recalcRate);
            uvScale = parse.NumberProvider("m_flUVScale", uvScale);
            uvOffset = parse.NumberProvider("m_flUVOffset", uvOffset);
            splitRate = parse.NumberProvider("m_flSplitRate", splitRate);
            recursionSplitScale = parse.NumberProvider("m_flRecursionSplitScale", recursionSplitScale);
            scaleBranchDistance = parse.Boolean("m_bScaleBranchDistance", scaleBranchDistance);
            branchDistanceScale = parse.NumberProvider("m_flBranchDistanceScale", branchDistanceScale);
            scaleBranchOffset = parse.Boolean("m_bScaleBranchOffset", scaleBranchOffset);
            branchOffsetScale = parse.NumberProvider("m_flBranchOffsetScale", branchOffsetScale);
            branchTwist = parse.NumberProvider("m_flBranchTwist", branchTwist);
            branchBehavior = parse.Enum("m_nBranchBehavior", branchBehavior);
            radiusStart = parse.NumberProvider("m_flRadiusStart", radiusStart);
            radiusEnd = parse.NumberProvider("m_flRadiusEnd", radiusEnd);
            dedicatedPool = parse.NumberProvider("m_flDedicatedPool", dedicatedPool);
        }

        public override void Reset()
        {
            nextGenerationTime = ParticleMath.FloatMin;
            poolSize = -1;
            snapshot = null;
        }

        /// <summary>Rebuilds the bolt on the next step and sizes its pool again, keeping the snapshot.</summary>
        public override void Restart(ParticleSystemState particleSystemState)
        {
            nextGenerationTime = ParticleMath.FloatMin;
            poolSize = -1;
        }

        /// <summary>
        /// Builds a new bolt once the system's age passes the next generation time. <c>m_flRecalcRate</c>
        /// is the period until the next one, so 0 rebuilds every step and a negative rate keeps the first.
        /// </summary>
        public override void Operate(ParticleSystemState particleSystemState, float frameTime, float strength)
        {
            if (particleSystemState.Data is not { } simulation || particleSystemState.Age <= nextGenerationTime)
            {
                return;
            }

            var period = recalcRate.NextNumber(particleSystemState);
            nextGenerationTime = period >= 0f ? particleSystemState.Age + period : float.MaxValue;

            var passes = segments.NextNumber(particleSystemState);
            passes = passes >= 0f ? MathF.Min(MaxSegments, passes) : 0f;

            builder.Random = particleSystemState.Random;
            builder.Passes = passes;
            builder.Offset = offset.NextNumber(particleSystemState);
            builder.OffsetDecay = offsetDecay.NextNumber(particleSystemState);
            builder.SplitRate = Math.Clamp(splitRate.NextNumber(particleSystemState), 0f, 0.25f);
            builder.RecursionSplitScale = Math.Clamp(recursionSplitScale.NextNumber(particleSystemState), 0f, 10f);
            builder.ScaleBranchDistance = scaleBranchDistance;
            builder.BranchDistanceScale = Math.Clamp(branchDistanceScale.NextNumber(particleSystemState), 1e-4f, 100f);
            builder.ScaleBranchOffset = scaleBranchOffset;
            builder.BranchOffsetScale = Math.Clamp(branchOffsetScale.NextNumber(particleSystemState), 0f, 100f);
            var textureScale = uvScale.NextNumber(particleSystemState);
            builder.BranchTwist = branchTwist.NextNumber(particleSystemState);
            builder.BranchBehavior = branchBehavior;
            var textureStart = uvOffset.NextNumber(particleSystemState);
            builder.TextureEnd = textureStart + textureScale;

            var (start, mid, end) = ParticlePath.CalculatePathValues(particleSystemState, pathParams, particleSystemState.Age);
            builder.End = end;

            // Every input is evaluated before the bolt draws, the pool size even when it is already known
            var startRadius = radiusStart.NextNumber(particleSystemState);
            var endRadius = radiusEnd.NextNumber(particleSystemState);
            var dedicated = (int)dedicatedPool.NextNumber(particleSystemState);

            builder.Build(start, textureStart, startRadius, endRadius);
            builder.FitToPath(start, mid, saveOffset);

            if (poolSize < 0)
            {
                poolSize = dedicated > 0 ? dedicated : builder.RowCount;
            }

            builder.PadTo(poolSize);

            snapshot ??= CreateSnapshot(simulation.ParticleCapacity);
            var count = Math.Min(builder.RowCount, simulation.ParticleCapacity);

            builder.CopyTo(count, positions, radii, connected, textureCoordinates);

            if (saveOffset)
            {
                builder.CopyPathOffsets(count, pathOffsets, pathParams);
            }

            snapshot.SetParticleCount((uint)count);
            simulation.SetControlPointSnapshot(snapshotControlPoint, snapshot);
        }

        private ParticleSnapshot CreateSnapshot(int capacity)
        {
            positions = new Vector3[capacity];
            radii = new float[capacity];
            connected = new float[capacity];
            textureCoordinates = new float[capacity];

            var columns = new Dictionary<(string Name, string Type), IEnumerable>
            {
                [(ParticleSnapshot.GetSnapshotAttributeName(ParticleField.Position)!, "float3")] = positions,
                [(ParticleSnapshot.GetSnapshotAttributeName(ParticleField.Radius)!, "float")] = radii,
                [(ParticleSnapshot.GetSnapshotAttributeName(ParticleField.AlphaAlternate)!, "float")] = connected,
                [(ParticleSnapshot.GetSnapshotAttributeName(ParticleField.ScratchFloat)!, "float")] = textureCoordinates,
            };

            if (saveOffset)
            {
                pathOffsets = new Vector3[capacity];
                columns[(ParticleSnapshot.GetSnapshotAttributeName(ParticleField.HitboxOffsetPosition)!, "float3")] = pathOffsets;
            }

            return ParticleSnapshot.Create(0, columns);
        }

        /// <summary>
        /// One row of the bolt. <see cref="Generation"/> is 1 on the main bolt and one more on each
        /// branch level, and -1 on separator rows.
        /// </summary>
        private readonly record struct BoltRow(Vector3 Position, float Radius, bool Connected, float TextureCoordinate, int Generation)
        {
            /// <summary>Position along the path, from 0 at the start to 1 at the end.</summary>
            public float PathParameter { get; init; }

            public static BoltRow Separator(Vector3 position, float textureCoordinate) => new(position, 0f, false, textureCoordinate, -1);
        }

        private sealed class BoltBuilder
        {
            // Squared distance of the path midpoint from the center of the straight line
            private const float MinimumBendSquared = 1e-6f;

            private readonly List<BoltRow> rows = [];

            public ParticleRandom Random { get; set; } = null!;
            public float Passes { get; set; }
            public float Offset { get; set; }
            public float OffsetDecay { get; set; }
            public float SplitRate { get; set; }
            public float RecursionSplitScale { get; set; }
            public bool ScaleBranchDistance { get; set; }
            public float BranchDistanceScale { get; set; }
            public bool ScaleBranchOffset { get; set; }
            public float BranchOffsetScale { get; set; }
            public float BranchTwist { get; set; }
            public ParticleLightningBranchBehavior BranchBehavior { get; set; }
            public float TextureEnd { get; set; }
            public Vector3 End { get; set; }

            public int RowCount => rows.Count;

            public void Build(Vector3 start, float textureStart, float startRadius, float endRadius)
            {
                rows.Clear();
                rows.Add(new BoltRow(start, startRadius, true, textureStart, 1));
                rows.Add(new BoltRow(End, endRadius, true, TextureEnd, 1));
                rows.Add(BoltRow.Separator(End, TextureEnd));
                rows.Add(BoltRow.Separator(End, TextureEnd));

                var offset = Offset;

                for (var pass = 0; pass < Passes; pass++)
                {
                    for (var i = 0; i + 1 < rows.Count; i++)
                    {
                        if (!rows[i].Connected || !rows[i + 1].Connected)
                        {
                            continue;
                        }

                        Subdivide(i, offset);
                        i++;
                    }

                    offset *= OffsetDecay;
                }
            }

            /// <summary>
            /// Inserts a midpoint after row <paramref name="index"/>, pushed off the span by a random
            /// point in a ball of half the jitter and by up to half the jitter along the span's cross
            /// product with the row's position, then rolls for a branch splitting off it.
            /// </summary>
            private void Subdivide(int index, float offset)
            {
                var from = rows[index];
                var to = rows[index + 1];
                var generation = from.Generation;

                var jitter = ScaleBranchDistance ? offset / (BranchDistanceScale * generation) : offset;

                var direction = MathUtils.SafeNormalize(to.Position - from.Position, Vector3.UnitZ);
                // The sideways axis is perpendicular to the span and to the row's world position.
                var sideways = MathUtils.SafeNormalize(Vector3.Cross(direction, from.Position));
                var wander = Random.NextInUnitBall(out _);
                var push = Random.NextBetween(-jitter, jitter) / generation;

                var midpoint = ((from.Position + to.Position) * 0.5f) + (wander * (jitter * 0.5f)) + (sideways * (push * 0.5f));

                rows.Insert(index + 1, new BoltRow(midpoint, (from.Radius + to.Radius) * 0.5f, true,
                    (from.TextureCoordinate + to.TextureCoordinate) * 0.5f, generation));

                var splitScale = RecursionSplitScale == 1f ? 1f : (1f - (generation / Passes)) * RecursionSplitScale;

                if (SplitRate * splitScale / generation > Random.Next())
                {
                    AddBranch(index, jitter);
                }
            }

            /// <summary>
            /// Appends a branch from the midpoint just inserted after row <paramref name="index"/>,
            /// framed by separator rows, ending at zero radius halfway from the midpoint's texture
            /// coordinate to the bolt's last one.
            /// </summary>
            private void AddBranch(int index, float jitter)
            {
                var origin = rows[index + 1];
                var generation = origin.Generation + 1;
                var offsetScale = ScaleBranchOffset ? generation * BranchOffsetScale : 1f;

                var wander = Random.NextInUnitBall(out _);
                // The mean of 0.75 times a quarter of the distance from the midpoint to the end
                // and 0.75 times the length of the first span of the bolt
                var quarterTowardEnd = origin.Position - (((origin.Position - End) * 0.75f) + End);
                var length = ((quarterTowardEnd.Length() * 0.75f) + (Vector3.Distance(rows[0].Position, rows[1].Position) * 0.75f)) * 0.5f;
                var direction = MathUtils.SafeNormalize(origin.Position - rows[index].Position);
                var push = Random.NextBetween(-jitter, jitter);

                var branchEnd = BranchBehavior == ParticleLightningBranchBehavior.PARTICLE_LIGHTNING_BRANCH_ENDPOINT_DIR
                    ? origin.Position + (Vector3.Lerp(MathUtils.SafeNormalize(End - origin.Position), direction, BranchTwist) * length) + (wander * (push * offsetScale))
                    : origin.Position + (direction * length) + (wander * (BranchTwist * push * offsetScale));

                var textureEnd = MathUtils.Lerp(origin.TextureCoordinate, TextureEnd, 0.5f);

                rows.Add(BoltRow.Separator(origin.Position, origin.TextureCoordinate));
                rows.Add(BoltRow.Separator(origin.Position, origin.TextureCoordinate));
                rows.Add(origin with { Generation = generation });
                rows.Add(new BoltRow(branchEnd, 0f, true, textureEnd, generation));
                rows.Add(BoltRow.Separator(branchEnd, textureEnd));
                rows.Add(BoltRow.Separator(branchEnd, textureEnd));
            }

            /// <summary>
            /// Moves the rows from the straight line onto a curved path, rotating their sideways offset
            /// from the line to the path tangent, and stores the path parameter of every row. A straight
            /// path leaves the rows alone unless <paramref name="needsPathParameter"/> is set.
            /// </summary>
            public void FitToPath(Vector3 start, Vector3 mid, bool needsPathParameter)
            {
                var line = End - start;
                var length = line.Length();

                if (length <= ParticleMath.MinimumLength)
                {
                    return;
                }

                var direction = line / length;
                var isCurved = Vector3.DistanceSquared(mid, start + (line * 0.5f)) > MinimumBendSquared;

                if (!isCurved && !needsPathParameter)
                {
                    return;
                }

                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var offset = row.Position - start;
                    var distance = Vector3.Dot(offset, direction);
                    var t = MathUtils.Saturate(distance / length);
                    var position = row.Position;

                    if (isCurved)
                    {
                        var tangent = MathUtils.SafeNormalize(Vector3.Lerp(mid, End, t) - Vector3.Lerp(start, mid, t), direction);
                        var rotation = TransformMath.FromRotationBetweenUnitVectors(direction, tangent);
                        var sideways = MathUtils.ProjectOntoPlane(offset, direction);
                        var overshoot = distance - (length * t);

                        position = ParticlePath.Evaluate(start, mid, End, t) + (tangent * overshoot) + TransformMath.RotateVector(rotation, sideways);
                    }

                    rows[i] = row with { Position = position, PathParameter = t };
                }
            }

            public void PadTo(int count)
            {
                while (rows.Count < count)
                {
                    // The engine leaves the path parameter of padding rows uninitialized
                    rows.Add(BoltRow.Separator(End, 0f) with { PathParameter = 1f });
                }
            }

            public void CopyPathOffsets(int count, Vector3[] pathOffsets, in ParticlePathParameters path)
            {
                for (var i = 0; i < count; i++)
                {
                    pathOffsets[i] = new Vector3(rows[i].PathParameter, path.StartControlPointNumber, path.EndControlPointNumber);
                }
            }

            public void CopyTo(int count, Vector3[] positions, float[] radii, float[] connected, float[] textureCoordinates)
            {
                for (var i = 0; i < count; i++)
                {
                    var row = rows[i];
                    positions[i] = row.Position;
                    radii[i] = row.Radius;
                    connected[i] = row.Connected ? 1f : 0f;
                    textureCoordinates[i] = row.TextureCoordinate;
                }
            }
        }
    }
}
