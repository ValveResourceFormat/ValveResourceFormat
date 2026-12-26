using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Viewport with a fake picture of any size.</summary>
    internal sealed class TestViewport : IViewport
    {
        public object? Picture => PictureSize.IsEmpty ? null : this;

        public Size PictureSize { get; set; }
    }
}
