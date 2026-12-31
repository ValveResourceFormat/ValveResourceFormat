using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the tokens that color a text.</summary>
    public class SyntaxTest
    {
        // Each expected token has the kind in front. Tokens of the kind Text are left out
        [Test]
        [Arguments("a 12u .5 1.5e-3f 0x1F -7", "Number 12u|Number .5|Number 1.5e-3f|Number 0x1F|Number 7")]
        [Arguments("0..1 1.5.3 1_000 0b1 0XFF 1e a1", "Number 0|Number 1|Number 1.5|Number 3")]
        [Arguments("\"a // b\" // c \"d\"", "String \"a // b\"|Comment // c \"d\"")]
        [Arguments("\"C:\\\\\" \"a\\\"b\" 1", "String \"C:\\\\\"|String \"a\\\"b\"|Number 1")]
        [Arguments("\"a 1\n\"b\"", "Number 1|String \"b\"")]
        [Arguments("tf/custom/* 1", "Number 1")]
        [Arguments("<!-- a --> \nb <!-- 1 -->", "Comment <!-- a --> |Number 1")]
        public async Task KeyValues(string text, string expected) => await Assert.That(Describe(SyntaxLanguage.KeyValues, text)).IsEqualTo(expected);

        [Test]
        [Arguments("if (a.b) ifs", "Keyword if")]
        [Arguments("`\"${a}\n// 1` 2", "Number 2")]
        [Arguments("` 1", "Number 1")]
        [Arguments("/* 'a'\n*/ 'b' /* c", "Comment /* 'a'\n*/|CodeString 'b'|Comment /* c")]
        [Arguments("replace(/\"/g, 1) // don't", "Number 1|Comment // don't")]
        public async Task Script(string text, string expected) => await Assert.That(Describe(SyntaxLanguage.Script, text)).IsEqualTo(expected);

        [Test]
        [Arguments("<a-b c.d='1' e=2/>", "TagBracket <|TagName a-b|AttributeName c.d|String '1'|AttributeName e|String 2|TagBracket />")]
        [Arguments("</a-b>y = \"z\" &amp; &no;", "TagBracket </|TagName a-b|TagBracket >|Entity &amp;")]
        [Arguments("<a b=\"\\\"/><!-- <c>", "TagBracket <|TagName a|AttributeName b|String \"\\\"|TagBracket />|Comment <!-- <c>")]
        [Arguments("<![CDATA[<a>]]><b", "CharacterData <![CDATA[<a>]]>|TagBracket <|TagName b")]
        public async Task Xml(string text, string expected) => await Assert.That(Describe(SyntaxLanguage.Xml, text)).IsEqualTo(expected);

        [Test]
        [Arguments("@define a_b : #fff; // c: 'd'", "Keyword a_b :|Keyword c:")]
        [Arguments("/* a: \"b\" */ .c-1:hover", "Comment /* a: \"b\" */|Keyword c-1:")]
        public async Task Css(string text, string expected) => await Assert.That(Describe(SyntaxLanguage.Css, text)).IsEqualTo(expected);

        [Test]
        [Arguments("#if A_1 float _12 g_x g_ true", "Directive #if|Directive A_1|Keyword float|UnnamedVariable _12|Variable g_x|Number true")]
        [Arguments("1.xyz DWORD Requires2 Requires", "Number 1.|Directive DWORD|Keyword Requires2")]
        public async Task Shader(string text, string expected) => await Assert.That(Describe(SyntaxLanguage.Shader, text)).IsEqualTo(expected);

        // Each "|" of the text is a line break. The expected blocks have the numbers of the first and last line
        [Test]
        [Arguments("a|{|b {|c|}|}|d", "2-6 3-5")]
        [Arguments("{ a [|b|] }|{ [ ] }", "1-3")]
        [Arguments("{|} b {|c|}", "1-4")]
        [Arguments("a { b } {|c|}", "1-3")]
        [Arguments("{|\"}\"|b|}", "1-4")]
        [Arguments("{|[|b|}|c|]", "1-4")]
        [Arguments("a|{|b|}|}|{|[|c", "2-4 6-8 7-8")]
        public async Task KeyValuesFold(string text, string expected) => await Assert.That(DescribeFolds(SyntaxLanguage.KeyValues, text)).IsEqualTo(expected);

        [Test]
        [Arguments("<a>|<b-c.d|e='1'>|<f/>|</b-c.d>|<g|h='2'/>|</a>", "1-8 2-5")]
        [Arguments("<?xml?>|<a>|<b>|</a>|<!-- <c>|-->", "2-4")]
        [Arguments("<a>|<b>|c|</b><d|e='1'>|f|</d>|</a>", "1-8 2-4 5-7")]
        public async Task XmlFolds(string text, string expected) => await Assert.That(DescribeFolds(SyntaxLanguage.Xml, text)).IsEqualTo(expected);

        [Test]
        public async Task CommentOfAScriptFolds()
        {
            var stars = new string('*', LexerStates.Distance * 3);
            var block = new TextBlock($"/* {{\n{stars}\n*/ f({{\n}}) // /*\n\"/*\"".AsMemory(), SyntaxLanguage.Script);
            await Assert.That(DescribeFolds(block)).IsEqualTo("1-4");
        }

        private static string DescribeFolds(SyntaxLanguage language, string text)
            => DescribeFolds(new TextBlock(text.Replace('|', '\n').AsMemory(), language));

        private static string DescribeFolds(TextBlock block)
        {
            var folds = new List<string>();

            for (var line = 0; line < block.LineCount; line++)
            {
                if (block.Folds!.Find(line) is { } fold)
                {
                    folds.Add($"{fold.Start + 1}-{fold.End + 1}");
                }
            }

            return string.Join(' ', folds);
        }

        private static string Describe(SyntaxLanguage language, string text)
        {
            var tokens = new List<string>();
            var lexer = CreateStates(language, text).Read(0);
            var start = 0;

            while (lexer.MoveNext())
            {
                if (lexer.Kind != TokenKind.Text)
                {
                    tokens.Add($"{lexer.Kind} {text[start..lexer.Position]}");
                }

                start = lexer.Position;
            }

            return string.Join('|', tokens);
        }

        private static LexerStates CreateStates(SyntaxLanguage language, string text)
        {
            var states = new LexerStates(language, text.AsMemory(), [0]);
            states.FindNext(text.Length + LexerStates.Distance, CancellationToken.None);
            return states;
        }

        /// <summary>Reading from any place gives the kinds that a reader from the start finds. Long tokens lie over several checkpoints.</summary>
        [Test]
        public async Task KindsDoNotDependOnTheStart()
        {
            var spaces = new string(' ', LexerStates.Distance * 3 / 4);
            string[] parts = ["\"", "'", "`", "\\", "/*", "*/", "//", "<", ">", "=", "<!--", "-->", "<![CDATA[", "]]>", "\n", "1.5", "if", "a:", spaces, new('x', 1500), new('*', 700)];
            SyntaxLanguage[] languages = [SyntaxLanguage.KeyValues, SyntaxLanguage.Xml, SyntaxLanguage.Script, SyntaxLanguage.Css, SyntaxLanguage.Shader];
            var random = new Random(1);
            var differences = 0;

            for (var i = 0; i < 200; i++)
            {
                var text = string.Concat(random.GetItems(parts, 60));

                foreach (var language in languages)
                {
                    differences += CountDifferences(language, text, random.Next(text.Length));
                }
            }

            await Assert.That(differences).IsEqualTo(0);
        }

        [Test]
        public async Task StringAtTheEndOfTheKnownPartHasItsColor()
        {
            var text = $"a \"{new string('x', LexerStates.Distance * 2)}\" b";
            var states = new LexerStates(SyntaxLanguage.KeyValues, text.AsMemory(), [0]);
            states.FindNext(LexerStates.Distance, CancellationToken.None);
            var kind = new TokenReader(states.Read(0), 0).GetKind(100);

            await Assert.That(kind).IsEqualTo(TokenKind.String);
        }

        private static int CountDifferences(SyntaxLanguage language, string text, int start)
        {
            var states = CreateStates(language, text);
            var all = new TokenReader(new Lexer(language, text, default, []), 0);
            var rest = new TokenReader(states.Read(start), 0);
            var end = Math.Min(start + LexerStates.Distance * 2, text.Length);

            var count = 0;

            for (var i = start; i < end; i++)
            {
                count += all.GetKind(i) == rest.GetKind(i) ? 0 : 1;
            }

            return count;
        }
    }
}
