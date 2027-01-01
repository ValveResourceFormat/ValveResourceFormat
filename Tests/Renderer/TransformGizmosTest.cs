using System.Threading.Tasks;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;

namespace Tests.Renderer
{
    /// <summary>Tests that a dragged ring turns in one way until the release, without a jump.</summary>
    public class TransformGizmosTest
    {
        private static readonly Vector2 Size = new(1000, 1000);

        /// <summary>Offset in pixels from the middle of the gizmo to the right end of the ring around Z. No other handle is there.</summary>
        private static readonly Vector2 RightEnd = new(62f, 0f);

        private readonly TransformGizmos.Gizmo Gizmo = new("Ring", allowRotation: true) { Visible = true, HasValue = true };
        private readonly TransformGizmos Gizmos = new();

        public TransformGizmosTest() => Gizmos.Gizmos.Add(Gizmo);

        /// <summary>Creates a camera that looks at the gizmo.</summary>
        private static Camera LookFrom(Vector3 location)
        {
            var camera = new Camera();
            camera.SetViewportSize((int)Size.X, (int)Size.Y);
            camera.SetLocation(location);
            camera.LookAt(Vector3.Zero);
            camera.RecalculateMatrices();
            return camera;
        }

        /// <summary>Presses at a pixel, which has to be on a handle.</summary>
        private async Task Press(Camera camera, Vector2 mouse)
        {
            Gizmos.UpdateHover(camera, mouse);
            await Assert.That(Gizmos.BeginDrag(camera, mouse)).IsTrue();
        }

        /// <summary>Drags to a pixel, and returns the angle to the rotation before, in radians.</summary>
        private float DragTo(Camera camera, Vector2 mouse)
        {
            var before = Gizmo.Rotation;
            Gizmos.Drag(camera, mouse);
            var cosine = MathF.Abs(Quaternion.Dot(before, Gizmo.Rotation));
            return 2f * MathF.Acos(MathF.Min(cosine, 1f));
        }

        [Test]
        public async Task RingOnItsEdgeTurnsByTheMovementToTheSide()
        {
            // The ring around Z is a line across the middle, and its plane shows once the pointer is higher or lower
            var camera = LookFrom(new Vector3(-100f, 100f, 0f));
            var start = (Size / 2f) + RightEnd;
            await Press(camera, start);

            await Assert.That(DragTo(camera, start + new Vector2(50f, 0f))).IsEqualTo(0.5f).Within(0.01f);
            await Assert.That(DragTo(camera, start + new Vector2(50f, 400f))).IsEqualTo(0f).Within(0.01f);
        }

        [Test]
        public async Task FlatRingFollowsThePointerAndKeepsItsAngleBeyondItsPlane()
        {
            // From slightly above, the plane of the ring around Z ends at the horizon, in the upper half of the picture
            var camera = LookFrom(new Vector3(-100f, 100f, 20f));
            var start = (Size / 2f) + RightEnd;
            await Press(camera, start);

            // Just below the horizon, where the ring is almost on its edge
            await Assert.That(DragTo(camera, start - new Vector2(0f, 60f))).IsEqualTo(1.43f).Within(0.05f);

            // The sky is above the plane
            await Assert.That(DragTo(camera, start - new Vector2(200f, 490f))).IsEqualTo(0f).Within(0.001f);
        }
    }
}
