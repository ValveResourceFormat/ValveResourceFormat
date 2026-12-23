using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Particles.Utils
{
    /// <summary>
    /// The path definition shared by the path-based initializers and operators
    /// (<c>m_PathParams</c> in the schema): a control point pair with endpoint offsets, a midpoint
    /// bias, and a bulge that displaces the midpoint.
    /// </summary>
    /// <seealso href="https://s2v.app/SchemaExplorer/cs2/particles/CPathParameters">CPathParameters</seealso>
    readonly struct ParticlePathParameters
    {
        public readonly int StartControlPointNumber;
        public readonly int MidControlPointNumber = -1;
        public readonly int EndControlPointNumber;
        public readonly int BulgeControl;
        public readonly float Bulge;
        public readonly float MidPoint = 0.5f;
        public readonly Vector3 StartPointOffset = Vector3.Zero;
        public readonly Vector3 MidPointOffset = Vector3.Zero;
        public readonly Vector3 EndOffset = Vector3.Zero;

        /// <summary>Reads the path from the block at <paramref name="key"/>, keeping the defaults when it is absent.</summary>
        public ParticlePathParameters(ParticleDefinitionParser parse, string key = "m_PathParams", int defaultEndControlPoint = 0)
        {
            EndControlPointNumber = defaultEndControlPoint;

            var pathParams = parse.Data.GetSubCollection(key);
            if (pathParams == null)
            {
                return;
            }

            parse = parse.Nested(pathParams);

            StartControlPointNumber = parse.Int32("m_nStartControlPointNumber", StartControlPointNumber);
            MidControlPointNumber = parse.Int32("m_nMidControlPointNumber", MidControlPointNumber);
            EndControlPointNumber = parse.Int32("m_nEndControlPointNumber", EndControlPointNumber);
            BulgeControl = parse.Int32("m_nBulgeControl", BulgeControl);
            Bulge = parse.Float("m_flBulge", Bulge);
            MidPoint = parse.Float("m_flMidPoint", MidPoint);
            StartPointOffset = parse.Vector3("m_vStartPointOffset", StartPointOffset);
            MidPointOffset = parse.Vector3("m_vMidPointOffset", MidPointOffset);
            EndOffset = parse.Vector3("m_vEndOffset", EndOffset);
        }

        /// <summary>This path with a different control point pair, keeping every other parameter.</summary>
        public ParticlePathParameters WithControlPoints(int start, int end)
            => new(start, MidControlPointNumber, end, this);

        /// <summary>
        /// This path with the start and end control points clamped to the valid indices, and the mid
        /// control point to them or -1 for none.
        /// </summary>
        public ParticlePathParameters WithClampedControlPoints()
            => new(
                Math.Clamp(StartControlPointNumber, 0, ParticleSystemState.MaxControlPoint),
                Math.Clamp(MidControlPointNumber, -1, ParticleSystemState.MaxControlPoint),
                Math.Clamp(EndControlPointNumber, 0, ParticleSystemState.MaxControlPoint),
                this);

        private ParticlePathParameters(int start, int mid, int end, in ParticlePathParameters source)
        {
            StartControlPointNumber = start;
            MidControlPointNumber = mid;
            EndControlPointNumber = end;
            BulgeControl = source.BulgeControl;
            Bulge = source.Bulge;
            MidPoint = source.MidPoint;
            StartPointOffset = source.StartPointOffset;
            MidPointOffset = source.MidPointOffset;
            EndOffset = source.EndOffset;
        }
    }

    /// <summary>
    /// Evaluates path positions: three points (start, displaced midpoint, end) form a quadratic
    /// Bezier, so the curve bends toward the midpoint without passing through it.
    /// </summary>
    static class ParticlePath
    {
        /// <summary>
        /// A control point's position at a time within the last frame, interpolated across the
        /// recorded control point history.
        /// </summary>
        public static Vector3 GetControlPointAtTime(ParticleSystemState state, int controlPoint, float time)
            => state.GetControlPoint(controlPoint).GetPositionAtTime(time);

        /// <summary>
        /// Computes the Bezier control triple for a path at the given timestamp. Endpoint offsets
        /// apply before the midpoint is derived. With a bulge control point, the bulge displaces the
        /// midpoint along the forward direction of that control point, scaled by how perpendicular
        /// that direction is to the path. Without one, the displacement is drawn per world axis in
        /// <c>[-bulge, +bulge)</c> from the system's random seed alone, so it stays fixed for the
        /// lifetime of the system instance. A mid control point replaces the midpoint bias and bulge
        /// with a midpoint that makes the curve pass through that control point at half way. The
        /// midpoint offset applies last.
        /// </summary>
        public static (Vector3 Start, Vector3 Mid, Vector3 End) CalculatePathValues(
            ParticleSystemState state, in ParticlePathParameters path, float timeStamp)
        {
            var start = GetControlPointAtTime(state, path.StartControlPointNumber, timeStamp) + path.StartPointOffset;
            var end = GetControlPointAtTime(state, path.EndControlPointNumber, timeStamp) + path.EndOffset;

            if (path.MidControlPointNumber > -1)
            {
                var through = GetControlPointAtTime(state, path.MidControlPointNumber, timeStamp);
                return (start, (2f * through) - (0.5f * (start + end)) + path.MidPointOffset, end);
            }

            var mid = Vector3.Lerp(start, end, path.MidPoint);

            if (path.BulgeControl != 0)
            {
                var bulgeCp = path.BulgeControl == 2 ? path.EndControlPointNumber : path.StartControlPointNumber;
                var forward = state.GetControlPoint(bulgeCp).Orientation;
                var direction = end - start;
                var length = direction.Length();

                var perpendicularity = length > ParticleMath.MinimumLength
                    ? 1f - MathF.Abs(Vector3.Dot(direction / length, forward))
                    : 0f;

                var forwardLength = forward.Length();
                if (forwardLength > ParticleMath.MinimumLength)
                {
                    mid += forward * (length * path.Bulge * perpendicularity / forwardLength);
                }
            }
            else
            {
                mid += ParticleRandom.ForSampleBetweenPerComponent(state.Random.Seed, new Vector3(-path.Bulge), new Vector3(path.Bulge));
            }

            mid += path.MidPointOffset;

            return (start, mid, end);
        }

        /// <summary>The quadratic Bezier through the control triple at parameter <paramref name="t"/>.</summary>
        public static Vector3 Evaluate(Vector3 start, Vector3 mid, Vector3 end, float t)
            => Vector3.Lerp(Vector3.Lerp(start, mid, t), Vector3.Lerp(mid, end, t), t);
    }
}
