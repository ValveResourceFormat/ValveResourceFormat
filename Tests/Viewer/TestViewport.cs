using System.Drawing;
using Source2Viewer.UI.Core;

namespace Tests.Viewer
{
    /// <summary>A viewport whose picture nobody draws.</summary>
    internal sealed class TestViewport : IViewport
    {
        public object? Picture => PictureSize.IsEmpty ? null : this;

        public Size PictureSize { get; set; }
    }
}
