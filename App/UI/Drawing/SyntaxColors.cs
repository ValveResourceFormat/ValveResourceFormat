using System.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Color and font of each <see cref="TokenKind"/> in a <see cref="Theme"/>.</summary>
public sealed class SyntaxColors
{
    public static SyntaxColors Dark { get; } = new()
    {
        [TokenKind.Text] = new(Color.White),
        [TokenKind.Comment] = new(Color.YellowGreen, TextFont.ItalicCode),
        [TokenKind.String] = new(Color.DeepSkyBlue),
        [TokenKind.CodeString] = new(Color.DeepSkyBlue),
        [TokenKind.Number] = new(Color.MediumPurple),
        [TokenKind.Keyword] = new(Color.CornflowerBlue),
        [TokenKind.Variable] = new(Color.DeepSkyBlue),
        [TokenKind.UnnamedVariable] = new(Color.Gray),
        [TokenKind.Directive] = new(Color.Gold, TextFont.BoldCode),

        [TokenKind.TagBracket] = new(Color.DeepSkyBlue),
        [TokenKind.TagName] = new(Color.MediumPurple),
        [TokenKind.AttributeName] = new(Color.Tomato),
        [TokenKind.Entity] = new(Color.Tomato),
        [TokenKind.CharacterData] = new(Color.Cyan),

        [TokenKind.DataKey] = new(Color.LightSkyBlue),
        [TokenKind.DataString] = new(Color.SandyBrown),
        [TokenKind.DataIdentifier] = new(Color.PaleGreen),
        [TokenKind.DataFlag] = new(Color.Goldenrod, TextFont.ItalicCode),
        [TokenKind.DataBinary] = new(Color.DarkKhaki),
        [TokenKind.DataCondition] = new(Color.Plum, TextFont.ItalicCode),
        [TokenKind.DataBrace] = new(Color.Silver),
        [TokenKind.DataComment] = new(Color.MediumSeaGreen, TextFont.ItalicCode),
        [TokenKind.DataInclude] = new(Color.Goldenrod, TextFont.BoldCode),

        [TokenKind.LogSource] = new(Color.DarkGray),
        [TokenKind.LogError] = new(Color.Orange, Background: Color.DarkRed),
        [TokenKind.LogWarning] = new(Color.Orange),
        [TokenKind.LogDebug] = new(Color.LightGreen),
    };

    public static SyntaxColors Light { get; } = new()
    {
        [TokenKind.Text] = new(Color.Black),
        [TokenKind.Comment] = new(Color.Green, TextFont.ItalicCode),
        [TokenKind.String] = new(Color.Blue),
        [TokenKind.CodeString] = new(Color.Brown, TextFont.ItalicCode),
        [TokenKind.Number] = new(Color.Magenta),
        [TokenKind.Keyword] = new(Color.Blue),
        [TokenKind.Variable] = new(Color.Blue),
        [TokenKind.UnnamedVariable] = new(Color.Gray),
        [TokenKind.Directive] = new(Color.Goldenrod, TextFont.BoldCode),

        [TokenKind.TagBracket] = new(Color.Blue),
        [TokenKind.TagName] = new(Color.Maroon),
        [TokenKind.AttributeName] = new(Color.Red),
        [TokenKind.Entity] = new(Color.Red),
        [TokenKind.CharacterData] = new(Color.Black),

        [TokenKind.DataKey] = new(Color.SteelBlue),
        [TokenKind.DataString] = new(Color.Firebrick),
        [TokenKind.DataIdentifier] = new(Color.DarkGreen),
        [TokenKind.DataFlag] = new(Color.DarkGoldenrod, TextFont.ItalicCode),
        [TokenKind.DataBinary] = new(Color.SaddleBrown),
        [TokenKind.DataCondition] = new(Color.DarkOrchid, TextFont.ItalicCode),
        [TokenKind.DataBrace] = new(Color.DimGray),
        [TokenKind.DataComment] = new(Color.Green, TextFont.ItalicCode),
        [TokenKind.DataInclude] = new(Color.DarkGoldenrod, TextFont.BoldCode),

        [TokenKind.LogSource] = new(Color.FromArgb(80, 80, 80)),
        [TokenKind.LogError] = new(Color.Orange, Background: Color.DarkRed),
        [TokenKind.LogWarning] = new(Color.FromArgb(160, 75, 0)),
        [TokenKind.LogDebug] = new(Color.ForestGreen),
    };

    private readonly TextStyle[] Styles = new TextStyle[(int)TokenKind.LogDebug + 1];

    internal TextStyle this[TokenKind kind]
    {
        get => Styles[(int)kind];
        private init => Styles[(int)kind] = value;
    }
}
