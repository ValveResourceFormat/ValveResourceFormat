using System.Threading;
using ValveKeyValue;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Creates texts with the colors of KeyValues. Call in the background.</summary>
internal static class KeyValuesText
{
    /// <summary>Finds the lines of a text, whose colors follow the rules of the language.</summary>
    public static ViewerContent.Text Create(ReadOnlyMemory<char> text, CancellationToken cancellationToken)
        => new(new TextDocument(new TextBlock(text, SyntaxLanguage.KeyValues, cancellationToken)));

    /// <summary>Writes data as a text, whose colors come from the serializer.</summary>
    /// <param name="data">Data to write.</param>
    /// <param name="format">Text format of the serializer.</param>
    /// <param name="cancellationToken">Token that stops the work after the serializer.</param>
    public static ViewerContent.Text Create(KVDocument data, KVSerializationFormat format, CancellationToken cancellationToken)
    {
        var (text, sourceMap) = KVSerializer.Create(format).SerializeWithSourceMap(data);
        return new(new TextDocument(new TextBlock(text.AsMemory(), KeyValuesTokens.Create(sourceMap), SyntaxLanguage.KeyValues, cancellationToken)));
    }
}
