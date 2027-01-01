#if DEBUG
using System.Drawing;
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Rows with the name and the controls of a property, also for the sidebar of <see cref="GalleryViewerView"/>.</summary>
internal sealed class GallerySidebarRows(Tab tab) : GalleryPage(tab, "Rows of a sidebar")
{
    private static readonly string[] Meshes = ["Quad", "Sphere", "CustomModel"];
    private static readonly string[] Categories = ["(none)", "weapon_category_knife", "weapon_category_pistol", "weapon_category_sniper_with_a_long_name"];
    private static readonly string[] Variations = [.. Enumerable.Range(0, 10).Select(static number => $"{number}")];
    private static readonly string[] DetailLevels = ["Low", "Medium", "High", "Ultra"];

    /// <summary>Longest text of the buttons at the end of a row, which all have the same width.</summary>
    private const string WidestButton = "Signal";

    private int Mesh = 2;
    private float Metalness = 0.625f;
    private int UVSet = 1;
    private bool IsFogEnabled = true;
    private Color Tint = Color.FromArgb(0x33, 0x66, 0xCC);
    private Vector4 Offset = new(0.5f, -12345.678f, 1, 0);

    private float Speed = 120;
    private float Angle = -45;
    private float Stance = 1;
    private float Weight = 1.5f;
    private int Category = 3;
    private int Variation;
    private bool IsCrouching;
    private bool IsFinalBullet = true;
    private bool HasGizmo;
    private Vector4 LookTarget = new(54.09f, -0.0001f, 16.55f, 0);

    /// <summary>Number of times that a button at the end of a row was pressed.</summary>
    private int Signals;

    private int DetailLevel = 2;
    private float PlaybackSpeed = 1;
    private int Steps;

    protected override void Build(Ui ui)
    {
        ui.NextMaxWidth(FormWidth);

        using (ui.Sidebar())
        {
            BuildGroups(ui);
        }
    }

    public void BuildGroups(Ui ui)
    {
        using (ui.Group("Material"))
        using (ui.PropertyRows())
        {
            BuildMaterial(ui);
        }

        using (ui.Group("Values"))
        using (ui.PropertyRows())
        {
            BuildValues(ui);
        }

        using (ui.Group("Flags and vectors"))
        using (ui.PropertyRows())
        {
            BuildFlag(ui, "is_crouching", ref IsCrouching);
            BuildFlag(ui, "attack_is_final_bullet_of_the_magazine", ref IsFinalBullet);
            BuildVector(ui);
        }

        using (ui.Group("Playback"))
        {
            BuildPlayback(ui);
        }

        using (ui.Group("Legend"))
        {
            BuildLegend(ui);
        }
    }

    /// <summary>Rows with the names at the end, of which some are disabled.</summary>
    private void BuildMaterial(Ui ui)
    {
        using (ui.PropertyRow("Render Mesh", isNameAtEnd: true))
        {
            ui.Dropdown("", ref Mesh, Meshes);
        }

        using (ui.PropertyRow("Metalness", isNameAtEnd: true))
        {
            ui.SliderWithField("", ref Metalness, 0, 1);
        }

        using (ui.PropertyRow("UVSet1", isNameAtEnd: true))
        {
            ui.NumberField("", ref UVSet, 0, 2);
        }

        using (ui.PropertyRow("Fog Enabled", isNameAtEnd: true))
        {
            ui.Checkbox("", ref IsFogEnabled, fillsRow: true);
        }

        using (ui.PropertyRow("Color Tint", isNameAtEnd: true))
        {
            ui.ColorButton("", Tint);
        }

        using (ui.PropertyRow("Texture & Roughness Brightness", isNameAtEnd: true))
        {
            ui.VectorField(ref Offset, count: 4);
        }

        using (ui.PropertySection("SELF ILLUM", isTitleAtEnd: true))
        using (ui.Disable(true))
        {
            using (ui.PropertyRow("Self Illum Scroll Speed", isNameAtEnd: true))
            {
                ui.VectorField(ref Offset, count: 2);
            }

            using (ui.PropertyRow("Ripple", isNameAtEnd: true))
            {
                ui.SliderWithField("", ref Metalness, 0, 1);
            }

            using (ui.PropertyRow("SCALE NORMAL MAP", isNameAtEnd: true))
            {
                ui.Checkbox("", ref IsFogEnabled, fillsRow: true);
            }
        }
    }

    private void BuildValues(Ui ui)
    {
        using (ui.PropertyRow("aim_yaw_angle"))
        {
            ui.SliderWithField("", ref Angle, -180, 180);
        }

        using (ui.PropertyRow("move_speed_horizontal_previous"))
        {
            ui.SliderWithField("", ref Speed, 0, 250);
        }

        using (ui.PropertyRow("stance"))
        {
            ui.SliderWithField("", ref Stance, 0, 3, isWhole: true);
        }

        using (ui.PropertyRow("weight"))
        {
            ui.NumberField("", ref Weight);
        }

        using (ui.PropertySection("IDENTIFIERS"))
        {
            using (ui.PropertyRow("weapon_category"))
            {
                ui.Dropdown("", ref Category, Categories, cutsStart: true);
            }

            using (ui.PropertyRow("deploy_variation"))
            {
                ui.Dropdown("", ref Variation, Variations, cutsStart: true);
            }
        }
    }

    private void BuildFlag(Ui ui, string name, ref bool isOn)
    {
        using (ui.Item(name))
        using (ui.WidePropertyRow(name))
        {
            ui.Checkbox(name, ref isOn, fillsRow: true);

            using (ui.Disable(isOn))
            {
                if (ui.Button("Signal", widestText: WidestButton))
                {
                    Signals++;
                }
            }
        }
    }

    private void BuildVector(Ui ui)
    {
        using (ui.PropertyRow("lookat_target"))
        {
            ui.Checkbox("Gizmo", ref HasGizmo);

            if (ui.Button("Reset", widestText: WidestButton))
            {
                LookTarget = default;
                Signals++;
            }
        }

        using (ui.WidePropertyRow("lookat_target"))
        {
            ui.VectorField(ref LookTarget, count: 3, decimals: 2);
        }
    }

    private static void BuildLegend(Ui ui)
    {
        var hues = Theme.Current.Graph.Hues;

        ui.LegendRow("Output", hues[(int)GraphHue.Orange].Signal, LegendSample.Line);
        ui.LegendRow("Template spawn", hues[(int)GraphHue.Purple].Signal, LegendSample.DashedLine);
        ui.LegendRow("logic_relay", hues[(int)GraphHue.Blue].Category, LegendSample.Square);
        ui.LegendRow("info_dynamic_shadow_hint_with_a_very_long_name, point_player_speak, point_teleport, +4 more", hues[(int)GraphHue.Neutral].Category, LegendSample.Square);
    }

    private void BuildPlayback(Ui ui)
    {
        using (ui.Form())
        using (ui.Row("Detail Level"))
        {
            ui.Dropdown("", ref DetailLevel, DetailLevels);
        }

        using (ui.Row(hasSpacing: true))
        {
            ui.Slider("Speed", ref PlaybackSpeed, 0, 1);
            ui.IconButton("Pause", AppIcons.Icons["AudioPause"]);

            if (ui.IconButton("Step", AppIcons.Icons["AudioPlay"], repeats: true))
            {
                Steps++;
            }
        }

        ui.Label($"{Steps} steps, {Signals} signals");
        ui.Slider("Slider of its own", ref PlaybackSpeed, 0, 1);
    }
}
#endif
