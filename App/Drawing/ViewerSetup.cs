using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Objects of the app that every viewer needs.</summary>
/// <param name="Platform">Platform that creates the hidden window of the OpenGL context.</param>
/// <param name="UiQueue">Queue of the UI thread.</param>
/// <param name="RendererContext">Renderer context that the viewer owns and disposes.</param>
internal readonly record struct ViewerSetup(IPlatform Platform, ThreadQueue UiQueue, RendererContext RendererContext);
