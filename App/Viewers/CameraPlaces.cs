using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Reads the place of the camera, and moves it to saved places and cameras of the map.
/// All methods apart from <see cref="List"/> are for the UI thread.
/// </summary>
internal sealed class CameraPlaces
{
    /// <summary>Number of values of a camera in <see cref="AppConfig.SavedCameras"/>.</summary>
    private const int SavedValueCount = 5;

    private readonly ViewerValues Values;
    private readonly ThreadQueue ViewerQueue;
    private readonly ViewerInput ViewerInput;
    private readonly UserInput Input;
    private readonly Renderer.Renderer Renderer;

    /// <summary>Cameras on the viewer thread, published as <see cref="MapCameras"/>.</summary>
    private MapCameraList ListedCameras = new([], []);

    /// <summary>Cameras of the map, listed again when it plays or stops.</summary>
    public ViewerValue<MapCameraList> MapCameras { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="viewerQueue">Queue of the viewer, which reads the camera.</param>
    /// <param name="viewerInput">Input of the view, which ends walking.</param>
    /// <param name="input">Movement of the camera.</param>
    /// <param name="renderer">Renderer with the camera of the last frame.</param>
    public CameraPlaces(ViewerValues values, ThreadQueue viewerQueue, ViewerInput viewerInput, UserInput input, Renderer.Renderer renderer)
    {
        Values = values;
        ViewerQueue = viewerQueue;
        ViewerInput = viewerInput;
        Input = input;
        Renderer = renderer;
        MapCameras = values.Add(() => ListedCameras);
    }

    /// <summary>Lists the cameras of the map. Call after each spawn of the entities, on the viewer thread.</summary>
    public void List(IReadOnlyList<string> names, IReadOnlyList<Matrix4x4> transforms) => ListedCameras = new MapCameraList(names, transforms);

    /// <summary>Gets the place of the last frame as a value for <see cref="AppConfig.SavedCameras"/>.</summary>
    public Task<float[]> GetSavedValues() => ViewerQueue.Run<float[]>(() =>
    {
        var camera = Renderer.Camera;

        // The file has the pitch positive upwards
        return [camera.Location.X, camera.Location.Y, camera.Location.Z, -camera.Pitch, camera.Yaw];
    });

    /// <summary>Gets the place of the last frame as a command for the console of the game.</summary>
    public Task<string> GetSetPosCommand() => ViewerQueue.Run(Renderer.Camera.GetSetPosCommand);

    /// <summary>Glides to a saved camera, and ends walking. Does nothing for another number of values, which only a file edited by hand has.</summary>
    /// <param name="values">Value of <see cref="AppConfig.SavedCameras"/>.</param>
    public void Restore(IReadOnlyList<float> values)
    {
        if (values.Count != SavedValueCount)
        {
            return;
        }

        var location = new Vector3(values[0], values[1], values[2]);
        GlideTo(() => Input.Camera.SetLocationPitchYaw(location, -values[3], values[4]));
    }

    /// <summary>Glides to a camera of <see cref="MapCameras"/>, and ends walking.</summary>
    public void GoTo(Matrix4x4 transform) => GlideTo(() => Input.Camera.SetFromTransformMatrix(transform));

    private void GlideTo(Action place)
    {
        ViewerInput.SetWalking(false);

        Values.Send(() =>
        {
            Input.SaveCameraForTransition();
            place();
        });
    }

    /// <summary>Glides to a place, or puts a walking player there at once.</summary>
    /// <param name="location">Location in world units.</param>
    /// <param name="angles">Pitch, yaw and roll in degrees.</param>
    public void MoveTo(Vector3 location, Vector3 angles) => Values.Send(() =>
    {
        Input.SaveCameraForTransition(exitWalkMode: false);
        Input.Camera.SetLocation(location);
        Input.Camera.SetFromQAngle(angles);
    });
}
