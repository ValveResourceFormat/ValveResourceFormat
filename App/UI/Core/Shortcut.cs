namespace ValveResourceFormat.UI.Core;

/// <summary>Key with exactly the given modifiers, for <see cref="Ui.Shortcut"/>.</summary>
public readonly record struct Shortcut(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    /// <summary>Gets the text that a menu shows, such as "Ctrl+O".</summary>
    public override string ToString()
    {
        var text = Key.ToString();

        if (Alt)
        {
            text = "Alt+" + text;
        }

        if (Shift)
        {
            text = "Shift+" + text;
        }

        return Ctrl ? "Ctrl+" + text : text;
    }
}
