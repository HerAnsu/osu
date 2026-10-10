// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Util
{
    /// <summary>
    /// Shared utility extension methods for temporal filtering, visible object querying,
    /// and selection combination of <see cref="OsuHitObject"/> instances across mapping tools.
    /// </summary>
    public static class HitObjectTemporalUtils
    {
        private static readonly Comparison<OsuHitObject> start_time_comparison = (a, b) => a.StartTime.CompareTo(b.StartTime);

        /// <summary>
        /// Combines primary and additional selections into a single list without duplicate entries,
        /// preserving original order in O(N + M) time.
        /// </summary>
        public static List<OsuHitObject> CombineSelections(this List<OsuHitObject> primary, List<OsuHitObject> additional)
        {
            var seen = new HashSet<OsuHitObject>(primary);
            var combined = new List<OsuHitObject>(primary);

            for (int i = 0; i < additional.Count; i++)
            {
                var ho = additional[i];
                if (seen.Add(ho))
                    combined.Add(ho);
            }

            return combined;
        }

        /// <summary>
        /// Filters a source list of hit objects to only include those present in the target collection.
        /// </summary>
        public static List<OsuHitObject> FilterContained(this List<OsuHitObject> source, List<OsuHitObject> target)
        {
            if (source.Count == 0 || target.Count == 0)
                return [];

            var targetSet = new HashSet<OsuHitObject>(target);
            var result = new List<OsuHitObject>();
            for (int i = 0; i < source.Count; i++)
            {
                var item = source[i];
                if (targetSet.Contains(item))
                    result.Add(item);
            }
            return result;
        }

        /// <summary>
        /// Extracts all <see cref="OsuHitObject"/> instances from a general hit object collection.
        /// </summary>
        public static List<OsuHitObject> AsOsuHitObjects(this IEnumerable<HitObject>? source)
        {
            var result = new List<OsuHitObject>();
            if (source is null)
                return result;

            if (source is IReadOnlyList<HitObject> readOnlyList)
            {
                for (int i = 0; i < readOnlyList.Count; i++)
                {
                    if (readOnlyList[i] is OsuHitObject osuHo)
                        result.Add(osuHo);
                }
                return result;
            }

            foreach (var ho in source)
            {
                if (ho is OsuHitObject osuHo)
                    result.Add(osuHo);
            }

            return result;
        }

        /// <summary>
        /// Retrieves the most recent hit objects surrounding <paramref name="currentTime"/> within the temporal window.
        /// Prioritizes objects preceding or immediately at the current playhead, falling back to future objects if none precede.
        /// </summary>
        /// <summary>
        /// Retrieves the most recent hit objects surrounding <paramref name="currentTime"/> within the temporal window.
        /// Prioritizes objects preceding or immediately at the current playhead, falling back to future objects if none precede.
        /// </summary>
        public static List<OsuHitObject> GetRecentHitObjects(this List<OsuHitObject> allHitObjects, double currentTime, int count, double maxLifespanMs = 2000.0)
        {
            int total = allHitObjects.Count;
            if (total == 0 || count <= 0)
                return [];

            double minStartTime = currentTime - maxLifespanMs - 30000.0;
            int low = 0;
            int high = total - 1;
            int startIndex = 0;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (allHitObjects[mid].StartTime >= minStartTime)
                {
                    startIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            var precedingCandidates = new List<OsuHitObject>();
            for (int i = startIndex; i < total; i++)
            {
                var h = allHitObjects[i];
                if (h.StartTime > currentTime + 5)
                    break;

                if (h.GetEndTime() >= currentTime - maxLifespanMs)
                    precedingCandidates.Add(h);
            }

            if (precedingCandidates.Count > 0)
            {
                if (precedingCandidates.Count > count)
                    return precedingCandidates.GetRange(precedingCandidates.Count - count, count);

                return precedingCandidates;
            }

            double futureLimit = currentTime + System.Math.Max(maxLifespanMs, 500.0);
            var futureCandidates = new List<OsuHitObject>();

            low = 0;
            high = total - 1;
            int futureStartIndex = total;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (allHitObjects[mid].StartTime >= currentTime)
                {
                    futureStartIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            for (int i = futureStartIndex; i < total; i++)
            {
                var h = allHitObjects[i];
                if (h.StartTime > futureLimit)
                    break;

                futureCandidates.Add(h);
                if (futureCandidates.Count >= count)
                    break;
            }

            return futureCandidates;
        }

        /// <summary>
        /// Retrieves all hit objects actively visible or fading out near <paramref name="currentTime"/>.
        /// </summary>
        public static List<OsuHitObject> GetVisibleHitObjects(this List<OsuHitObject> allHitObjects, double currentTime, double maxLifespanMs = 800.0)
        {
            int total = allHitObjects.Count;
            if (total == 0)
                return [];

            var visible = new List<OsuHitObject>();

            double minStartTime = currentTime - maxLifespanMs - 30000.0;
            int low = 0;
            int high = total - 1;
            int startIndex = 0;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (allHitObjects[mid].StartTime >= minStartTime)
                {
                    startIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            for (int i = startIndex; i < total; i++)
            {
                var ho = allHitObjects[i];
                double preempt = ho.TimePreempt;

                if (ho.StartTime > currentTime + preempt + 50)
                    break;

                if (currentTime >= ho.StartTime - preempt && currentTime <= ho.GetEndTime() + maxLifespanMs)
                    visible.Add(ho);
            }

            return visible;
        }

        /// <summary>
        /// Returns the span encompassing start and end time of all given hit objects.
        /// </summary>
        public static (double StartTime, double EndTime) GetTimeSpan(this IEnumerable<HitObject> objects)
        {
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;

            foreach (var h in objects)
            {
                if (h.StartTime < min) min = h.StartTime;
                double end = h.GetEndTime();
                if (end > max) max = end;
            }

            return (double.IsInfinity(min) ? 0 : min, double.IsInfinity(max) ? 0 : max);
        }

        /// <summary>
        /// Checks whether the time span of the given objects falls within the designated active window of <paramref name="currentTime"/>.
        /// </summary>
        public static bool IsWithinTimeWindow(this List<OsuHitObject> objects, double currentTime, double windowBefore, double windowAfter)
        {
            if (objects.Count == 0)
                return false;

            double minTime = double.PositiveInfinity;
            double maxTime = double.NegativeInfinity;

            for (int i = 0; i < objects.Count; i++)
            {
                var h = objects[i];
                if (h.StartTime < minTime) minTime = h.StartTime;
                double endTime = h.GetEndTime();
                if (endTime > maxTime) maxTime = endTime;
            }

            return currentTime >= minTime - windowBefore && currentTime <= maxTime + windowAfter;
        }
    }
}
