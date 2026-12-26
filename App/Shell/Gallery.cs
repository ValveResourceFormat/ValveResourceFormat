#if DEBUG
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.Shell;

/// <summary>Page with all shared controls in all states, to look at in debug builds.</summary>
internal static class Gallery
{
    private const string LongText = "Long text breaks after spaces, dashes-and-hyphens and slashes, as in materials/de_inferno/brick/inferno_brick_01.vmat_c, and 日本語の文章は、どの文字の後でも改行できます。";

    public static void Build(Ui ui)
    {
        ui.NextMaxWidth(440);

        using (ui.Column(hasSpacing: true))
        {
            using (ui.Column())
            {
                ui.Label("Normal size: Sphinx of black quartz, judge my vow 0123456789");
                ui.Label("Small size: Sphinx of black quartz, judge my vow 0123456789", TextSize.Small);
            }

            using (ui.Column())
            {
                ui.Label("Zażółć gęślą jaźń, Größe, Ελληνικά, Кириллица, e\u0301");
                ui.Label("日本語のファイル名、漢字とカタカナ");
                ui.Label("简体中文, 繁體中文, 한국어, ไทย, हिन्दी");
                ui.Label("עברית, العربية");
                ui.Label("😀 👍🏽 👩‍👩‍👧 ❤️ 1️⃣ 🚀 between other text");
            }

            using (ui.Column())
            {
                ui.Label("No ligatures: a->b <= != fi www 0x10");
                ui.Label("No access keys: rock&roll_01.vmat_c");
                ui.Label($"Formatted: {1234.5:0.00} units");
                ui.Label("Two\nlines");
            }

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
