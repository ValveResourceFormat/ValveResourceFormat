using ValveResourceFormat.App.Drawing;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a flat picture that the user can drag, pan and zoom, such as a texture or a graph.</summary>
internal abstract class GLFlatViewer : GLBaseControl
{
    protected PanZoom PanZoom { get; }

    public abstract override PanZoomInput ViewportInput { get; }

    /// <summary>Zoom at the end of the glide, 1 for 100%.</summary>
    public ViewerValue<float> Zoom { get; }

    /// <summary>Whether <see cref="PanZoom"/> was changing in the last frame. The time before a change doesn't count for the glide.</summary>
    private bool WasPanning;

    protected override TimeSpan? TimeUntilChange => PanZoom.IsChanging ? TimeSpan.Zero : null;

    protected GLFlatViewer(ViewerSetup setup) : base(setup)
    {
        PanZoom = new PanZoom(() => RunsTransitions);
        Zoom = Value(() => PanZoom.Zoom);
    }

    // A view that shows again appears at the end of its glide
    protected override void TrimRenderTargets() => PanZoom.EndGlide();

    protected override void OnUpdate(float frameTime)
    {
        if (StandsStill)
        {
            PanZoom.EndGlide();
        }

        if (WasPanning)
        {
            PanZoom.Update(frameTime);
        }

        WasPanning = PanZoom.IsChanging;
    }
}
