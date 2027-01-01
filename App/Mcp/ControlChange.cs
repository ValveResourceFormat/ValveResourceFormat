#if DEBUG
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Change of one control for the tool <c>set_controls</c>, as the caller writes it.</summary>
/// <param name="Name">Name of the control, whatever the case.</param>
/// <param name="Group">Title of the group around the control, or null for any.</param>
/// <param name="Item">Text or path of the item in a list or tree, or null.</param>
/// <param name="Value">New value, or null for a button.</param>
internal sealed record ControlChange(string Name, string? Group = null, string? Item = null, JsonNode? Value = null)
{
    /// <summary>Finds the control, and checks that a user could change it.</summary>
    /// <exception cref="ArgumentException">No single control fits, or a user could not change it.</exception>
    public ControlEntry FindIn(List<ControlEntry> controls)
    {
        if (string.IsNullOrEmpty(Name))
        {
            throw new ArgumentException("Every change needs a control 'name'.");
        }

        var matches = ControlFinder.GetMatches(controls, Name, Group);

        // A hidden control with the same name does not count
        if (matches.Count > 1 && matches.FindAll(static match => !match.IsHidden) is [var visible])
        {
            matches = [visible];
        }

        if (matches is not [var control])
        {
            throw new ArgumentException($"'{Name}' is in more than one group: {string.Join(", ", matches.Select(static match => SidebarWindow.GetGroup(match) ?? ControlFinder.NoGroup))}. Pass 'group'.");
        }

        ControlFinder.ThrowIfUnusable(control, Name);
        return control;
    }

    /// <summary>Changes the control.</summary>
    /// <param name="sidebar">Window with the control.</param>
    /// <param name="control">Control from <see cref="FindIn"/>.</param>
    /// <exception cref="ToolException">The control has no such item, or can't be changed.</exception>
    /// <exception cref="ArgumentException">The control can't have such a value.</exception>
    public void Apply(SidebarWindow sidebar, ControlEntry control)
    {
        switch (control.Role)
        {
            case Role.Checkbox:
                sidebar.Act(control, ControlAction.Set, ReadState());
                break;

            case Role.Toggle:
                if (control.IsSelected != Read<bool>("true or false"))
                {
                    sidebar.Act(control, ControlAction.Press);
                }

                break;

            case Role.ListBox:
                SetListItem(sidebar, control);
                break;

            case Role.Tree:
                SetTreeItem(sidebar, control);
                break;

            case Role.Dropdown or Role.RadioGroup:
                Choose(sidebar, control);
                break;

            case Role.Slider:
                sidebar.Act(control, ControlAction.Set, Format(Read<float>("a number from 0 to 1")));
                break;

            case Role.NumberField:
                sidebar.Act(control, ControlAction.Set, ReadNumber(control));
                break;

            case Role.Vector:
                sidebar.Act(control, ControlAction.Set, ReadVector(control));
                break;

            case Role.Button:
                sidebar.Act(control, ControlAction.Press);
                break;

            default:
                throw new ToolException($"'{Name}' is read-only text.");
        }
    }

    private void SetListItem(SidebarWindow sidebar, ControlEntry control)
    {
        if (Item == null)
        {
            throw new ArgumentException($"Pass the 'item' of '{Name}' to change.");
        }

        var paths = control.ItemStates!.Select(static state => state.Path);
        var path = paths.FirstOrDefault(path => path.Equals(Item, StringComparison.OrdinalIgnoreCase))
            ?? throw new ToolException($"'{Name}' has no item '{Item}'.");

        sidebar.Act(control, ControlAction.Set, ReadState(), path: path);
    }

    private void SetTreeItem(SidebarWindow sidebar, ControlEntry control)
    {
        if (Item == null)
        {
            throw new ArgumentException($"Pass the path of the 'item' of '{Name}' to change.");
        }

        if (!sidebar.Act(control, ControlAction.Set, ReadState(), path: Item))
        {
            var paths = string.Join(", ", control.ItemStates!.Select(static state => state.Path));
            throw new ToolException($"'{Name}' has no item '{Item}'. Its items are: {paths}.");
        }
    }

    /// <summary>Chooses an item of a dropdown, or one of several radio buttons, by text or index. A header can't be chosen.</summary>
    private void Choose(SidebarWindow sidebar, ControlEntry control)
    {
        if (Value?.GetValueKind() == JsonValueKind.Number)
        {
            var index = Read<int>("an index");

            if (index < 0 || !sidebar.Act(control, ControlAction.Select, row: index))
            {
                throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"'{Name}' has no item at index {index}."));
            }

            return;
        }

        var text = Read<string>("an item or its index");

        if (!sidebar.Act(control, ControlAction.Set, text))
        {
            throw new ToolException($"'{Name}' has no item '{text}'.");
        }
    }

    private string ReadState() => Read<bool>("true or false") ? "true" : "false";

    private string ReadNumber(ControlEntry control)
    {
        // A field beside a slider for whole numbers has no limits, and rounds any number
        if (control.Number is { IsWhole: true, HasLimits: true })
        {
            return Read<int>("an integer").ToString(CultureInfo.InvariantCulture);
        }

        return Format(Read<float>("a number"));
    }

    private string ReadVector(ControlEntry control)
    {
        var count = control.Value!.Split(' ').Length;
        var expected = string.Create(CultureInfo.InvariantCulture, $"an array of {count} numbers");
        var values = Read<float[]>(expected);

        if (values.Length != count)
        {
            throw CreateValueError(expected);
        }

        return string.Join(' ', values.Select(Format));
    }

    private static string Format(float number) => number.ToString(CultureInfo.InvariantCulture);

    private T Read<T>(string expected)
    {
        try
        {
            return (Value ?? throw new JsonException()).Deserialize<T>(McpJson.Options) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw CreateValueError(expected);
        }
    }

    private ArgumentException CreateValueError(string expected) => new($"'value' must be {expected} for '{Name}'.");
}
#endif
