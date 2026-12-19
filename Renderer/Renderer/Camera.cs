using System.Globalization;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Perspective camera with view and projection matrix management.
    /// </summary>
    public class Camera
    {
        /// <summary>
        /// World-space position of the camera.
        /// </summary>
        public Vector3 Location { get; set; }

        /// <summary>
        /// Vertical rotation angle in radians, positive looking down, as in a Source QAngle.
        /// </summary>
        public float Pitch { get; set; }

        /// <summary>
        /// Horizontal rotation angle in radians.
        /// </summary>
        public float Yaw { get; set; }

        /// <summary>
        /// Clockwise rotation angle around the camera's forward axis in radians.
        /// </summary>
        public float Roll { get; set; }

        /// <summary>
        /// Unit vector pointing in the camera's look direction.
        /// </summary>
        public Vector3 Forward { get; private set; }

        /// <summary>
        /// Unit vector pointing to the camera's right.
        /// </summary>
        public Vector3 Right { get; private set; }

        /// <summary>
        /// Unit vector pointing upward from the camera's perspective.
        /// </summary>
        public Vector3 Up { get; private set; }

        /// <summary>
        /// Horizontal field of view in degrees.
        /// Converted to the vertical FOV actually used to build <see cref="ProjectionMatrix"/> by <see cref="GetFOV"/>.
        /// </summary>
        public float FieldOfView { get; set; }

        /// <summary>
        /// Perspective projection matrix (reverse-Z; the far plane is infinite unless <see cref="FarPlane"/> is set).
        /// </summary>
        public Matrix4x4 ProjectionMatrix { get; private set; }

        /// <summary>
        /// World-to-view transform matrix.
        /// </summary>
        public Matrix4x4 CameraViewMatrix { get; private set; }

        /// <summary>
        /// Combined world-to-clip transform matrix.
        /// </summary>
        public Matrix4x4 ViewProjectionMatrix { get; private set; }

        /// <summary>
        /// Turns a quad in the view plane to face the camera: the rotation half of
        /// <see cref="CameraViewMatrix"/>, inverted.
        /// </summary>
        public Matrix4x4 BillboardMatrix { get; private set; }

        /// <summary>
        /// Frustum derived from the current view-projection matrix, used for culling.
        /// </summary>
        public Frustum ViewFrustum { get; } = new Frustum();

        /// <summary>
        /// Current viewport dimensions in pixels.
        /// </summary>
        public Vector2 WindowSize { get; private set; }

        /// <summary>
        /// Viewport width divided by height.
        /// </summary>
        public float AspectRatio { get; private set; }

        /// <summary>Gets the world units a pixel covers at a view depth, the same at any depth when orthographic.</summary>
        /// <param name="depth">Distance from the camera along its forward direction.</param>
        public float GetWorldUnitsPerPixel(float depth)
        {
            var atUnitDepth = 2f / (ProjectionMatrix.M22 * WindowSize.Y);
            return ProjectionMatrix.M44 == 1f ? atUnitDepth : atUnitDepth * depth;
        }

        /// <summary>
        /// Initializes a new camera with a default position, 16:9 viewport, and the given field of view.
        /// </summary>
        /// <param name="fieldOfView">Initial field of view in degrees (horizontal at 4:3, see <see cref="FieldOfView"/>).</param>
        public Camera(float fieldOfView = 90f)
        {
            FieldOfView = fieldOfView;
            Location = Vector3.One;
            SetViewportSize(16, 9);
            LookAt(Vector3.Zero);
        }

        /// <summary>
        /// Recomputes the view and view-projection matrices (and updates the view frustum) from the current location and orientation. The projection matrix is not rebuilt here (see <see cref="CreateProjectionMatrix"/>).
        /// </summary>
        public void RecalculateMatrices()
        {
            var location = Location;

            RecalculateDirectionVectors();

            CameraViewMatrix = Matrix4x4.CreateLookAt(location, location + Forward, Up);
            UpdateViewProjection();
        }

        /// <summary>Sets the view and projection matrices, leaving <see cref="Location"/> and the orientation unchanged.</summary>
        public void SetViewProjection(Matrix4x4 view, Matrix4x4 projection)
        {
            CameraViewMatrix = view;
            ProjectionMatrix = projection;
            UpdateViewProjection();
        }

        private void UpdateViewProjection()
        {
            ViewProjectionMatrix = CameraViewMatrix * ProjectionMatrix;

            // The view is a rotation and a translation, so inverting its rotation is transposing it
            BillboardMatrix = new Matrix4x4(
                CameraViewMatrix.M11, CameraViewMatrix.M21, CameraViewMatrix.M31, 0f,
                CameraViewMatrix.M12, CameraViewMatrix.M22, CameraViewMatrix.M32, 0f,
                CameraViewMatrix.M13, CameraViewMatrix.M23, CameraViewMatrix.M33, 0f,
                0f, 0f, 0f, 1f);
            ViewFrustum.Update(ViewProjectionMatrix);
        }

        /// <summary>
        /// Recomputes <see cref="Forward"/>, <see cref="Up"/>, and <see cref="Right"/> vectors from the current pitch, yaw, and roll.
        /// </summary>
        public void RecalculateDirectionVectors()
        {
            (Forward, Up, Right) = GetDirectionVectors(Pitch, Yaw, Roll);
        }

        /// <summary>
        /// Computes the forward, up, and right vectors a camera with the given orientation would have.
        /// </summary>
        /// <param name="pitch">Pitch in radians.</param>
        /// <param name="yaw">Yaw in radians.</param>
        /// <param name="roll">Roll in radians.</param>
        public static (Vector3 Forward, Vector3 Up, Vector3 Right) GetDirectionVectors(float pitch, float yaw, float roll)
        {
            var (yawSin, yawCos) = MathF.SinCos(yaw);
            var (pitchSin, pitchCos) = MathF.SinCos(pitch);

            var forward = new Vector3(yawCos * pitchCos, yawSin * pitchCos, -pitchSin);
            var up = new Vector3(yawCos * pitchSin, yawSin * pitchSin, pitchCos);

            // Cross(Forward, Up) is yaw shifted a quarter turn with no pitch term, so right is defined
            // even when looking straight down.
            var right = new Vector3(yawSin, -yawCos, 0);

            if (roll != 0f)
            {
                // Up and Right are both perpendicular to Forward, so rolling is a 2D rotation of that pair
                var (rollSin, rollCos) = MathF.SinCos(roll);
                var rolledUp = (up * rollCos) + (right * rollSin);

                right = (right * rollCos) - (up * rollSin);
                up = rolledUp;
            }

            return (forward, up, right);
        }

        /// <summary>
        /// Gets the direction from the camera through a point of its viewport.
        /// </summary>
        /// <param name="screenPoint">The point, in pixels from the top left of the viewport.</param>
        public Vector3 ScreenPointToDirection(Vector2 screenPoint)
        {
            var ndcX = (2f * screenPoint.X / WindowSize.X) - 1f;
            var ndcY = 1f - (2f * screenPoint.Y / WindowSize.Y);

            return Vector3.Normalize(Forward
                + (Right * (ndcX / ProjectionMatrix.M11))
                + (Up * (ndcY / ProjectionMatrix.M22)));
        }

        /// <summary>
        /// Gets the viewport position of a point in the world.
        /// </summary>
        /// <param name="position">The point.</param>
        /// <returns>The point in pixels from the top left of the viewport, or <see langword="null"/> when it is behind the camera.</returns>
        public Vector2? WorldToScreenPoint(Vector3 position)
        {
            var clip = Vector4.Transform(new Vector4(position, 1f), ViewProjectionMatrix);

            if (clip.W <= 0f)
            {
                return null;
            }

            var ndc = clip.AsVector2() / clip.W;
            return new Vector2((ndc.X + 1f) * 0.5f * WindowSize.X, (1f - ndc.Y) * 0.5f * WindowSize.Y);
        }

        /// <summary>
        /// Writes camera matrices and direction vectors into the provided view constants object.
        /// </summary>
        /// <param name="viewConstants">View constants object to populate.</param>
        public void SetViewConstants(Buffers.ViewConstants viewConstants)
        {
            viewConstants.WorldToProjection = ViewProjectionMatrix;
            viewConstants.WorldToView = CameraViewMatrix;
            viewConstants.ViewToProjection = ProjectionMatrix;
            viewConstants.CameraPosition = Location;

            if (!Matrix4x4.Invert(ProjectionMatrix, out viewConstants.ProjectionToWorld))
            {
                throw new InvalidOperationException("Matrix invert failed");
            }

            viewConstants.InvProjRow3 = new Vector4(
                viewConstants.ProjectionToWorld.M14,
                viewConstants.ProjectionToWorld.M24,
                viewConstants.ProjectionToWorld.M34,
                viewConstants.ProjectionToWorld.M44
            );

            viewConstants.CameraDirWs = Forward;
            viewConstants.CameraUpDirWs = Up;

            // todo: these change per scene, move to the other buffer
            viewConstants.ViewportMinZ = Renderer.DepthRange.Scene.Near;
            viewConstants.ViewportMaxZ = Renderer.DepthRange.Scene.Far;
        }

        /// <summary>
        /// Updates the viewport dimensions and rebuilds the projection matrix.
        /// </summary>
        public void SetViewportSize(int viewportWidth, int viewportHeight)
        {
            AspectRatio = viewportWidth / (float)viewportHeight;
            WindowSize = new Vector2(viewportWidth, viewportHeight);

            CreateProjectionMatrix();
        }

        /// <summary>
        /// Distance from the eye to the near plane. Also where the light cull pass clips light volumes and
        /// where its depth slices start. Call <see cref="CreateProjectionMatrix"/> after changing it.
        /// </summary>
        public float NearPlane { get; set; } = 1.0f;

        /// <summary>
        /// Distance from the eye to the far plane, or <see cref="float.PositiveInfinity"/> for none, the
        /// default. Call <see cref="CreateProjectionMatrix"/> after changing it.
        /// </summary>
        public float FarPlane { get; set; } = float.PositiveInfinity;

        /// <summary>
        /// Rebuilds <see cref="ProjectionMatrix"/> from the current field of view and aspect ratio.
        /// </summary>
        public void CreateProjectionMatrix()
        {
            ProjectionMatrix = CreatePerspectiveFieldOfView_ReverseZ(GetFOV(), AspectRatio, NearPlane, FarPlane);
        }

        /// <summary>
        /// Replaces <see cref="ProjectionMatrix"/> with a reverse-Z orthographic projection centred on the
        /// view axis, until the next <see cref="CreateProjectionMatrix"/>. Call <see cref="RecalculateMatrices"/>
        /// after it.
        /// </summary>
        /// <param name="width">The width of the view volume.</param>
        /// <param name="height">The height of the view volume.</param>
        /// <param name="nearPlane">Distance along the view direction to the near plane, which may be behind the eye.</param>
        /// <param name="farPlane">Distance along the view direction to the far plane.</param>
        public void SetOrthographicProjection(float width, float height, float nearPlane, float farPlane)
        {
            var range = farPlane - nearPlane;

            // A point d along the view direction sits at view z -d and lands at ndc z (far - d) / range,
            // so the near plane maps to 1 and the far plane to 0
            ProjectionMatrix = new Matrix4x4
            {
                M11 = 2f / width,
                M22 = 2f / height,
                M33 = 1f / range,
                M43 = farPlane / range,
                M44 = 1f,
            };
        }

        /// <summary>
        /// Maps a pixel of this camera's view to the one the same world ray lands on in
        /// <paramref name="target"/>'s view, as an xy scale and a zw bias in pixels. This is what lets a
        /// pass drawn at a different field of view find its light cull tile from gl_FragCoord alone.
        /// </summary>
        /// <remarks>
        /// Exact while the two cameras differ only in projection, which is what the viewmodel is. Both
        /// turn a view ray into ndc as <c>ndc = scale * (x / -z)</c>, so
        /// eliminating the ray leaves an affine map with no dependence on distance along it.
        /// </remarks>
        /// <param name="target">The camera whose screen the result maps into.</param>
        /// <param name="viewportSize">Pixel dimensions both cameras draw into.</param>
        public Vector4 GetPixelRemapTo(Camera target, Vector2 viewportSize)
        {
            var scale = new Vector2(
                ProjectionMatrix.M11 != 0f ? target.ProjectionMatrix.M11 / ProjectionMatrix.M11 : 1f,
                ProjectionMatrix.M22 != 0f ? target.ProjectionMatrix.M22 / ProjectionMatrix.M22 : 1f);

            var bias = viewportSize * 0.5f * (Vector2.One - scale);

            return new Vector4(scale.X, scale.Y, bias.X, bias.Y);
        }

        /// <inheritdoc cref="Matrix4x4.CreatePerspectiveFieldOfView"/>
        /// <remarks>
        /// Reverse-Z: the near plane maps to ndc z 1 and the far plane to 0. An infinite far plane is the
        /// limit of the finite case, but the finite expressions evaluate to NaN there, so it branches.
        /// </remarks>
        private static Matrix4x4 CreatePerspectiveFieldOfView_ReverseZ(float fieldOfView, float aspectRatio, float nearPlaneDistance, float farPlaneDistance)
        {
            var height = 1.0f / MathF.Tan(fieldOfView * 0.5f);
            var width = height / aspectRatio;

            var m33 = 0.0f;
            var m43 = nearPlaneDistance;

            if (float.IsFinite(farPlaneDistance))
            {
                var range = farPlaneDistance - nearPlaneDistance;

                m33 = nearPlaneDistance / range;
                m43 = nearPlaneDistance * farPlaneDistance / range;
            }

            return new Matrix4x4
            {
                M11 = width,
                M22 = height,
                M33 = m33,
                M34 = -1.0f,
                M43 = m43
            };
        }

        /// <summary>
        /// Copies all transform state from another camera into this one.
        /// </summary>
        /// <param name="fromOther">The camera to copy from.</param>
        public void CopyFrom(Camera fromOther)
        {
            AspectRatio = fromOther.AspectRatio;
            WindowSize = fromOther.WindowSize;
            NearPlane = fromOther.NearPlane;
            FarPlane = fromOther.FarPlane;
            Location = fromOther.Location;
            Pitch = fromOther.Pitch;
            Yaw = fromOther.Yaw;
            Roll = fromOther.Roll;
            ProjectionMatrix = fromOther.ProjectionMatrix;
            CameraViewMatrix = fromOther.CameraViewMatrix;
            ViewProjectionMatrix = fromOther.ViewProjectionMatrix;
            ViewFrustum.Update(ViewProjectionMatrix);
        }

        /// <summary>Sets <see cref="Location"/> without recalculating matrices.</summary>
        public void SetLocation(Vector3 location)
        {
            Location = location;
        }

        /// <summary>Sets <see cref="Location"/>, <see cref="Pitch"/>, and <see cref="Yaw"/> without recalculating matrices.</summary>
        public void SetLocationPitchYaw(Vector3 location, float pitch, float yaw)
        {
            Location = location;
            Pitch = pitch;
            Yaw = yaw;
        }

        /// <summary>
        /// Adopts the orientation of a Source QAngle, as read from an entity's "angles" keyvalue.
        /// </summary>
        /// <remarks>
        /// Only the degrees to radians conversion, keeping the QAngle's order and signs. All three are
        /// adopted, so angles that carry no roll clear whatever roll was there rather than leaving it to
        /// show through. Not clamped, so an entity may point the camera anywhere.
        /// </remarks>
        /// <param name="anglesDegrees">The QAngle, as (pitch, yaw, roll) in degrees.</param>
        public void SetFromQAngle(Vector3 anglesDegrees)
        {
            Pitch = float.DegreesToRadians(anglesDegrees.X);
            Yaw = float.DegreesToRadians(anglesDegrees.Y);
            Roll = float.DegreesToRadians(anglesDegrees.Z);
        }

        /// <summary>
        /// The camera's orientation as a Source QAngle, the inverse of <see cref="SetFromQAngle"/>.
        /// </summary>
        /// <returns>The QAngle, as (pitch, yaw, roll) in degrees.</returns>
        public Vector3 GetQAngle()
            => new(float.RadiansToDegrees(Pitch), float.RadiansToDegrees(Yaw), float.RadiansToDegrees(Roll));

        /// <summary>
        /// The camera's position and orientation as a "setpos; setang" console command.
        /// </summary>
        public string GetSetPosCommand()
        {
            var angles = GetQAngle();

            return string.Create(CultureInfo.InvariantCulture, $"setpos {Location.X:F6} {Location.Y:F6} {Location.Z:F6}; setang {angles.X:F6} {angles.Y:F6} {angles.Z:F6}");
        }

        /// <summary>
        /// Reads a "setpos" or "setpos_exact" console command, with an optional "setang" or "setang_exact", from anywhere in the text.
        /// </summary>
        /// <param name="text">The text to search.</param>
        /// <param name="location">The position, in world units.</param>
        /// <param name="anglesDegrees">The QAngle as (pitch, yaw, roll) in degrees, with zero roll. Zero when the text has no setang.</param>
        /// <returns>Whether a setpos was found.</returns>
        public static bool TryParseSetPosCommand(ReadOnlySpan<char> text, out Vector3 location, out Vector3 anglesDegrees)
        {
            anglesDegrees = Vector3.Zero;

            if (!ValueParsing.TryParseVector3(GetCommandArguments(text, "setpos"), out location))
            {
                return false;
            }

            Span<float> pitchYaw = stackalloc float[2];

            if (ValueParsing.ParseFloatArray(GetCommandArguments(text, "setang"), pitchYaw) == pitchYaw.Length)
            {
                anglesDegrees = new Vector3(pitchYaw[0], pitchYaw[1], 0f);
            }

            return true;
        }

        // Text after the command name and optional "_exact" suffix
        private static ReadOnlySpan<char> GetCommandArguments(ReadOnlySpan<char> text, string command)
        {
            var start = text.IndexOf(command, StringComparison.Ordinal);

            if (start < 0)
            {
                return [];
            }

            var arguments = text[(start + command.Length)..];

            if (arguments.StartsWith("_exact", StringComparison.Ordinal))
            {
                arguments = arguments["_exact".Length..];
            }

            return arguments;
        }

        /// <summary>
        /// Orients the camera to face the given world-space target.
        /// </summary>
        public void LookAt(Vector3 target)
        {
            // Normalized because the helper decides "straight up or down" on absolute length, which is
            // right for a world direction but would make a target a thousandth of a unit away read as one
            var direction = target - Location;

            // A direction carries no roll, so adopting these angles levels the camera too
            SetFromQAngle(EntityTransformHelper.ForwardDirectionToEulerAngles(MathUtils.SafeNormalize(direction)));

            ClampRotation();
        }

        /// <summary>
        /// Positions the camera so the specified bounding box fills the view.
        /// </summary>
        /// <param name="objectPosition">Center of the object to frame.</param>
        /// <param name="width">Width of the object's bounding box.</param>
        /// <param name="height">Height of the object's bounding box.</param>
        /// <param name="depth">Depth of the object's bounding box.</param>
        public void FrameObject(Vector3 objectPosition, float width, float height, float depth)
        {
            if (width == 0 && height == 0 && depth == 0)
            {
                return;
            }

            // Previous operation might have corrupted our angles
            if (float.IsNaN(Yaw) || float.IsNaN(Pitch))
            {
                Yaw = 0;
                Pitch = 0;
            }

            RecalculateDirectionVectors();

            Location = objectPosition - Forward * GetFramingDistance(new Vector3(width, height, depth), Right, Up);

            LookAt(objectPosition);
        }

        /// <summary>
        /// Distance from the center of a box to the camera at which the whole box fits on screen.
        /// </summary>
        /// <param name="size">The box's dimensions.</param>
        /// <param name="right">The camera's right vector at the angle it frames the box from.</param>
        /// <param name="up">The camera's up vector at that angle.</param>
        public float GetFramingDistance(Vector3 size, Vector3 right, Vector3 up)
        {
            var tanVertical = MathF.Tan(GetFOV() * 0.5f);
            var tanHorizontal = tanVertical * AspectRatio;

            var forward = Vector3.Cross(up, right);
            var half = size * 0.5f;

            var distance = 0f;
            var nearestCorner = 0f;

            for (var i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) != 0 ? half.X : -half.X,
                    (i & 2) != 0 ? half.Y : -half.Y,
                    (i & 4) != 0 ? half.Z : -half.Z
                );

                // The frustum widens with depth, so a corner in front of the center has less of it to fit into
                var depth = Vector3.Dot(corner, forward);

                distance = MathF.Max(distance, MathF.Abs(Vector3.Dot(corner, right)) / tanHorizontal - depth);
                distance = MathF.Max(distance, MathF.Abs(Vector3.Dot(corner, up)) / tanVertical - depth);

                nearestCorner = MathF.Min(nearestCorner, depth);
            }

            // Standing inside the bounds fits nothing, however little of the view they take up
            return MathF.Max(distance, NearPlane - nearestCorner);
        }

        /// <inheritdoc cref="GetFramingDistance(Vector3, Vector3, Vector3)" path="/summary"/>
        /// <param name="size">The box's dimensions.</param>
        /// <param name="forward">Unit direction the camera looks along, in place of its own.</param>
        public float GetFramingDistance(Vector3 size, Vector3 forward)
        {
            // A camera that frames something is level, so its right is horizontal
            var right = MathUtils.SafeNormalize(Vector3.Cross(forward, Vector3.UnitZ), Vector3.UnitX);

            return GetFramingDistance(size, right, Vector3.Cross(right, forward));
        }

        /// <summary>
        /// Positions the camera at the given yaw/pitch angle so the bounding box fills the view.
        /// </summary>
        /// <param name="objectPosition">Center of the object to frame.</param>
        /// <param name="width">Width of the object's bounding box.</param>
        /// <param name="height">Height of the object's bounding box.</param>
        /// <param name="depth">Depth of the object's bounding box.</param>
        /// <param name="yaw">Horizontal angle in radians.</param>
        /// <param name="pitch">Vertical angle in radians, positive looking down.</param>
        public void FrameObjectFromAngle(Vector3 objectPosition, float width, float height, float depth,
            float yaw, float pitch)
        {
            Yaw = yaw;
            Pitch = pitch;
            ClampRotation();
            RecalculateDirectionVectors();

            FrameObject(objectPosition, width, height, depth);
        }

        /// <summary>
        /// Sets the camera position and orientation from a transform matrix.
        /// </summary>
        /// <param name="matrix">Transform matrix whose translation and first row determine position and direction.</param>
        public void SetFromTransformMatrix(Matrix4x4 matrix)
        {
            Location = matrix.Translation;

            // Forward is the matrix's first row. The helper is scale invariant, so the entity's "scales"
            // baked into the matrix does not matter. A row that is entirely zero has no direction.
            var dir = matrix.GetRow(0).AsVector3();

            if (dir == Vector3.Zero)
            {
                return;
            }

            SetFromQAngle(EntityTransformHelper.ForwardDirectionToEulerAngles(dir));
        }

        /// <summary>
        /// Clamps <see cref="Pitch"/> to prevent the camera from flipping upside-down.
        /// </summary>
        public void ClampRotation()
        {
            // Straight down is reachable because the direction vectors have no singularity there.
            // The limit is straight up or down, past which the camera would flip over.
            Pitch = Math.Clamp(Pitch, -MathF.PI / 2f, MathF.PI / 2f);

            // Mouse look accumulates yaw without bound, and sin and cos lose accuracy at a few million
            // radians, so keep it to one turn
            Yaw = MathF.IEEERemainder(Yaw, MathF.Tau);
        }

        /// <summary>
        /// Returns the vertical FOV in radians used to build <see cref="ProjectionMatrix"/>, converted from
        /// <see cref="FieldOfView"/> via <see cref="Calculate4By3Fov"/>.
        /// </summary>
        public float GetFOV()
        {
            return Calculate4By3Fov(FieldOfView);
        }

        /// <summary>
        /// Converts a horizontal field of view at a 4:3 aspect ratio to the equivalent vertical field of view in radians.
        /// The result is used directly as the vertical FOV in <see cref="CreatePerspectiveFieldOfView_ReverseZ"/> regardless
        /// of the actual aspect ratio, so a wider screen sees more to the sides rather than less above and
        /// below (Hor+ scaling).
        /// </summary>
        /// <param name="horizontalDegreesAt4By3">Horizontal field of view in degrees at a 4:3 aspect ratio.</param>
        public static float Calculate4By3Fov(float horizontalDegreesAt4By3)
        {
            return 2f * MathF.Atan(MathF.Tan(float.DegreesToRadians(horizontalDegreesAt4By3) * 0.5f) / (4f / 3f));
        }
    }
}
