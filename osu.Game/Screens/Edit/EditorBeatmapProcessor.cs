// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Screens.Edit
{
    public class EditorBeatmapProcessor : IBeatmapProcessor
    {
        public EditorBeatmap Beatmap { get; }

        IBeatmap IBeatmapProcessor.Beatmap => Beatmap;

        private readonly IBeatmapProcessor? rulesetBeatmapProcessor;

        /// <summary>
        /// Kept for the purposes of reducing redundant regeneration of automatic breaks.
        /// </summary>
        private readonly List<(double startWithPreempt, double endTime)> objectDurationCache = new List<(double, double)>();
        private readonly List<double> breakEndsCache = new List<double>();

        public EditorBeatmapProcessor(EditorBeatmap beatmap, Ruleset ruleset)
        {
            Beatmap = beatmap;
            rulesetBeatmapProcessor = ruleset.CreateBeatmapProcessor(beatmap);
        }

        public void PreProcess()
        {
            rulesetBeatmapProcessor?.PreProcess();
        }

        public void PostProcess()
        {
            rulesetBeatmapProcessor?.PostProcess();

            autoGenerateBreaks();
            ensureNewComboAfterBreaks();
        }

        private void autoGenerateBreaks()
        {
            var hitObjects = Beatmap.HitObjects;
            int count = hitObjects.Count;

            bool changed = count != objectDurationCache.Count;

            if (!changed)
            {
                for (int i = 0; i < count; i++)
                {
                    var ho = hitObjects[i];
                    double start = ho.StartTime - ((ho as IHasTimePreempt)?.TimePreempt ?? 0);
                    double end = ho.GetEndTime();

                    if (objectDurationCache[i] != (start, end))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed)
                return;

            objectDurationCache.Clear();
            if (objectDurationCache.Capacity < count)
                objectDurationCache.Capacity = count;

            for (int i = 0; i < count; i++)
            {
                var ho = hitObjects[i];
                double start = ho.StartTime - ((ho as IHasTimePreempt)?.TimePreempt ?? 0);
                double end = ho.GetEndTime();
                objectDurationCache.Add((start, end));
            }

            Beatmap.Breaks.RemoveAll(b => b is not ManualBreakPeriod);

            if (Beatmap.Breaks.Count > 0)
            {
                double firstStartTime = count > 0 ? hitObjects[0].StartTime : double.PositiveInfinity;
                double lastEndTime = count > 0 ? Beatmap.GetLastObjectTime() : double.NegativeInfinity;

                for (int i = Beatmap.Breaks.Count - 1; i >= 0; i--)
                {
                    var manualBreak = Beatmap.Breaks[i];
                    if (manualBreak.EndTime <= firstStartTime
                        || manualBreak.StartTime >= lastEndTime
                        || anyHitObjectIntersects(hitObjects, manualBreak))
                    {
                        Beatmap.Breaks.RemoveAt(i);
                    }
                }
            }

            double currentMaxEndTime = double.MinValue;

            for (int i = 1; i < count; ++i)
            {
                var previousObject = hitObjects[i - 1];
                var nextObject = hitObjects[i];

                // Keep track of the maximum end time encountered thus far.
                // This handles cases like osu!mania's hold notes, which could have concurrent other objects after their start time.
                // Note that we're relying on the implicit assumption that objects are sorted by start time,
                // which is why similar tracking is not done for start time.
                currentMaxEndTime = Math.Max(currentMaxEndTime, previousObject.GetEndTime());

                if (nextObject.StartTime - currentMaxEndTime < BreakPeriod.MIN_GAP_DURATION)
                    continue;

                double breakStartTime = currentMaxEndTime + BreakPeriod.GAP_BEFORE_BREAK;

                double breakEndTime = nextObject.StartTime;

                if (nextObject is IHasTimePreempt hasTimePreempt)
                    breakEndTime -= hasTimePreempt.TimePreempt;
                else
                {
                    double beatLength = Beatmap.ControlPointInfo.TimingPointAt(nextObject.StartTime).BeatLength;
                    double safeBeatLength = beatLength > 0 && double.IsFinite(beatLength) ? beatLength : 500;
                    breakEndTime -= Math.Max(BreakPeriod.GAP_AFTER_BREAK, safeBeatLength * 2);
                }

                if (breakEndTime - breakStartTime < BreakPeriod.MIN_BREAK_DURATION)
                    continue;

                var breakPeriod = new BreakPeriod(breakStartTime, breakEndTime);

                if (hasIntersectingBreak(Beatmap.Breaks, breakPeriod))
                    continue;

                Beatmap.Breaks.Add(breakPeriod);
            }
        }

        private static bool anyHitObjectIntersects(IReadOnlyList<HitObject> hitObjects, BreakPeriod breakPeriod)
        {
            for (int i = 0; i < hitObjects.Count; i++)
            {
                var ho = hitObjects[i];
                if (ho.StartTime > breakPeriod.EndTime)
                    break;

                if (ho.GetEndTime() >= breakPeriod.StartTime)
                    return true;
            }

            return false;
        }

        private static bool hasIntersectingBreak(IList<BreakPeriod> breaks, BreakPeriod breakPeriod)
        {
            for (int i = 0; i < breaks.Count; i++)
            {
                if (breaks[i].Intersects(breakPeriod))
                    return true;
            }

            return false;
        }

        private void ensureNewComboAfterBreaks()
        {
            var breaks = Beatmap.Breaks;
            if (breaks.Count == 0)
                return;

            breakEndsCache.Clear();
            for (int i = 0; i < breaks.Count; i++)
                breakEndsCache.Add(breaks[i].EndTime);

            breakEndsCache.Sort();

            int currentBreak = 0;

            IHasComboInformation? lastObj = null;
            bool comboInformationUpdateRequired = false;

            var hitObjects = Beatmap.HitObjects;
            int count = hitObjects.Count;

            for (int i = 0; i < count; i++)
            {
                var hitObject = hitObjects[i];
                if (hitObject is not IHasComboInformation hasCombo)
                    continue;

                bool hadBreak = false;
                while (currentBreak < breakEndsCache.Count && hitObject.StartTime >= breakEndsCache[currentBreak])
                {
                    hadBreak = true;
                    currentBreak += 1;
                }

                if (hadBreak)
                {
                    if (!hasCombo.NewCombo)
                    {
                        hasCombo.NewCombo = true;
                        comboInformationUpdateRequired = true;
                    }
                }

                if (comboInformationUpdateRequired)
                    hasCombo.UpdateComboInformation(lastObj);

                lastObj = hasCombo;
            }
        }
    }
}
