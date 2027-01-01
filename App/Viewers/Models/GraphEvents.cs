using System.Diagnostics;
using System.Linq;
using ValveResourceFormat.Animation;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Events of the last update of an animation graph, and those before for a moment longer. Viewer thread only.</summary>
internal sealed class GraphEvents
{
    /// <summary>Largest number of <see cref="Lines"/>.</summary>
    public const int LineCount = 8;

    /// <summary>Time that an event stays after the last update that sampled it. Most events last one update.</summary>
    private static readonly TimeSpan LingerTime = TimeSpan.FromSeconds(1.5);

    private static readonly ListLine[] NoEvents = [new("No events", IsSoft: true)];

    /// <summary>Event with the line that shows, and the time of the last update with the event.</summary>
    /// <param name="sampled">Event from the first update that sampled it.</param>
    private sealed class RecentEvent(SampledEvent sampled)
    {
        public SampledEvent Sampled { get; } = sampled;

        /// <summary>Line of the event, which is soft once the last update no longer has the event.</summary>
        public ListLine Line { get; set; } = CreateLine(sampled);

        /// <summary>Timestamp of the last update with the event.</summary>
        public long LastSeen { get; set; }
    }

    private readonly List<RecentEvent> Recent = [];

    /// <summary>Line for each event from old to new, or "No events". The last line can count the rest. Another array after each change.</summary>
    public ListLine[] Lines { get; private set; } = NoEvents;

    /// <summary>Follows the graph. Call after each frame, also while the graph is paused.</summary>
    /// <param name="events">Events of the last update of the graph.</param>
    /// <param name="now">Timestamp of <see cref="Stopwatch"/>.</param>
    public void Update(SampledEventsBuffer events, long now)
    {
        var hasChanged = false;

        for (var i = 0; i < events.Count; i++)
        {
            var sampled = events[i];
            var recent = Find(sampled);

            if (recent == null)
            {
                recent = new RecentEvent(sampled);
                Recent.Add(recent);
                hasChanged = true;
            }

            recent.LastSeen = now;
        }

        for (var i = Recent.Count - 1; i >= 0; i--)
        {
            var recent = Recent[i];
            var isOver = recent.LastSeen != now;

            if (Stopwatch.GetElapsedTime(recent.LastSeen, now) > LingerTime)
            {
                Recent.RemoveAt(i);
                hasChanged = true;
            }
            else if (recent.Line.IsSoft != isOver)
            {
                recent.Line = recent.Line with { IsSoft = isOver };
                hasChanged = true;
            }
        }

        if (hasChanged)
        {
            Lines = CreateLines();
        }
    }

    /// <summary>Finds the same event from the same clip or state, which several branches of a graph can sample.</summary>
    private RecentEvent? Find(in SampledEvent sampled)
    {
        foreach (var recent in Recent)
        {
            var other = recent.Sampled;

            if (other.IsGraphEvent == sampled.IsGraphEvent
                && other.GraphEventType == sampled.GraphEventType
                && other.ID == sampled.ID
                && other.AnimEvent == sampled.AnimEvent)
            {
                return recent;
            }
        }

        return null;
    }

    private ListLine[] CreateLines()
    {
        if (Recent.Count == 0)
        {
            return NoEvents;
        }

        var lines = Recent.Select(static recent => recent.Line);

        if (Recent.Count <= LineCount)
        {
            return [.. lines];
        }

        var shownCount = LineCount - 1;
        return [.. lines.Take(shownCount), new ListLine($"+{Recent.Count - shownCount} more", IsSoft: true)];
    }

    private static ListLine CreateLine(in SampledEvent sampled)
    {
        if (sampled.AnimEvent is not { } animEvent)
        {
            return new ListLine(sampled.ID.Name, sampled.GraphEventType.ToString());
        }

        var name = animEvent switch
        {
            SoundEvent sound => sound.Name,
            ParticleEvent particle => particle.ParticleSystem,
            LegacyEvent legacy => legacy.AnimEventClassName,
            _ => sampled.ID.Name,
        };

        // CNmSoundEvent reads as Sound
        var kind = animEvent.ClassName
            .Replace("CNm", string.Empty, StringComparison.Ordinal)
            .Replace("Event", string.Empty, StringComparison.Ordinal);

        return new ListLine(name, kind);
    }
}
