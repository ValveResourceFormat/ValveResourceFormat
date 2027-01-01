using System.Diagnostics.CodeAnalysis;

namespace ValveResourceFormat.UI.Core;

/// <summary>Value that the view doesn't own, such as a setting. Controls call <see cref="Set"/> only for a change by the user.</summary>
public interface IValue<T>
{
    T Value { get; }

    /// <summary>Whether <see cref="Value"/> is a choice of the user that the owner hasn't applied yet, and can still limit.</summary>
    bool IsPending => false;

    /// <summary>Changes the value after an input of the user.</summary>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Only a keyword in Visual Basic")]
    void Set(T value);

    /// <summary>Reports the start and the end of a drag, also when the value stays the same.</summary>
    void SetHeld(bool isHeld)
    {
    }
}
