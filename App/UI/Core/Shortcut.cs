namespace Source2Viewer.UI.Core;

/// <summary>Key with exactly the given modifiers, for <see cref="Ui.Shortcut"/>.</summary>
public readonly record struct Shortcut(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false);
