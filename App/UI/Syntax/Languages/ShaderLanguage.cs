using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>GLSL and HLSL, with the names in the source files of Source 2 shaders.</summary>
internal sealed class ShaderLanguage() : SyntaxLanguage("\"/.#", [BracketPair.Round, BracketPair.Curly],
    SyntaxRegion.Quoted(TokenKind.CodeString, "\""),
    SyntaxRegion.LineComment("//"),
    SyntaxRegion.BlockComment("/*", "*/"))
{
    private static readonly SearchValues<char> CapitalWordCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Keywords = CreateWords(
        "BoolAttribute ByteAddressBuffer ChildOf1 CreateInputTexture2D DynamicCombo DynamicComboRule DynamicComboFromFeature "
        + "ExternalDescriptorSet Feature FeatureRule Float2Attribute Float3Attribute FloatAttribute IntAttribute RenderState "
        + "SamplerComparisonState SamplerState StaticCombo StaticComboRule StringAttribute StructuredBuffer Texture1D Texture2D "
        + "Texture2DArray Texture3D TextureAttribute TextureCube TextureCubeArray atomic_uint attribute binding bool bool2 bool3 "
        + "bool4 break buffer bvec2 bvec3 bvec4 case cbuffer centroid coherent const continue default discard do double else "
        + "fixed fixed2 fixed3 fixed4 flat float float1x1 float1x2 float1x3 float1x4 float2 float2x1 float2x2 float2x3 float2x4 "
        + "float3 float3x1 float3x2 float3x3 float3x4 float4 float4x1 float4x2 float4x3 float4x4 for half half2 half3 half4 if in "
        + "inout int int2 int3 int4 invariant ivec2 ivec3 ivec4 layout mat2 mat3 mat4 matrix noperspective out patch precise "
        + "precision readonly restrict return sample sampler sampler1D sampler2D sampler3D samplerCube samplerShadow shared smooth "
        + "static struct subroutine switch texture texture2D texture2DArray texture3D textureCube textureCubeArray uint uint2 uint3 "
        + "uint4 uniform uvec2 uvec3 uvec4 varying vec2 vec3 vec4 vector void volatile while writeonly");

    internal override bool MatchesAround => false;

    internal override void Read(ref Lexer lexer)
    {
        if (!TryTakeDirective(ref lexer))
        {
            base.Read(ref lexer);
        }
    }

    /// <summary>Takes a directive such as <c>#ifdef</c>.</summary>
    private static bool TryTakeDirective(ref Lexer lexer)
    {
        var rest = lexer.Rest;

        if (rest[0] != '#')
        {
            return false;
        }

        var length = 1;

        while (length < rest.Length && char.IsAsciiLetterLower(rest[length]))
        {
            length++;
        }

        var isWordEnd = length == rest.Length || !Lexer.IsWordPart(rest[length]);

        if (length == 1 || !isWordEnd)
        {
            return false;
        }

        lexer.Take(length, TokenKind.Directive);
        return true;
    }

    private protected override TokenKind GetWordKind(ReadOnlySpan<char> word)
    {
        if (IsVariable(word))
        {
            return TokenKind.Variable;
        }

        if (word[0] == '_' && IsNumber(word[1..]))
        {
            return TokenKind.UnnamedVariable;
        }

        if (word is "true" or "false" or "null")
        {
            return TokenKind.Number;
        }

        var isCapital = char.IsAsciiLetterUpper(word[0]) && word.Length > 1 && !word.ContainsAnyExcept(CapitalWordCharacters);

        if (isCapital)
        {
            return TokenKind.Directive;
        }

        // Some keywords end with any number, as in "Requires2"
        var isKeyword = Keywords.Contains(word) || StartsNumberedWord(word, "Allow") || StartsNumberedWord(word, "Requires");
        return isKeyword ? TokenKind.Keyword : TokenKind.Text;
    }

    private static bool IsVariable(ReadOnlySpan<char> word)
    {
        var hasPrefix = word.StartsWith("g_") || word.StartsWith("m_") || word.StartsWith("gl_");
        var isPrefix = word is "g_" or "m_" or "gl_";
        return hasPrefix && !isPrefix;
    }

    private static bool StartsNumberedWord(ReadOnlySpan<char> word, string name) => word.StartsWith(name) && IsNumber(word[name.Length..]);

    private static bool IsNumber(ReadOnlySpan<char> text) => text.Length > 0 && !text.ContainsAnyExceptInRange('0', '9');
}
