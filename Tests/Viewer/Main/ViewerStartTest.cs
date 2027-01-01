using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes;

namespace Tests.Viewer
{
    public class ViewerStartTest
    {
        private const float Tolerance = 1e-2f;

        private static Camera CreateCamera(Vector3 angles)
        {
            var camera = new Camera();
            camera.SetLocation(new Vector3(300f, -120f, 250f));
            camera.SetFromQAngle(angles);
            camera.RecalculateMatrices();

            return camera;
        }

        [Test]
        [Arguments(1f, 30f)]
        [Arguments(16f, 30f)]
        [Arguments(160f, 85f)]
        public async Task StartIsTheCameraInTheSpaceOfTheObject(float scale, float pitch)
        {
            var camera = CreateCamera(new Vector3(pitch, 70f, 0f));
            var objectToWorld = Matrix4x4.CreateScale(scale)
                * EntityTransformHelper.ToRigidTransformationMatrix(new Vector3(0f, 35f, 0f), new Vector3(64f, -32f, 96f));

            var start = ViewerStart.FromCamera(camera, objectToWorld)!;

            var position = Vector3.Transform(start.Position, objectToWorld);
            var direction = EntityTransformHelper.EulerAnglesToForwardDirection(start.Angles);
            var forward = Vector3.Normalize(Vector3.TransformNormal(direction, objectToWorld));

            await Assert.That(Vector3.Distance(position, camera.Location)).IsLessThan(Tolerance);
            await Assert.That(Vector3.Distance(forward, camera.Forward)).IsLessThan(Tolerance);
        }

        [Test]
        public async Task TransformWithoutAnInverseGivesNoStart()
        {
            var start = ViewerStart.FromCamera(CreateCamera(Vector3.Zero), Matrix4x4.CreateScale(0f));

            await Assert.That(start).IsNull();
        }
    }
}
