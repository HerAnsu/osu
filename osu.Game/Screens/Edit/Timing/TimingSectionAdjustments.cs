// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Screens.Edit.Timing
{
    public static class TimingSectionAdjustments
    {
        /// <summary>
        /// Returns all objects from <paramref name="beatmap"/> which are affected by the supplied <paramref name="timingControlPoint"/>.
        /// </summary>
        public static List<HitObject> HitObjectsInTimingRange(IBeatmap beatmap, TimingControlPoint timingControlPoint)
        {
            var timingPoints = beatmap.ControlPointInfo.TimingPoints;
            int tpCount = timingPoints.Count;

            // If the first group, we grab all hitobjects prior to the next, if the last group, we grab all remaining hitobjects
            double startTime = tpCount > 0 && timingPoints[0].Time < timingControlPoint.Time ? timingControlPoint.Time : double.MinValue;
            double endTime = double.MaxValue;

            for (int i = 0; i < tpCount; i++)
            {
                if (timingPoints[i].Time > timingControlPoint.Time)
                {
                    endTime = timingPoints[i].Time;
                    break;
                }
            }

            var hitObjects = beatmap.HitObjects;
            int total = hitObjects.Count;
            if (total == 0)
                return new List<HitObject>();

            int startIndex = 0;
            if (startTime != double.MinValue)
            {
                int low = 0;
                int high = total - 1;
                startIndex = total;

                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    if (Precision.AlmostBigger(hitObjects[mid].StartTime, startTime))
                    {
                        startIndex = mid;
                        high = mid - 1;
                    }
                    else
                    {
                        low = mid + 1;
                    }
                }
            }

            var result = new List<HitObject>();

            for (int i = startIndex; i < total; i++)
            {
                var h = hitObjects[i];
                if (!Precision.DefinitelyBigger(endTime, h.StartTime))
                    break;

                result.Add(h);
            }

            return result;
        }

        /// <summary>
        /// Moves all relevant objects after <paramref name="timingControlPoint"/>'s offset has been changed by <paramref name="adjustment"/>.
        /// </summary>
        public static void AdjustHitObjectOffset(IBeatmap beatmap, TimingControlPoint timingControlPoint, double adjustment)
        {
            if (!double.IsFinite(adjustment))
                return;

            foreach (HitObject hitObject in HitObjectsInTimingRange(beatmap, timingControlPoint))
            {
                double newStartTime = hitObject.StartTime + adjustment;
                if (double.IsFinite(newStartTime))
                    hitObject.StartTime = newStartTime;
            }
        }

        /// <summary>
        /// Ensures all relevant objects are still snapped to the same beats after <paramref name="timingControlPoint"/>'s beat length / BPM has been changed.
        /// </summary>
        public static void SetHitObjectBPM(IBeatmap beatmap, TimingControlPoint timingControlPoint, double oldBeatLength)
        {
            if (oldBeatLength <= 0 || !double.IsFinite(oldBeatLength) || timingControlPoint.BeatLength <= 0 || !double.IsFinite(timingControlPoint.BeatLength))
                return;

            foreach (HitObject hitObject in HitObjectsInTimingRange(beatmap, timingControlPoint))
            {
                if (!double.IsFinite(hitObject.StartTime) || !double.IsFinite(timingControlPoint.Time))
                    continue;

                double beat = (hitObject.StartTime - timingControlPoint.Time) / oldBeatLength;
                double newStartTime = (beat * timingControlPoint.BeatLength) + timingControlPoint.Time;

                if (double.IsFinite(newStartTime))
                    hitObject.StartTime = newStartTime;

                if (hitObject is not IHasRepeats && hitObject is IHasDuration hitObjectWithDuration)
                {
                    double newDuration = hitObjectWithDuration.Duration * (timingControlPoint.BeatLength / oldBeatLength);
                    if (double.IsFinite(newDuration) && newDuration >= 0)
                        hitObjectWithDuration.Duration = newDuration;
                }
            }
        }
    }
}
