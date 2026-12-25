#if DEBUG
namespace Source2Viewer.Mcp;

/// <summary>A reply with an image after its JSON.</summary>
internal sealed record ImageReply(object Result, byte[] Jpeg);
#endif
