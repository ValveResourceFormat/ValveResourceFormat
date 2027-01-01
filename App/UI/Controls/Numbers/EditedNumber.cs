using System.Globalization;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Number of a field or slider, with the limits, the steps and the drag of the user.</summary>
internal sealed class EditedNumber
{
    /// <summary>Distance between two numbers that the user can set, counted from 0, or null for any number.</summary>
    private double? Step;

    /// <summary>Distance between two numbers that a drag can choose, counted from 0.</summary>
    public double DragStep { get; private set; }

    /// <summary>Change by a key or a notch of the wheel.</summary>
    public double KeyStep { get; private set; }

    /// <summary>Whether the user can only set the numbers from <see cref="Smallest"/> to <see cref="Largest"/>, or else any <see cref="float"/>.</summary>
    public bool HasLimits => Largest < float.MaxValue;

    /// <summary>Value at the start of the drag, or null without a drag.</summary>
    private double? DragStart;

    /// <summary><see cref="IValue{T}.SetHeld"/> of the owner that knows of the drag, or null.</summary>
    private Action<bool>? ReportHeld;

    public double Smallest { get; private set; }

    public double Largest { get; private set; }

    /// <summary>Current number, including a choice of the user that the view doesn't have yet.</summary>
    public double Value { get; private set; }

    /// <summary>Whether the user changed the value. True only in the build with that input.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Whether the user drags the number. New values of the view are ignored meanwhile.</summary>
    public bool IsDragged => DragStart != null;

    /// <summary>Sets the limits and steps, which never change <see cref="Value"/>.</summary>
    /// <param name="smallest">Lowest number that the user can set.</param>
    /// <param name="largest">Highest number that the user can set.</param>
    /// <param name="step">Distance between two numbers that the user can set, or null for any number. A drag then goes in steps of 1, 0.1 or 0.01.</param>
    /// <param name="keyStep">Change by a key or a notch of the wheel, or null for the step of a drag.</param>
    public void SetRange(double smallest, double largest, double? step = null, double? keyStep = null)
    {
        Smallest = smallest;
        Largest = largest;
        Step = step;
        DragStep = step ?? GetUsualStep(largest - smallest);
        KeyStep = keyStep ?? DragStep;
    }

    /// <summary>Sets the steps, and lets the user set any number.</summary>
    /// <param name="step">Distance between two numbers that the user can set, or null for any number.</param>
    /// <param name="dragStep">Distance between two numbers that a drag can choose.</param>
    /// <param name="keyStep">Change by a key or a notch of the wheel.</param>
    public void SetSteps(double? step, double dragStep, double keyStep)
    {
        Smallest = float.MinValue;
        Largest = float.MaxValue;
        Step = step;
        DragStep = dragStep;
        KeyStep = keyStep;
    }

    /// <summary>Gets the largest of 1, 0.1 and 0.01 that is at most a hundredth of the range.</summary>
    private static double GetUsualStep(double range) => range switch
    {
        >= 100 => 1,
        >= 10 => 0.1,
        _ => 0.01,
    };

    /// <summary>Changes the value to the closest step inside of the limits.</summary>
    public void Choose(double value)
    {
        if (Step is { } step)
        {
            value = RoundToStep(value, step);
        }

        Change(Math.Clamp(value, Smallest, Largest));
    }

    /// <summary>Changes the value to the closest step of a drag inside of the limits.</summary>
    public void DragTo(double value) => Change(Math.Clamp(RoundToStep(value, DragStep), Smallest, Largest));

    private static double RoundToStep(double value, double step) => Math.Round(value / step) * step;

    /// <summary>Changes the value by steps of a key, negative for down.</summary>
    public void Move(int steps) => Choose(Value + steps * KeyStep);

    private void Change(double value)
    {
        IsChanged |= !value.Equals(Value);
        Value = value;
    }

    public void BeginDrag() => DragStart = Value;

    public void EndDrag() => DragStart = null;

    /// <summary>Drags to a distance from the start value. 0 restores the start value without rounding.</summary>
    public void DragBy(double distance)
    {
        if (distance == 0)
        {
            Change(DragStart!.Value);
        }
        else
        {
            DragTo(DragStart!.Value + distance);
        }
    }

    /// <summary>Ends the drag, and restores the value from before.</summary>
    public void CancelDrag()
    {
        Change(DragStart!.Value);
        EndDrag();
    }

    /// <summary>Resets the result, and ends a drag for the owner when the view has left out the control since.</summary>
    public void ClearResult()
    {
        IsChanged = false;
        ReportEnd();
    }

    /// <summary>Writes a change of the user to the value of the view, or else reads that value. Call in each build.</summary>
    /// <param name="value">Value of the view.</param>
    /// <param name="isHeld">Whether a mouse button is still held on the control.</param>
    /// <returns>Whether the user changed the value.</returns>
    public bool Update<T>(ref T value, bool isHeld) where T : struct, INumber<T>
    {
        var chosen = T.CreateTruncating(Value);
        var isChanged = IsChanged && chosen != value;

        if (isChanged)
        {
            value = chosen;
        }

        Follow(ToDouble(value), isHeld);
        return isChanged;
    }

    /// <summary>Takes the value of the view, unless the user drags another one.</summary>
    private void Follow(double value, bool isHeld)
    {
        if (!isHeld)
        {
            EndDrag();
        }

        if (!IsDragged)
        {
            Value = value;
        }
    }

    /// <summary>Converts through the shortest text, because a cast turns 64.1 into 64.0999985.</summary>
    private static double ToDouble<T>(T value) where T : struct, INumber<T>
    {
        Span<char> text = stackalloc char[32];
        value.TryFormat(text, out var length, format: default, CultureInfo.InvariantCulture);
        return double.Parse(text[..length], CultureInfo.InvariantCulture);
    }

    /// <summary>Reads the value of the owner, and passes on a change and the start or end of a drag. Call in each build.</summary>
    /// <param name="owner">Owner of the value.</param>
    /// <param name="isHeld">Whether a mouse button is still held on the control.</param>
    public void Update<T>(IValue<T> owner, bool isHeld) where T : struct, INumber<T>
    {
        // Before the update, which ends the drag of automation in the same build
        if (IsDragged && ReportHeld == null)
        {
            ReportHeld = owner.SetHeld;
            ReportHeld(true);
        }

        var value = owner.Value;
        var isChanged = Update(ref value, isHeld);

        if (isChanged)
        {
            owner.Set(value);
        }

        ReportEnd();
    }

    /// <summary>Tells the owner about the end of the drag, unless the drag goes on or the owner knows already.</summary>
    private void ReportEnd()
    {
        if (!IsDragged)
        {
            ReportHeld?.Invoke(false);
            ReportHeld = null;
        }
    }

    /// <summary>Reads a number that the user or automation has written. A comma counts as the decimal point.</summary>
    /// <param name="text">Text of the number.</param>
    /// <param name="isWhole">Whether only whole numbers count.</param>
    /// <param name="value">Number, or 0 when the text is none.</param>
    /// <returns>False for any other text, and for a number with decimal places that is too large for the view.</returns>
    public static bool TryParse(string? text, bool isWhole, out double value)
    {
        if (isWhole)
        {
            // Of any length, because the limits also apply to a number beyond int
            var isInteger = BigInteger.TryParse(text, CultureInfo.InvariantCulture, out var integer);
            value = (double)integer;
            return isInteger;
        }

        var isNumber = double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return isNumber && float.IsFinite((float)value);
    }
}
