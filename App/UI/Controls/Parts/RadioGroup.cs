using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Choices of which one is on, which have the focus as one control. The arrow keys choose at once.</summary>
internal class RadioGroup : ChoiceGroup<RadioButton>
{
    public override string? Value => Parts[SelectedIndex].Name;

    public override bool HasRows => true;

    /// <summary>Gets the choice before or after the one that is on, and stops at both ends.</summary>
    protected override int? GetTarget(Key key) => key switch
    {
        Key.Up or Key.Left => Math.Max(SelectedIndex - 1, 0),
        Key.Down or Key.Right => Math.Min(SelectedIndex + 1, Parts.Count - 1),
        _ => null,
    };

    public override RowEntry DescribeRow(int row)
    {
        var button = Parts[row];
        var visible = Rectangle.Intersect(button.Place, button.Clip);

        return new RowEntry(row, button.Name)
        {
            IsSelected = button.IsSelected,
            Bounds = visible.HasArea() ? visible : null,
        };
    }

    public override bool OnRowAction(Ui ui, ControlAction action, int row)
    {
        if (action != ControlAction.Select)
        {
            return false;
        }

        Target = row;
        return true;
    }

    /// <summary>Chooses by the text, whatever the case.</summary>
    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        var index = Parts.FindIndex(part => part.Name.Equals(value, StringComparison.OrdinalIgnoreCase));

        if (action != ControlAction.Set || index < 0)
        {
            return false;
        }

        Target = index;
        return true;
    }

    /// <summary>Adds a button for each choice, inside of the group.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="selected">Index of the choice that is on, replaced after each other choice of the user.</param>
    /// <param name="texts">Text of each choice, at least one and all different.</param>
    /// <param name="style">Layout options of a button.</param>
    /// <param name="file">Source file of the view that builds the group.</param>
    /// <param name="line">Line of the view that builds the group.</param>
    /// <returns>Whether the user chose another one.</returns>
    public bool AddButtons<TButton>(Ui ui, ref int selected, IReadOnlyList<string> texts, in LayoutStyle style, string file, int line) where TButton : RadioButton, new()
    {
        var chosen = Target ?? selected;

        Total = texts.Count;
        Parts.Clear();

        using (ui.Enter(this, file, line))
        {
            for (var i = 0; i < texts.Count; i++)
            {
                var button = AddButton<TButton>(ui, texts[i], style, file, line);

                button.IsSelected = i == selected;
                button.Position = i + 1;
                button.Total = texts.Count;
                button.FixedLook = FixedLook;
                Parts.Add(button);

                if (button.IsClicked)
                {
                    chosen = i;
                }
            }
        }

        var isChanged = chosen != selected;
        selected = chosen;
        return isChanged;
    }

    private static TButton AddButton<TButton>(Ui ui, string text, in LayoutStyle style, string file, int line) where TButton : RadioButton, new()
    {
        using (ui.Item(text, file, line))
        {
            var button = ui.Add<TButton>(Role.RadioButton, text, file, line, style);

            using (ui.Enter(button, file, line))
            {
                button.Build(ui, file, line);
            }

            return button;
        }
    }
}
