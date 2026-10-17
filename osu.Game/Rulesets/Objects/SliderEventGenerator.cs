// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;

namespace osu.Game.Rulesets.Objects
{
    public static class SliderEventGenerator
    {
        /// <summary>
        /// Historically, slider's final tick (aka the place where the slider would receive a final judgement) was offset by -36 ms. Originally this was
        /// done to workaround a technical detail (unimportant), but over the years it has become an expectation of players that you don't need to hold
        /// until the true end of the slider. This very small amount of leniency makes it easier to jump away from fast sliders to the next hit object.
        ///
        /// After discussion on how this should be handled going forward, players have unanimously stated that this lenience should remain in some way.
        /// These days, this is implemented in the drawable implementation of Slider in the osu! ruleset.
        ///
        /// We need to keep the <see cref="SliderEventType.LegacyLastTick"/> *only* for osu!catch conversion, which relies on it to generate tiny ticks
        /// correctly.
        /// </summary>
        public const double TAIL_LENIENCY = -36;

        public static IEnumerable<SliderEventDescriptor> Generate(double startTime, double spanDuration, double velocity, double tickDistance, double totalDistance, int spanCount,
                                                                  CancellationToken cancellationToken = default)
        {
            const double max_length = 100000;
            double length = Math.Min(max_length, totalDistance);
            double clampedTickDistance = Math.Clamp(tickDistance, 0, length);
            double minDistanceFromEnd = velocity * 10;
            double maxD = length - minDistanceFromEnd;
            int ticksPerSpan = (clampedTickDistance > 0 && maxD > 0) ? Math.Max(0, (int)Math.Ceiling(maxD / clampedTickDistance) - 1) : 0;
            int estimatedEvents = 3 + Math.Max(0, spanCount - 1) + spanCount * ticksPerSpan;

            var list = new List<SliderEventDescriptor>(estimatedEvents);
            Generate(list, startTime, spanDuration, velocity, tickDistance, totalDistance, spanCount, cancellationToken);
            return list;
        }

        public static void Generate(List<SliderEventDescriptor> target, double startTime, double spanDuration, double velocity, double tickDistance, double totalDistance, int spanCount,
                                    CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(target);

            // A very lenient maximum length of a slider for ticks to be generated.
            // This exists for edge cases such as /b/1573664 where the beatmap has been edited by the user, and should never be reached in normal usage.
            const double max_length = 100000;

            double length = Math.Min(max_length, totalDistance);
            tickDistance = Math.Clamp(tickDistance, 0, length);

            double minDistanceFromEnd = velocity * 10;
            double maxD = length - minDistanceFromEnd;
            int ticksPerSpan = (tickDistance > 0 && maxD > 0) ? Math.Max(0, (int)Math.Ceiling(maxD / tickDistance) - 1) : 0;
            int estimatedEvents = 3 + Math.Max(0, spanCount - 1) + spanCount * ticksPerSpan;
            target.EnsureCapacity(target.Count + estimatedEvents);

            target.Add(new SliderEventDescriptor
            {
                Type = SliderEventType.Head,
                SpanIndex = 0,
                SpanStartTime = startTime,
                Time = startTime,
                PathProgress = 0,
            });

            for (int span = 0; span < spanCount; span++)
            {
                if (cancellationToken.CanBeCanceled)
                    cancellationToken.ThrowIfCancellationRequested();

                double spanStartTime = startTime + span * spanDuration;
                bool reversed = span % 2 == 1;

                if (tickDistance != 0)
                {
                    if (!reversed)
                    {
                        for (double d = tickDistance; d <= length; d += tickDistance)
                        {
                            if (cancellationToken.CanBeCanceled)
                                cancellationToken.ThrowIfCancellationRequested();

                            if (d >= length - minDistanceFromEnd)
                                break;

                            double pathProgress = d / length;

                            target.Add(new SliderEventDescriptor
                            {
                                Type = SliderEventType.Tick,
                                SpanIndex = span,
                                SpanStartTime = spanStartTime,
                                Time = spanStartTime + pathProgress * spanDuration,
                                PathProgress = pathProgress,
                            });
                        }
                    }
                    else
                    {
                        // For repeat spans, ticks must be returned in reverse-distance order (which corresponds to chronological StartTime order)
                        int tickStartIndex = target.Count;

                        for (double d = tickDistance; d <= length; d += tickDistance)
                        {
                            if (cancellationToken.CanBeCanceled)
                                cancellationToken.ThrowIfCancellationRequested();

                            if (d >= length - minDistanceFromEnd)
                                break;

                            double pathProgress = d / length;

                            target.Add(new SliderEventDescriptor
                            {
                                Type = SliderEventType.Tick,
                                SpanIndex = span,
                                SpanStartTime = spanStartTime,
                                Time = spanStartTime + (1 - pathProgress) * spanDuration,
                                PathProgress = pathProgress,
                            });
                        }

                        int tickCount = target.Count - tickStartIndex;
                        if (tickCount > 1)
                            target.Reverse(tickStartIndex, tickCount);
                    }
                }

                if (span < spanCount - 1)
                {
                    target.Add(new SliderEventDescriptor
                    {
                        Type = SliderEventType.Repeat,
                        SpanIndex = span,
                        SpanStartTime = startTime + span * spanDuration,
                        Time = spanStartTime + spanDuration,
                        PathProgress = (span + 1) % 2,
                    });
                }
            }

            double totalDuration = spanCount * spanDuration;

            // Okay, I'll level with you. I made a mistake. It was 2007.
            // Times were simpler. osu! was but in its infancy and sliders were a new concept.
            // A hack was made, which has unfortunately lived through until this day.
            //
            // This legacy tick is used for some calculations and judgements where audio output is not required.
            // Generally we are keeping this around just for difficulty compatibility.
            // Optimistically we do not want to ever use this for anything user-facing going forwards.

            int finalSpanIndex = spanCount - 1;
            double finalSpanStartTime = startTime + finalSpanIndex * spanDuration;

            // Note that `finalSpanStartTime + spanDuration ≈ startTime + totalDuration`, but we write it like this to match floating point precision
            // of stable.
            //
            // So thinking about this in a saner way, the time of the LegacyLastTick is
            //
            // `slider.StartTime + max(slider.Duration / 2, slider.Duration - 36)`
            //
            // As a slider gets shorter than 72 ms, the leniency offered falls below the 36 ms `TAIL_LENIENCY` constant.
            double legacyLastTickTime = Math.Max(startTime + totalDuration / 2, (finalSpanStartTime + spanDuration) + TAIL_LENIENCY);
            double legacyLastTickProgress = (legacyLastTickTime - finalSpanStartTime) / spanDuration;

            if (spanCount % 2 == 0) legacyLastTickProgress = 1 - legacyLastTickProgress;

            target.Add(new SliderEventDescriptor
            {
                Type = SliderEventType.LegacyLastTick,
                SpanIndex = finalSpanIndex,
                SpanStartTime = finalSpanStartTime,
                Time = legacyLastTickTime,
                PathProgress = legacyLastTickProgress,
            });

            target.Add(new SliderEventDescriptor
            {
                Type = SliderEventType.Tail,
                SpanIndex = finalSpanIndex,
                SpanStartTime = startTime + (spanCount - 1) * spanDuration,
                Time = startTime + totalDuration,
                PathProgress = spanCount % 2,
            });
        }
    }

    /// <summary>
    /// Describes a point in time on a slider given special meaning.
    /// Should be used by rulesets to visualise the slider.
    /// </summary>
    public struct SliderEventDescriptor
    {
        /// <summary>
        /// The type of event.
        /// </summary>
        public SliderEventType Type;

        /// <summary>
        /// The time of this event.
        /// </summary>
        public double Time;

        /// <summary>
        /// The zero-based index of the span. In the case of repeat sliders, this will increase after each <see cref="SliderEventType.Repeat"/>.
        /// </summary>
        public int SpanIndex;

        /// <summary>
        /// The time at which the contained <see cref="SpanIndex"/> begins.
        /// </summary>
        public double SpanStartTime;

        /// <summary>
        /// The progress along the slider's <see cref="SliderPath"/> at which this event occurs.
        /// </summary>
        public double PathProgress;
    }

    public enum SliderEventType
    {
        Tick,

        /// <summary>
        /// Occurs just before the tail. See <see cref="SliderEventGenerator.TAIL_LENIENCY"/>.
        /// Should generally be ignored.
        /// </summary>
        LegacyLastTick,
        Head,
        Tail,
        Repeat
    }
}
