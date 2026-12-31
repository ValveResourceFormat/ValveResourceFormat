#if DEBUG
using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Text viewer in the <see cref="Gallery"/>, with a sample for each language, and hex view.</summary>
internal static class GalleryCode
{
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

    private static int Shown;
    private static bool Wraps;

    private static TextDocument Create(string text, SyntaxLanguage? language) => new(new TextBlock(text.AsMemory(), language));

    private static TextDocument CreateData()
    {
        var (_, sourceMap) = KVSerializer.Create(KVSerializationFormat.KeyValues3Text).DeserializeWithSourceMap(Data);
        return new TextDocument(new TextBlock(Data.AsMemory(), KeyValuesTokens.Create(sourceMap), SyntaxLanguage.KeyValues));
    }

    public static void Build(Ui ui)
    {
        using (ui.Row("Text:"))
        {
            ui.Dropdown("", ref Shown, Names);
            ui.Checkbox("Wrap lines", ref Wraps);
        }

        // Both take the height that the longer column beside leaves
        ui.TextViewer("Code", Documents[Shown], fontSize: 10, Wraps);
        ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
        ui.HexView("Focused bytes", Bytes);
    }
}
#endif
