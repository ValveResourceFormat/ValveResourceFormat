namespace ValveResourceFormat.UI.Controls;

/// <summary>Kind of the control in a row of settings, which decides the width.</summary>
public enum SettingKind
{
    /// <summary>Number field or slider.</summary>
    Field,

    /// <summary>Switcher or button, which goes below the name in a narrow row.</summary>
    Buttons,

    /// <summary>Text that only shows.</summary>
    Text,
}
