using System.Text.Json.Serialization;

namespace ValveResourceFormat.UI.Core;

/// <summary>Kind of a control, for automation and screen readers.</summary>
public enum Role
{
    TitleBar,
    Viewport,

    [JsonStringEnumMemberName("text")]
    Label,

    Icon,
    Button,

    [JsonStringEnumMemberName("textbox")]
    TextField,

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
}
