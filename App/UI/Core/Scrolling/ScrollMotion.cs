// Altered version of the scroll animation of Chromium, ported to C#: https://github.com/chromium/chromium/blob/main/cc/animation/scroll_offset_animation_curve.cc
namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Motion of a scroll position to a target, which begins and ends slowly. A new target keeps the current speed.
/// The default value rests at 0.
/// </summary>
internal readonly record struct ScrollMotion
{
    /// <summary>Time of the first control point of the Bezier curve, as a part of <see cref="Length"/>.</summary>
    private const double FirstControlTime = 0.42;

    /// <summary>Time of the second control point, where the curve has reached <see cref="Target"/> already.</summary>
    private const double SecondControlTime = 0.58;

    /// <summary>Length in seconds up to <see cref="ShortDistance"/>.</summary>
    private const double LongestLength = 0.2;

    /// <summary>Length in seconds from <see cref="LongDistance"/> on.</summary>
    private const double ShortestLength = 0.1;

    /// <summary>Distance in pixels at 100% scale.</summary>
    private const double ShortDistance = 120;

    /// <summary>Distance in pixels at 100% scale.</summary>
    private const double LongDistance = 480;

    /// <summary>Distance in pixels at 100% scale below which a position counts as the target.</summary>
    private const double SmallestDistance = 0.01;

    /// <summary>Length in seconds below which the position jumps to the target.</summary>
    private const double SmallestLength = 0.01;

    /// <summary>Largest length as a multiple of the time to the target at the current speed. Without it, a fast motion to a close target would go beyond and come back.</summary>
    private const double LargestSlowdown = 2.5;

    /// <summary>Limit of <see cref="StartSlope"/> in both directions.</summary>
    private const double SteepestSlope = 1000;

    /// <summary>
    /// Length of a motion as a multiple of the time to the target at the wanted speed.
    /// Started again in each frame, the motion settles at that speed, because the curve begins without acceleration.
    /// </summary>
    public const double SteadyLength = 1 / SecondControlTime;

    /// <summary>Position at which the motion ends.</summary>
    public double Target { get; init; }

    private TimeSpan StartTime { get; init; }

    private TimeSpan Length { get; init; }

    /// <summary>Distance to <see cref="Target"/> at <see cref="StartTime"/>, negative for a target before the position.</summary>
    private double StartDistance { get; init; }

    /// <summary>Speed at <see cref="StartTime"/>, as a multiple of <see cref="StartDistance"/> per <see cref="Length"/>. Negative after a turn back.</summary>
    private double StartSlope { get; init; }

    /// <summary>Goes on to another target from the position and with the speed at a time. The motion is shorter for a long distance.</summary>
    /// <param name="target">New value of <see cref="Target"/>.</param>
    /// <param name="time">Time of the frame.</param>
    /// <param name="unitSize">Size of a unit of the position, in pixels at 100% scale.</param>
    public ScrollMotion MoveTo(double target, TimeSpan time, double unitSize)
    {
        var pixels = Math.Abs(target - GetPosition(time)) * unitSize;
        var part = Math.Clamp((pixels - ShortDistance) / (LongDistance - ShortDistance), 0, 1);
        return MoveTo(target, time, unitSize, double.Lerp(LongestLength, ShortestLength, part));
    }

    /// <inheritdoc cref="MoveTo(double, TimeSpan, double)" path="/param"/>
    /// <summary>Goes on to another target from the position and with the speed at a time.</summary>
    /// <param name="length">Length in seconds. A motion that is already fast gets a shorter one.</param>
    public ScrollMotion MoveTo(double target, TimeSpan time, double unitSize, double length)
    {
        if (IsMoving(time) && Math.Abs(target - Target) * unitSize < SmallestDistance)
        {
            // Starting again would make the motion longer
            return this with { Target = target };
        }

        var distance = target - GetPosition(time);

        if (Math.Abs(distance) * unitSize < SmallestDistance)
        {
            return new ScrollMotion { Target = target };
        }

        var speed = GetSpeed(time);
        var isTowardsTarget = speed * distance > 0;

        if (isTowardsTarget)
        {
            length = Math.Min(length, distance / speed * LargestSlowdown);
        }

        if (length < SmallestLength)
        {
            return new ScrollMotion { Target = target };
        }

        return new ScrollMotion
        {
            Target = target,
            StartTime = time,
            Length = TimeSpan.FromSeconds(length),
            StartDistance = distance,
            StartSlope = Math.Clamp(speed * length / distance, -SteepestSlope, SteepestSlope),
        };
    }

    public bool IsMoving(TimeSpan time) => time < StartTime + Length;

    public double GetPosition(TimeSpan time)
    {
        if (!IsMoving(time))
        {
            return Target;
        }

        var progress = GetBezier(FindPlace(time), FirstControlTime * StartSlope, 1);
        return Target - StartDistance * (1 - progress);
    }

    /// <summary>Gets the change of the position per second.</summary>
    private double GetSpeed(TimeSpan time)
    {
        if (!IsMoving(time))
        {
            return 0;
        }

        var place = FindPlace(time);
        var slope = GetBezierSlope(place, FirstControlTime * StartSlope, 1) / GetBezierSlope(place, FirstControlTime, SecondControlTime);
        return slope * StartDistance / Length.TotalSeconds;
    }

    /// <summary>Finds the place on the Bezier curve at a time, from 0 at the start to 1 at the end.</summary>
    private double FindPlace(TimeSpan time)
    {
        var part = (time - StartTime) / Length;
        var place = part;

        // Newton's method, which is exact to far below a pixel after these steps
        for (var i = 0; i < 4; i++)
        {
            var error = GetBezier(place, FirstControlTime, SecondControlTime) - part;
            place -= error / GetBezierSlope(place, FirstControlTime, SecondControlTime);
        }

        return place;
    }

    /// <summary>Gets one coordinate of a cubic Bezier curve from 0 to 1.</summary>
    /// <param name="place">Place on the curve, from 0 to 1.</param>
    /// <param name="first">Coordinate of the first control point.</param>
    /// <param name="second">Coordinate of the second control point.</param>
    private static double GetBezier(double place, double first, double second)
    {
        var rest = 1 - place;
        return 3 * rest * rest * place * first + 3 * rest * place * place * second + place * place * place;
    }

    /// <summary>Gets the change of <see cref="GetBezier"/> per place.</summary>
    private static double GetBezierSlope(double place, double first, double second)
    {
        var rest = 1 - place;
        return 3 * rest * rest * first + 6 * rest * place * (second - first) + 3 * place * place * (1 - second);
    }
}
