#if DEBUG
namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool reply with JSON text, followed by a JPEG.</summary>
internal sealed record ImageReply(object Result, byte[] Jpeg);
#endif
