using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Main;

/// <summary>Camera and state that a new 3D view takes over from the view its file was opened from.</summary>
/// <param name="Position">Position of the camera in the space of the opened file.</param>
/// <param name="Angles">Pitch, yaw and roll of the camera in degrees.</param>
internal sealed record ViewerStart(Vector3 Position, Vector3 Angles)
{
    /// <summary>State of a model, or null to start with the defaults of the file.</summary>
    public ModelStart? Model { get; init; }

    /// <summary>Gets the camera in the space of an object, or null when the transform has no inverse.</summary>
    /// <param name="camera">Camera in the space of the world.</param>
    /// <param name="objectToWorld">Transform of the object, which can have a scale.</param>
    public static ViewerStart? FromCamera(Camera camera, Matrix4x4 objectToWorld)
    {
        if (!Matrix4x4.Invert(objectToWorld * camera.CameraViewMatrix, out var cameraToObject))
        {
            return null;
        }

        // A camera looks along its negative Z axis, and the scale of the object changes the length of the row
        var forward = Vector3.Normalize(-cameraToObject.GetRow(2).AsVector3());

        return new ViewerStart(cameraToObject.Translation, EntityTransformHelper.ForwardDirectionToEulerAngles(forward));
    }
}
