using System.Runtime.InteropServices;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Spatial set for scene nodes. Flat rather than hierarchical: relocating a node is six float
    /// stores and culling is a linear pass over bounds laid out for SIMD.
    /// </summary>
    public class SpatialNodeSet
    {
        private SceneNode[] nodes = [];

        // Node IDs at insertion, which the scene assigns before building its sets
        private uint[] ids = [];
        private float[] centerX = [];
        private float[] centerY = [];
        private float[] centerZ = [];
        private float[] extentX = [];
        private float[] extentY = [];
        private float[] extentZ = [];

        // Vis clusters of each node as a range of visClusters, empty for a node the PVS never culls
        private int[] visClusterStart = [];
        private int[] visClusterCount = [];
        private readonly List<ushort> visClusters = [];

        private readonly List<int> queryIndices = [];

        /// <summary>Gets the number of nodes in the set.</summary>
        public int Count { get; private set; }

        /// <summary>Gets or sets whether the set needs rebuilding from the scene's node list.</summary>
        public bool Dirty { get; set; } = true;

        /// <summary>Removes every node from the set.</summary>
        public void Clear()
        {
            for (var i = 0; i < Count; i++)
            {
                nodes[i].SpatialSetIndex = -1;
                nodes[i] = null!;
            }

            Count = 0;
            visClusters.Clear();
        }

        /// <summary>Adds a node to the set and records its current bounds.</summary>
        /// <param name="node">The node to add.</param>
        /// <param name="nodeVisClusters">The vis clusters the node touches, for a <see cref="Query(Frustum, List{int}, ReadOnlySpan{byte})"/> with a PVS. Empty for a node the PVS never culls.</param>
        public void Insert(SceneNode node, ReadOnlySpan<ushort> nodeVisClusters = default)
        {
            ArgumentNullException.ThrowIfNull(node);

            EnsureCapacity(Count + 1);

            nodes[Count] = node;
            ids[Count] = node.Id;
            node.SpatialSetIndex = Count;
            WriteBounds(Count, node.BoundingBox);

            visClusterStart[Count] = visClusters.Count;
            visClusterCount[Count] = nodeVisClusters.Length;
            visClusters.AddRange(nodeVisClusters);

            Count++;
        }

        /// <summary>
        /// Refreshes a node's stored bounds. Nodes that are not in the set, because their layer is off
        /// or the set has been rebuilt since, are ignored.
        /// </summary>
        public void Update(SceneNode node)
        {
            ArgumentNullException.ThrowIfNull(node);

            var index = node.SpatialSetIndex;

            if ((uint)index >= (uint)Count || !ReferenceEquals(nodes[index], node))
            {
                return;
            }

            WriteBounds(index, node.BoundingBox);
        }

        private void WriteBounds(int index, in AABB bounds)
        {
            var center = bounds.Center;
            var extent = bounds.Size * 0.5f;

            centerX[index] = center.X;
            centerY[index] = center.Y;
            centerZ[index] = center.Z;
            extentX[index] = extent.X;
            extentY[index] = extent.Y;
            extentZ[index] = extent.Z;
        }

        private void EnsureCapacity(int required)
        {
            if (required <= nodes.Length)
            {
                return;
            }

            // Rounded up to a whole vector so the SIMD pass never reads past the end of a live lane
            var capacity = Math.Max(required, nodes.Length == 0 ? 64 : nodes.Length * 2);
            capacity = MathUtils.AlignUp(capacity, Vector<float>.Count);

            Array.Resize(ref nodes, capacity);
            Array.Resize(ref ids, capacity);
            Array.Resize(ref centerX, capacity);
            Array.Resize(ref centerY, capacity);
            Array.Resize(ref centerZ, capacity);
            Array.Resize(ref extentX, capacity);
            Array.Resize(ref extentY, capacity);
            Array.Resize(ref extentZ, capacity);
            Array.Resize(ref visClusterStart, capacity);
            Array.Resize(ref visClusterCount, capacity);
        }

        /// <summary>Appends every node whose bounds intersect the frustum and that the PVS does not hide.</summary>
        /// <param name="frustum">The frustum to test against.</param>
        /// <param name="results">The list to append the nodes to.</param>
        /// <param name="pvs">The visibility row to test the vis clusters given to <see cref="Insert"/> against, empty to skip the test.</param>
        /// <returns>How many nodes in the frustum the PVS hid.</returns>
        public int Query(Frustum frustum, List<SceneNode> results, ReadOnlySpan<byte> pvs = default)
        {
            ArgumentNullException.ThrowIfNull(results);

            queryIndices.Clear();
            var pvsCulled = Query(frustum, queryIndices, pvs);

            foreach (var index in queryIndices)
            {
                results.Add(nodes[index]);
            }

            return pvsCulled;
        }

        /// <summary>
        /// Appends the index of every node whose bounds intersect the frustum and that the PVS does not hide,
        /// testing a vector of nodes at a time.
        /// </summary>
        /// <param name="frustum">The frustum to test against.</param>
        /// <param name="results">The list to append the indices to, for <see cref="GetNode"/>, <see cref="GetNodeId"/> and <see cref="GetBounds(int)"/>.</param>
        /// <param name="pvs">The visibility row to test the vis clusters given to <see cref="Insert"/> against, empty to skip the test.</param>
        /// <returns>How many nodes in the frustum the PVS hid.</returns>
        public int Query(Frustum frustum, List<int> results, ReadOnlySpan<byte> pvs = default)
        {
            ArgumentNullException.ThrowIfNull(results);

            var pvsCulled = 0;

            var planes = frustum.Planes;
            var width = Vector<float>.Count;
            var i = 0;

            for (; i <= Count - width; i += width)
            {
                var cx = new Vector<float>(centerX, i);
                var cy = new Vector<float>(centerY, i);
                var cz = new Vector<float>(centerZ, i);
                var ex = new Vector<float>(extentX, i);
                var ey = new Vector<float>(extentY, i);
                var ez = new Vector<float>(extentZ, i);

                // Accumulated as "behind a plane" rather than "in front of every plane". The two are not
                // complements when the distance is NaN, which an infinite extent produces (0 * infinity,
                // for any plane with a zero normal component), and a NaN must leave the node visible to
                // match Frustum.Intersects, which only rejects on a strict less-than.
                var outside = Vector<int>.Zero;

                foreach (ref readonly var plane in planes.AsSpan())
                {
                    var normal = plane.Normal;
                    var absNormal = Vector3.Abs(normal);

                    // Signed distance from the box center to the plane
                    var distance = (new Vector<float>(normal.X) * cx)
                        + (new Vector<float>(normal.Y) * cy)
                        + (new Vector<float>(normal.Z) * cz)
                        + new Vector<float>(plane.D);

                    // How far the box reaches toward the plane from its center
                    var radius = (new Vector<float>(absNormal.X) * ex)
                        + (new Vector<float>(absNormal.Y) * ey)
                        + (new Vector<float>(absNormal.Z) * ez);

                    outside |= Vector.LessThan(distance + radius, Vector<float>.Zero);
                }

                if (Vector.AllWhereAllBitsSet(outside))
                {
                    continue;
                }

                for (var lane = 0; lane < width; lane++)
                {
                    if (outside[lane] == 0)
                    {
                        AddIfInPvs(i + lane, pvs, results, ref pvsCulled);
                    }
                }
            }

            for (; i < Count; i++)
            {
                if (frustum.Intersects(GetBounds(i)))
                {
                    AddIfInPvs(i, pvs, results, ref pvsCulled);
                }
            }

            return pvsCulled;
        }

        private void AddIfInPvs(int index, ReadOnlySpan<byte> pvs, List<int> results, ref int pvsCulled)
        {
            var clusters = CollectionsMarshal.AsSpan(visClusters).Slice(visClusterStart[index], visClusterCount[index]);

            if (Scene.IsInPvs(clusters, pvs))
            {
                results.Add(index);
            }
            else
            {
                pvsCulled++;
            }
        }

        /// <summary>
        /// Returns the node with the lowest index whose bounds contain the point, or <see langword="null"/>
        /// when none do. Insert in priority order and that is the highest priority hit.
        /// </summary>
        /// <param name="point">The point to test against every node's bounds.</param>
        public SceneNode? FindContaining(Vector3 point)
        {
            var width = Vector<float>.Count;
            var px = new Vector<float>(point.X);
            var py = new Vector<float>(point.Y);
            var pz = new Vector<float>(point.Z);
            var i = 0;

            for (; i <= Count - width; i += width)
            {
                // A box holds the point when it is inside the extent on every axis
                var inside = Vector.LessThanOrEqual(Vector.Abs(new Vector<float>(centerX, i) - px), new Vector<float>(extentX, i))
                    & Vector.LessThanOrEqual(Vector.Abs(new Vector<float>(centerY, i) - py), new Vector<float>(extentY, i))
                    & Vector.LessThanOrEqual(Vector.Abs(new Vector<float>(centerZ, i) - pz), new Vector<float>(extentZ, i));

                if (Vector.NoneWhereAllBitsSet(inside))
                {
                    continue;
                }

                for (var lane = 0; lane < width; lane++)
                {
                    if (inside[lane] != 0)
                    {
                        return nodes[i + lane];
                    }
                }
            }

            for (; i < Count; i++)
            {
                if (GetBounds(i).Contains(point))
                {
                    return nodes[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Appends every node whose bounds intersect the given box.
        /// </summary>
        public void Query(in AABB bounds, List<SceneNode> results)
        {
            ArgumentNullException.ThrowIfNull(results);

            for (var i = 0; i < Count; i++)
            {
                if (bounds.Intersects(GetBounds(i)))
                {
                    results.Add(nodes[i]);
                }
            }
        }

        /// <summary>Returns the bounds covering every node in the set, or an empty box when it has none.</summary>
        public AABB GetBounds()
        {
            if (Count == 0)
            {
                return new AABB();
            }

            var bounds = GetBounds(0);

            for (var i = 1; i < Count; i++)
            {
                bounds = bounds.Union(GetBounds(i));
            }

            return bounds;
        }

        /// <summary>Gets the node at an index of the set.</summary>
        public SceneNode GetNode(int index) => nodes[index];

        /// <summary>Gets the ID of the node at an index of the set, without reading the node.</summary>
        public uint GetNodeId(int index) => ids[index];

        /// <summary>Gets the bounds stored for the node at an index of the set, without reading the node.</summary>
        public AABB GetBounds(int index)
        {
            var center = new Vector3(centerX[index], centerY[index], centerZ[index]);
            var extent = new Vector3(extentX[index], extentY[index], extentZ[index]);

            return new AABB(center - extent, center + extent);
        }
    }
}
