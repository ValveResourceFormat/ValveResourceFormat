using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Number fields of the same width beside each other, one for each component of a vector.</summary>
public static class VectorFieldControl
{
    /// <summary>Names of the fields for tooltips and automation.</summary>
    private static readonly string[] ComponentNames = ["X", "Y", "Z", "W"];

    /// <summary>Row of the fields, which automation can set together.</summary>
    private sealed class State : Control
    {
        public static readonly LayoutStyle Style = new() { Arrangement = Arrangement.Row, Width = Sizing.Grow, Gap = Theme.SmallSpacing };

        /// <summary>Fields of the current build, from left to right.</summary>
        public List<NumberFieldControl.State> Fields { get; } = [];

        /// <summary>Numbers of the fields, separated by spaces.</summary>
        public override string Value => string.Join(' ', Fields.ConvertAll(static component => component.Number.Value.ToString(CultureInfo.InvariantCulture)));

        /// <summary>Sets all fields to the numbers in a text, separated by spaces. The view gets one change.</summary>
        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            var numbers = value?.Split(' ') ?? [];
            var areNumbers = Array.TrueForAll(numbers, static number => EditedNumber.TryParse(number, isWhole: false, out _));

            if (action != ControlAction.Set || numbers.Length != Fields.Count || !areNumbers)
            {
                return false;
            }

            for (var i = 0; i < numbers.Length; i++)
            {
                Fields[i].OnAction(ui, action, numbers[i]);
            }

            return true;
        }

        public override void ClearResult()
        {
            foreach (var field in Fields)
            {
                field.ClearResult();
            }
        }
    }

    /// <summary>Shows a vector, whose fields take any number and share the free width.</summary>
    /// <param name="ui">Builder of the content. In a row that has a name.</param>
    /// <param name="value">Vector, replaced after each change by the user. Components without a field stay as they are.</param>
    /// <param name="count">Number of components with a field, from 1 to 4.</param>
    /// <param name="decimals">Largest number of decimal places that the fields show.</param>
    /// <returns>Whether the user changed a component.</returns>
    public static bool VectorField(this Ui ui, ref Vector4 value, int count, int decimals = 3, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var vector = ui.Add<State>(Role.Vector, string.Empty, file, line, State.Style);
        vector.Fields.Clear();
        var isChanged = false;

        using (ui.Enter(vector, file, line))
        {
            for (var i = 0; i < count; i++)
            {
                using (ui.Item(ComponentNames[i], file, line))
                {
                    var component = value[i];

                    // Four fields in half of a sidebar have space for few digits
                    var field = NumberFieldControl.AddWithoutLimits(ui, ComponentNames[i], decimals, file, line, spaceBesideText: Theme.SmallSpacing);
                    vector.Fields.Add(field);

                    if (field.Number.Update(ref component, field.IsHeld))
                    {
                        value[i] = component;
                        isChanged = true;
                    }

                    field.Show(ui);
                }
            }
        }

        return isChanged;
    }

    /// <inheritdoc cref="VectorField(Ui, ref Vector4, int, int, string, int)"/>
    public static void VectorField(this Ui ui, IValue<Vector4> value, int count, int decimals = 3, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var vector = value.Value;

        if (ui.VectorField(ref vector, count, decimals, file, line))
        {
            value.Set(vector);
        }
    }
}
