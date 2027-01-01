namespace ValveResourceFormat.UI.Syntax;

/// <summary>Meaning of a part of a text, for which <see cref="Drawing.SyntaxColors"/> has a color and a font.</summary>
public enum TokenKind : byte
{
    /// <summary>Text without a meaning of its own.</summary>
    Text,

    Comment,
    String,

    /// <summary>String in the code of a script or shader.</summary>
    CodeString,

    Number,
    Keyword,

    /// <summary>Name of a global or built-in variable of a shader.</summary>
    Variable,

    /// <summary>Variable of a decompiled shader whose name is lost.</summary>
    UnnamedVariable,

    /// <summary>Directive of the shader preprocessor, or a name in capital letters.</summary>
    Directive,

    /// <summary>Brackets around the name and attributes of an XML element.</summary>
    TagBracket,

    TagName,
    AttributeName,

    /// <summary>XML entity such as <c>&amp;amp;</c>.</summary>
    Entity,

    /// <summary>CDATA section of XML.</summary>
    CharacterData,

    /// <summary>Key of KeyValues with a source map.</summary>
    DataKey,

    /// <summary>String of KeyValues with a source map.</summary>
    DataString,

    /// <summary>Value without quotes of KeyValues with a source map, such as a number.</summary>
    DataIdentifier,

    /// <summary>Flag before a value of KeyValues with a source map.</summary>
    DataFlag,

    /// <summary>Binary value of KeyValues with a source map.</summary>
    DataBinary,

    /// <summary>Condition behind a value of KeyValues with a source map.</summary>
    DataCondition,

    /// <summary>Brace, bracket or equals sign of KeyValues with a source map.</summary>
    DataBrace,

    /// <summary>Comment or header of KeyValues with a source map.</summary>
    DataComment,

    /// <summary>Directive of KeyValues with a source map that includes another file.</summary>
    DataInclude,

    /// <summary>Time and component of a line in the log.</summary>
    LogSource,

    /// <summary>Message of an error in the log.</summary>
    LogError,

    /// <summary>Message of a warning in the log.</summary>
    LogWarning,

    /// <summary>Message in the log that only helps to find mistakes.</summary>
    LogDebug,
}
