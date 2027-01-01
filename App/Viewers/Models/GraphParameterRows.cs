using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Rows of the sidebar for the parameters of an animation graph.</summary>
internal static class GraphParameterRows
{
    /// <summary>Longest text of the buttons at the end of a row, which all have the same width.</summary>
    private const string WidestButton = "Signal";

    /// <summary>Builds all sections. Call inside of <c>ui.PropertyRows()</c> and an item of the graph.</summary>
    public static void Build(Ui ui, GraphParameters parameters)
    {
        foreach (var section in parameters.Sections)
        {
            using (ui.Item(section))
            using (ui.PropertySection(section.Title))
            {
                foreach (var parameter in section.Parameters)
                {
                    using (ui.Item(parameter))
                    {
                        BuildParameter(ui, parameter);
                    }
                }
            }
        }
    }

    private static void BuildParameter(Ui ui, GraphParameter parameter)
    {
        switch (parameter)
        {
            case GraphParameter.Ranged ranged:
                BuildRanged(ui, ranged);
                break;

            case GraphParameter.Number number:
                using (ui.PropertyRow(number.Name))
                {
                    ui.NumberField("", number.Value);
                }

                break;

            case GraphParameter.Choice choice:
                using (ui.PropertyRow(choice.Name))
                {
                    ui.Dropdown("", choice.Chosen, choice.Items, cutsStart: true);
                }

                break;

            case GraphParameter.Flag flag:
                BuildFlag(ui, flag);
                break;

            case GraphParameter.Place place:
                BuildPlace(ui, place);
                break;
        }
    }

    private static void BuildRanged(Ui ui, GraphParameter.Ranged ranged)
    {
        // SliderWithField keeps a widened range only while its row is built
        ranged.Min = MathF.Min(ranged.Min, ranged.Value.Value);
        ranged.Max = MathF.Max(ranged.Max, ranged.Value.Value);

        using (ui.PropertyRow(ranged.Name))
        {
            ui.SliderWithField("", ranged.Value, ranged.Min, ranged.Max, ranged.IsWhole);
        }
    }

    private static void BuildFlag(Ui ui, GraphParameter.Flag flag)
    {
        using (ui.WidePropertyRow(flag.Name))
        {
            ui.Checkbox(flag.Name, flag.IsOn, fillsRow: true);

            // A flag that is on already can't signal
            using (ui.Disable(flag.IsOn.Value))
            {
                if (ui.Button("Signal", widestText: WidestButton))
                {
                    flag.Signal();
                }
            }
        }
    }

    private static void BuildPlace(Ui ui, GraphParameter.Place place)
    {
        using (ui.PropertyRow(place.Name))
        {
            ui.Checkbox("Gizmo", place.ShowsGizmo);

            if (ui.Button("Reset", widestText: WidestButton))
            {
                place.Reset();
            }
        }

        if (place.Value != null)
        {
            using (ui.WidePropertyRow(place.Name))
            {
                ui.VectorField(place.Value, count: 3, decimals: 2);
            }
        }
    }
}
