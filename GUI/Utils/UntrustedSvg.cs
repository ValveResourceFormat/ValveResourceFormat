using Svg;
using Svg.Model;

namespace GUI.Utils;

static class UntrustedSvg
{
    /// <summary>Load options that block network and local file fetches for images, <c>use</c> targets and fonts. Embedded data images still load.</summary>
    public static SvgParameters Parameters { get; } = new(null, null, null, new SvgDocumentLoadOptions
    {
        ExternalResources = SvgExternalResourcePolicy.SameDocumentAndDataOnly,
    });
}
