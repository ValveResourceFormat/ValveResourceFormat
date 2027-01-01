using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.PostProcess;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Values of the group "Depth Of Field" in the sidebar of a map. Distances are in world units.</summary>
internal sealed class DepthOfField
{
    public ViewerValue<bool> IsEnabled { get; }

    public ViewerValue<float> FocalDistance { get; }

    public ViewerValue<float> RadiusScale { get; }

    /// <summary>Largest radius of the blur in pixels.</summary>
    public ViewerValue<float> MaxBlurSize { get; }

    public ViewerValue<float> NearCrisp { get; }

    /// <summary>Positive for the negative <see cref="DOFRenderer.NearBlurry"/>.</summary>
    public ViewerValue<float> NearBlurry { get; }

    public ViewerValue<float> FarCrisp { get; }

    public ViewerValue<float> FarBlurry { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="dof">Renderer of the blur.</param>
    public DepthOfField(ViewerValues values, DOFRenderer dof)
    {
        IsEnabled = values.Add(() => dof.Enabled, isOn => dof.Enabled = isOn);
        FocalDistance = values.Add(() => dof.FocalDistance, distance => dof.FocalDistance = distance);
        RadiusScale = values.Add(() => dof.RadScale, scale => dof.RadScale = scale);
        MaxBlurSize = values.Add(() => dof.MaxBlurSize, size => dof.MaxBlurSize = size);
        NearCrisp = values.Add(() => dof.NearCrisp, distance => dof.NearCrisp = distance);
        NearBlurry = values.Add(() => -dof.NearBlurry, distance => dof.NearBlurry = -distance);
        FarCrisp = values.Add(() => dof.FarCrisp, distance => dof.FarCrisp = distance);
        FarBlurry = values.Add(() => dof.FarBlurry, distance => dof.FarBlurry = distance);
    }
}
