using System.Text.Json.Serialization;

namespace Source2Viewer.UI.Core;

/// <summary>Kind of a control, for automation and screen readers.</summary>
public enum Role
{
    TitleBar,
    Viewport,

    [JsonStringEnumMemberName("text")]
    Label,

    Button,

    [JsonStringEnumMemberName("textbox")]
    TextField,

    /// <summary>Bar with several <see cref="Tab"/> controls.</summary>
    [JsonStringEnumMemberName("tablist")]
    TabList,

    Tab,
}
