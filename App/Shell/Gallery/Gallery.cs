#if DEBUG
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>All shared controls in all states, to look at in debug builds.</summary>
internal static class Gallery
{
    private const string LongText = "Long text breaks after spaces, dashes-and-hyphens and slashes, as in materials/de_inferno/brick/inferno_brick_01.vmat_c, and 日本語の文章は、どの文字の後でも改行できます。";

    /// <summary>Number of clicks on the first button.</summary>
    private static int Clicks;

    /// <summary>Number of times that Enter submitted the first field.</summary>
    private static int Submits;

    private static bool IsMoreOpen = true;

    /// <summary>Texts of the fields, from top to bottom.</summary>
    private static readonly string[] FieldTexts =
    [
        "",
        "At rest: 日本語 👩‍👩‍👧 rock&roll",
        "Hovered",
        "Focused",
        "Selected",
        "Disabled",
        "materials/de_inferno/brick/inferno_brick_01.vmat_c",
        "",
        "",
    ];

    private static readonly GalleryTree TreeRows = new();

    private static readonly GalleryPaths PathRows = new(["game/folder with a long name/pak01_dir.vpk", "game/maps/map.vpk"]);

    private static readonly GalleryPaths NoRows = new([]);

    private static readonly GalleryTable TableRows = new(200);

    private static readonly GalleryTable NoTableRows = new(0);

    /// <summary>Width of the tree in pixels at 100% scale.</summary>
    private static float TreeWidth = 110;

    /// <summary>Action and item of the last result of the tree.</summary>
    private static string TreeResult = "None: 0";

    public static void Build(Ui ui)
    {
        using (ui.Split())
        {
            using (ui.Panel("Tree", ref TreeWidth))
            {
                BuildTree(ui);
            }

            using (ui.SplitRest())
            {
                BuildControls(ui);
            }
        }
    }

    private static void BuildTree(Ui ui)
    {
        var result = ui.Tree("Tree", TreeRows);

        if (result.Action != RowAction.None)
        {
            // The runtime allocates the names of an enum again after each garbage collection
            TreeResult = $"{result.Action}: {result.Item}";
        }

        ui.Label(TreeResult);

        ui.Tree("Paths", PathRows, isSoft: true);
        ui.Tree("Empty tree", NoRows, isSoft: true);
    }

    private static void BuildControls(Ui ui)
    {
        using (ui.Scroll("All controls"))
        using (ui.Row(wraps: true))
        {
            BuildButtons(ui);

            ui.NextMaxWidth(440);

            using (ui.Column())
            {
                BuildTexts(ui);
                GalleryCode.Build(ui);
                ui.Table("Table", TableRows);
                ui.Table("Empty table", NoTableRows);
            }

            ui.NextMaxWidth(300);

            using (ui.Column())
            {
                BuildFields(ui);
                GalleryNumbers.Build(ui);
                GalleryColors.Build(ui);
                GalleryChoices.Build(ui);
                GalleryToolbar.Build(ui);
                GalleryTabs.Build(ui);
                GallerySound.Build(ui);
                BuildLayouts(ui);
            }
        }
    }

    private static void BuildButtons(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            if (ui.Button("Click me"))
            {
                Clicks++;
            }

            ui.Label($"Clicked {Clicks} times");

            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.Button("Hovered");
            ui.NextLooks(new ControlLook(ControlState.Pressed));
            ui.Button("Pressed");
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.Button("Focused");
            ui.NextLooks(new ControlLook(ControlState.Pressed, HasFocusRing: true));
            ui.Button("Pressed by key");

            using (ui.Disable(true, "Tooltip of a disabled button"))
            {
                ui.Button("Disabled");
            }

            ui.Button("Small size", TextSize.Small);
            ui.Button("rock&roll_01.vfx");

            ui.NextMaxWidth(80);
            ui.Button("Reload shaders");

            ui.NextMaxWidth(80);
            ui.Button("Text that wraps", wraps: true);

            ui.FoldButton("More", ref IsMoreOpen);
            ui.FoldButton("More (1)", ref IsMoreOpen, isOn: true);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.FoldButton("More hovered", ref IsMoreOpen);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.FoldButton("More focused", ref IsMoreOpen);

            using (ui.Disable(true))
            {
                ui.FoldButton("More disabled", ref IsMoreOpen);
            }

            if (IsMoreOpen)
            {
                using (ui.Bar("Bar"))
                {
                    ui.Label("Rows above a list");
                }
            }
        }
    }

    private static void BuildTexts(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            using (ui.Column())
            {
                ui.Label("Normal size: Sphinx of black quartz, judge my vow 0123456789");
                ui.Label("Small size: Sphinx of black quartz, judge my vow 0123456789", TextSize.Small);
                ui.Label("Bold heading", TextSize.Heading, isBold: true);
                ui.Label("Soft text", isSoft: true);
            }

            ui.CodeBox("Code that wraps:\n   at ValveResourceFormat.App.Main.Tab.LoadAsync(Job job) in Tab.cs:line 107");

            using (ui.Card("Card"))
            {
                ui.Label("Texts and controls that belong together", wraps: true);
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

    private static void BuildFields(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            ui.TextField("Text", ref FieldTexts[0], out var isSubmitted, placeholder: "Type here, Enter submits");

            if (isSubmitted)
            {
                Submits++;
            }

            ui.Label($"{FieldTexts[0].Length} characters, submitted {Submits} times");

            ui.TextField("At rest", ref FieldTexts[1]);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.TextField("Hovered", ref FieldTexts[2]);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.TextField("Focused", ref FieldTexts[3]);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true, HasSelection: true));
            ui.TextField("Selected", ref FieldTexts[4]);

            using (ui.Disable(true))
            {
                ui.TextField("Disabled", ref FieldTexts[5]);
            }

            ui.NextMaxWidth(150);
            ui.TextField("Long text", ref FieldTexts[6]);
        }
    }

    /// <summary>Containers that follow the width of the window.</summary>
    private static void BuildLayouts(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            using (ui.Form())
            {
                using (ui.Row("Name:"))
                {
                    ui.TextField("", ref FieldTexts[7]);
                }

                using (ui.Row("Longer name:"))
                {
                    ui.TextField("", ref FieldTexts[8]);
                    ui.Button("Browse");
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.Button("This");
                ui.Button("row");
                ui.Button("wraps");
                ui.Button("when");
                ui.Button("narrow");
            }

            using (ui.Row(hasSpacing: true))
            {
                ui.Label("Start of the row");
                ui.Space();
                ui.Button("End");
            }

            ui.ProgressBar("Empty bar", 0);
            ui.ProgressBar("Bar", 0.4f);
            ui.ProgressBar("Full bar", 1);
        }
    }
}
#endif
