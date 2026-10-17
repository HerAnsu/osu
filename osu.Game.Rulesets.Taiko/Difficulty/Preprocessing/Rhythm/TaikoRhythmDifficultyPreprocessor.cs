// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Taiko.Difficulty.Preprocessing.Rhythm.Data;
using osu.Game.Rulesets.Taiko.Difficulty.Utils;

namespace osu.Game.Rulesets.Taiko.Difficulty.Preprocessing.Rhythm
{
    public static class TaikoRhythmDifficultyPreprocessor
    {
        public static void ProcessAndAssign(List<TaikoDifficultyHitObject> hitObjects)
        {
            var rhythmGroups = createSameRhythmGroupedHitObjects(hitObjects);

            for (int r = 0; r < rhythmGroups.Count; r++)
            {
                var rhythmGroup = rhythmGroups[r];
                for (int h = 0; h < rhythmGroup.HitObjects.Count; h++)
                    rhythmGroup.HitObjects[h].RhythmData.SameRhythmGroupedHitObjects = rhythmGroup;
            }

            var patternGroups = createSamePatternGroupedHitObjects(rhythmGroups);

            for (int p = 0; p < patternGroups.Count; p++)
            {
                var patternGroup = patternGroups[p];

                for (int g = 0; g < patternGroup.Groups.Count; g++)
                {
                    var group = patternGroup.Groups[g];

                    for (int h = 0; h < group.HitObjects.Count; h++)
                        group.HitObjects[h].RhythmData.SamePatternsGroupedHitObjects = patternGroup;
                }
            }
        }

        private static List<SameRhythmHitObjectGrouping> createSameRhythmGroupedHitObjects(List<TaikoDifficultyHitObject> hitObjects)
        {
            var rhythmGroups = new List<SameRhythmHitObjectGrouping>(hitObjects.Count / 4 + 1);

            foreach (var grouped in IntervalGroupingUtils.GroupByInterval(hitObjects))
                rhythmGroups.Add(new SameRhythmHitObjectGrouping(rhythmGroups.Count > 0 ? rhythmGroups[^1] : null, grouped));

            return rhythmGroups;
        }

        private static List<SamePatternsGroupedHitObjects> createSamePatternGroupedHitObjects(List<SameRhythmHitObjectGrouping> rhythmGroups)
        {
            var patternGroups = new List<SamePatternsGroupedHitObjects>(rhythmGroups.Count / 2 + 1);

            foreach (var grouped in IntervalGroupingUtils.GroupByInterval(rhythmGroups))
                patternGroups.Add(new SamePatternsGroupedHitObjects(patternGroups.Count > 0 ? patternGroups[^1] : null, grouped));

            return patternGroups;
        }
    }
}
