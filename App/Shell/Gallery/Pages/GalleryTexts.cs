#if DEBUG
using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Labels, icons, the text viewer with a sample for each language, and the hex view.</summary>
internal sealed class GalleryTexts(Tab tab) : GalleryPage(tab, "Text and code")
{
    private const string LongText = "Long text breaks after spaces, dashes-and-hyphens and slashes, as in materials/de_inferno/brick/inferno_brick_01.vmat_c, and 日本語の文章は、どの文字の後でも改行できます。";

    private static readonly string Characters = string.Join('\n',
        "No ligatures: -> => != <= www",
        "\tTab",
        "a\tTab behind a letter",
        "Zażółć, Ελληνικά, Кириллица, e\u0301",
        "日本語 and 한국어 take two cells",
        "😀 👍🏽 👩‍👩‍👧 ❤️ 1️⃣ too",
        "עברית العربية हिन्दी ไทย",
        "Control character: \a",
        "A line that is too long for the width of the control");

    private const string KeyValues = """
        <!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} -->
        // A comment with a "string" and 12
        "link"  "https://example.com" // Not in the string
        "path"  "C:\\folder\\"
        unquoted  tf/custom/*
        "a quote without a partner  12
        numbers = [ 12, -1.5e-3, .5, 12u, 0x1F, 0..1, 1_000 ]
        values = [ true, false, null, True ]
        """;

    private const string Xml = """
        <?xml version="1.0"?>
        <!-- A comment
             of two lines with <tags> -->
        <root>
            <my-element class="one two" hittest='false' width=12 />
            <Label text="Over
                two lines" on.load="Run()">y = z &amp; &#34;</Label>
            <![CDATA[ <not> a &tag; ]]>
        </root>
        """;

    private const string Script = """
        // A comment with a "string" and don't
        /* Two
           lines */
        const link = "https://example.com" + 'it\'s';
        let text = `https://${host} "of"
            two lines, 12 and return`;
        for (var i = 0; i < 1.5e-3; i += .5) {
            if (typeof link === "string") return 0x1F;
        }
        value.replace(/"/g, 1);
        """;

    private const string Css = """
        /* A comment with "string" and name: value */
        @define background_color : #383635ff;
        .Button:hover,
        .Tab_Button:selected
        {
            background-image: url("file://{images}/a.png");
            //brightness: 2;
            width: 12px;
        }
        """;

    // A release build would read lines that begin with # as directives of C#
    private const string Shader = "#include \"common/features.slang\"\n#define USE_FOG 1\n" + """
        /* Two
           lines */
        uniform sampler2D g_tColor; // SrgbRead(true)
        StaticCombo(S_ALPHA_TEST, 0..1, Sys(ALL));

        void main()
        {
            float _123 = 9.99e-06f + float(3u);
            gl_Position = vec4(g_vOffset.xyz, 1.0);
            bool isLit = true && DWORD == null;
        }
        """;

    private const string Data = """
        <!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:generic:version{7412167c-06e9-4698-aff2-e63eb59037e7} -->
        {
            name = "A name"
            model = resource_name:"models/chicken.vmdl"
            numbers = [ 12, -1.5e-3, true, null ]
            blob = #[ 00 11 22 FF ]
            text = "https://example.com"
        }
        """;

    private static readonly string[] Facts = ["44100 Hz", "Stereo", "ADPCM", "00:03.00", "Loops", "Streamed", "A longer text"];

    private static readonly string[] Names = ["Characters", "KeyValues", "XML", "Script", "CSS", "Shader", "KeyValues with a source map"];

    private static readonly TextDocument[] Documents =
    [
        Create(Characters, language: null),
        Create(KeyValues, SyntaxLanguage.KeyValues),
        Create(Xml, SyntaxLanguage.Xml),
        Create(Script, SyntaxLanguage.Script),
        Create(Css, SyntaxLanguage.Css),
        Create(Shader, SyntaxLanguage.Shader),
        CreateData(),
    ];

    /// <summary>Each byte once, and a last row with two bytes.</summary>
    private static readonly byte[] Bytes = [.. Enumerable.Range(0, 258).Select(static number => (byte)number)];

    /// <summary>Index of the sample in <see cref="Names"/>.</summary>
    private int Shown;

    private bool Wraps;

    private static TextDocument Create(string text, SyntaxLanguage? language) => new(new TextBlock(text.AsMemory(), language));

    private static TextDocument CreateData()
    {
        var (_, sourceMap) = KVSerializer.Create(KVSerializationFormat.KeyValues3Text).DeserializeWithSourceMap(Data);
        return new TextDocument(new TextBlock(Data.AsMemory(), KeyValuesTokens.Create(sourceMap), SyntaxLanguage.KeyValues));
    }

    protected override void Build(Ui ui)
    {
        BuildLabels(ui);
        BuildLanguages(ui);
        BuildLongTexts(ui);

        using (ui.Group("Short texts in a row"))
        {
            ui.Labels(Facts);
        }

        using (ui.Group("Code box"))
        {
            ui.CodeBox("Code that wraps:\n   at ValveResourceFormat.App.Main.Tab.LoadAsync(Job job) in Tab.cs:line 107");
        }

        using (ui.Group("Text viewer"))
        {
            using (ui.Row("Text:", wraps: true))
            {
                ui.Dropdown("", ref Shown, Names);
                ui.Checkbox("Wrap lines", ref Wraps);
            }

            using (ui.Area(ListHeight))
            {
                ui.TextViewer("Code", Documents[Shown], fontSize: 10, Wraps);
            }
        }

        using (ui.Group("Hex view"))
        using (ui.Area(ListHeight))
        {
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.HexView("Bytes", Bytes);
        }

        using (ui.Group("Text in place of content"))
        using (ui.Area(ListHeight / 2))
        {
            ui.Placeholder("Nothing to show");
        }

        using (ui.Group("Icons"))
        using (ui.Row(hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["DialogInfo"], 16);
            ui.Icon(AppIcons.Icons["DialogInfo"], 24);
            ui.Icon(AppIcons.Icons["DialogInfo"], 32);
        }
    }

    private static void BuildLabels(Ui ui)
    {
        using (ui.Group("Labels"))
        {
            using (ui.Column())
            {
                ui.Label("Normal size: Sphinx of black quartz, judge my vow 0123456789");
                ui.Label("Small size: Sphinx of black quartz, judge my vow 0123456789", TextSize.Small);
                ui.Label("Large size", TextSize.Large);
                ui.Label("Size of a heading", TextSize.Heading);
                ui.Label("Bold text", isBold: true);
                ui.Label("Soft text", isSoft: true);

                using (ui.Disable(true))
                {
                    ui.Label("Disabled text");
                }
            }

            using (ui.Column())
            {
                ui.Label($"Formatted: {1234.5:0.00} units");
                ui.Label($"Equal digits: {1234.5:0.00}", hasEqualDigits: true);
                ui.Label("No ligatures: a->b <= != fi www 0x10");
                ui.Label("No access keys: rock&roll_01.vmat_c");
                ui.Label("Two lines,\nboth centered", isCentered: true);
            }
        }
    }

    private static void BuildLanguages(Ui ui)
    {
        using (ui.Group("Languages"))
        using (ui.Column())
        {
            ui.Label("Zażółć gęślą jaźń, Größe, Ελληνικά, Кириллица, e\u0301");
            ui.Label("日本語のファイル名、漢字とカタカナ");
            ui.Label("简体中文, 繁體中文, 한국어, ไทย, हिन्दी");
            ui.Label("עברית, العربية");
            ui.Label("😀 👍🏽 👩‍👩‍👧 ❤️ 1️⃣ 🚀 between other text");
        }
    }

    private static void BuildLongTexts(Ui ui)
    {
        using (ui.Group("Long texts"))
        {
            ui.Label(LongText, wraps: true);

            ui.NextMaxWidth(150);
            ui.Label(LongText, TextSize.Small, wraps: true);

            using (ui.Column())
            {
                ui.Label(LongText);
                ui.NextMaxWidth(150);
                ui.Label(LongText);
                ui.NextMaxWidth(40);
                ui.Label(LongText);
                ui.NextMaxWidth(8);
                ui.Label(LongText);
            }
        }
    }
}
#endif
