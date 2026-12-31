using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Configuration;

/// <summary>One value of <see cref="Settings.Config"/> that a control shows and changes. UI thread only.</summary>
/// <param name="read">Callback that reads the value.</param>
/// <param name="change">Callback that returns a copy with another value.</param>
internal sealed class Setting<T>(Func<AppConfig, T> read, Func<AppConfig, T, AppConfig> change) : IValue<T>
{
    /// <summary>Last change passed to <see cref="Settings.Change"/>, or null.</summary>
    private Func<AppConfig, AppConfig>? LastChange;

    public T Value => read(Settings.Config);

    public void Set(T value)
    {
        var previous = LastChange;
        LastChange = config => change(config, value);
        Settings.Change(LastChange, previous);
    }
}
