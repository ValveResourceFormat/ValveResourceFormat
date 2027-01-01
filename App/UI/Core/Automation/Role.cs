using System.Text.Json.Serialization;

namespace ValveResourceFormat.UI.Core;

/// <summary>Kind of a control, for automation and screen readers.</summary>
public enum Role
{
    TitleBar,
    Viewport,
    Dialog,

    /// <summary>Part of a control that only arranges other controls.</summary>
    Group,

    [JsonStringEnumMemberName("text")]
    Label,

    Icon,
    Button,

    /// <summary>Button that switches between on and off.</summary>
    Toggle,

    Link,

    [JsonStringEnumMemberName("textbox")]
    TextField,

    [JsonStringEnumMemberName("number")]
    NumberField,

    /// <summary>Row with a <see cref="NumberField"/> for each component, which can be set together.</summary>
    Vector,

    Slider,
    Checkbox,

    /// <summary>Several <see cref="RadioButton"/> controls, of which one is selected.</summary>
    [JsonStringEnumMemberName("radiogroup")]
    RadioGroup,

    [JsonStringEnumMemberName("radio")]
    RadioButton,

    Dropdown,

    /// <summary>List of texts, such as the open list of a <see cref="Dropdown"/>.</summary>
    [JsonStringEnumMemberName("listbox")]
    ListBox,

    /// <summary>Bar with several <see cref="Tab"/> controls.</summary>
    [JsonStringEnumMemberName("tablist")]
    TabList,

    Tab,

    /// <summary>Row of <see cref="MenuItem"/> controls, some of which open a <see cref="Menu"/>.</summary>
    [JsonStringEnumMemberName("menubar")]
    MenuBar,

    Menu,

    [JsonStringEnumMemberName("menuitem")]
    MenuItem,

    ScrollArea,
    Tree,

    /// <summary>List with several columns below a <see cref="ColumnHeader"/> for each.</summary>
    Table,

    /// <summary>Title of a column, which sorts the rows of the table.</summary>
    ColumnHeader,

    /// <summary>Rows of cells that can't be edited, such as the bytes of a file.</summary>
    Grid,

    /// <summary>Line between two sides that can be dragged to change their width.</summary>
    Separator,

    [JsonStringEnumMemberName("progressbar")]
    ProgressBar,
}
