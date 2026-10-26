// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Taiko.Difficulty.Preprocessing;
using osu.Game.Rulesets.Taiko.Difficulty.Preprocessing.Colour;
using osu.Game.Rulesets.Taiko.Difficulty.Preprocessing.Rhythm;
using osu.Game.Rulesets.Taiko.Difficulty.Skills;
using osu.Game.Rulesets.Taiko.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Taiko.Difficulty
{
    public class TaikoDifficultyCalculator : DifficultyCalculator
    {
        private const double difficulty_multiplier = 0.084375;
        private const double rhythm_skill_multiplier = 0.770 * difficulty_multiplier;
        private const double reading_skill_multiplier = 0.100 * difficulty_multiplier;
        private const double colour_skill_multiplier = 0.375 * difficulty_multiplier;
        private const double stamina_skill_multiplier = 0.445 * difficulty_multiplier;

        private double strainLengthBonus;
        private double patternMultiplier;

        private bool isRelax;
        private bool isConvert;

        public override int Version => 20260706;

        public TaikoDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
            : base(ruleset, beatmap)
        {
        }
        protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
        {
            isConvert = beatmap.BeatmapInfo.Ruleset.OnlineID == 0;
            isRelax = false;
            for (int i = 0; i < mods.Length; i++)
            {
                if (mods[i] is TaikoModRelax)
                {
                    isRelax = true;
                    break;
                }
            }

            return new Skill[]
            {
                new Rhythm(mods),
                new Reading(mods),
                new Colour(mods),
                new Stamina(mods, false, isConvert),
                new Stamina(mods, true, isConvert)
            };
        }

        protected override Mod[] DifficultyAdjustmentMods => new Mod[]
        {
            new TaikoModDoubleTime(),
            new TaikoModHalfTime(),
            new TaikoModEasy(),
            new TaikoModHardRock(),
        };

        protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
        {
            int expectedCount = Math.Max(0, beatmap.HitObjects.Count - 2);
            var difficultyHitObjects = new List<DifficultyHitObject>(expectedCount);
            var centreObjects = new List<TaikoDifficultyHitObject>(expectedCount / 2);
            var rimObjects = new List<TaikoDifficultyHitObject>(expectedCount / 2);
            var noteObjects = new List<TaikoDifficultyHitObject>(expectedCount);

            double clockRate = ModUtils.CalculateRateWithMods(mods);

            // Generate TaikoDifficultyHitObjects from the beatmap's hit objects.
            var hitObjects = beatmap.HitObjects;
            if (hitObjects is List<HitObject> hitList)
            {
                var hitSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(hitList);
                for (int i = 2; i < hitSpan.Length; i++)
                {
                    difficultyHitObjects.Add(new TaikoDifficultyHitObject(
                        hitSpan[i],
                        hitSpan[i - 1],
                        clockRate,
                        difficultyHitObjects,
                        centreObjects,
                        rimObjects,
                        noteObjects,
                        difficultyHitObjects.Count,
                        beatmap.ControlPointInfo,
                        beatmap.Difficulty.SliderMultiplier
                    ));
                }
            }
            else
            {
                for (int i = 2; i < hitObjects.Count; i++)
                {
                    difficultyHitObjects.Add(new TaikoDifficultyHitObject(
                        hitObjects[i],
                        hitObjects[i - 1],
                        clockRate,
                        difficultyHitObjects,
                        centreObjects,
                        rimObjects,
                        noteObjects,
                        difficultyHitObjects.Count,
                        beatmap.ControlPointInfo,
                        beatmap.Difficulty.SliderMultiplier
                    ));
                }
            }

            TaikoColourDifficultyPreprocessor.ProcessAndAssign(difficultyHitObjects);
            TaikoRhythmDifficultyPreprocessor.ProcessAndAssign(noteObjects);

            return difficultyHitObjects;
        }

        protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
        {
            if (beatmap.HitObjects.Count == 0)
                return new TaikoDifficultyAttributes { Mods = mods };

            Rhythm? rhythm = null;
            Reading? reading = null;
            Colour? colour = null;
            Stamina? stamina = null;
            Stamina? singleColourStamina = null;

            for (int i = 0; i < skills.Length; i++)
            {
                switch (skills[i])
                {
                    case Rhythm r:
                        rhythm = r;
                        break;

                    case Reading rd:
                        reading = rd;
                        break;

                    case Colour c:
                        colour = c;
                        break;

                    case Stamina s when !s.SingleColourStamina:
                        stamina = s;
                        break;

                    case Stamina s when s.SingleColourStamina:
                        singleColourStamina = s;
                        break;
                }
            }

            double staminaDifficultyValue = stamina!.DifficultyValue();

            double rhythmSkill = rhythm!.DifficultyValue() * rhythm_skill_multiplier;
            double readingSkill = reading!.DifficultyValue() * reading_skill_multiplier;
            double colourSkill = colour!.DifficultyValue() * colour_skill_multiplier;
            double staminaSkill = staminaDifficultyValue * stamina_skill_multiplier;
            double monoStaminaSkill = singleColourStamina!.DifficultyValue() * stamina_skill_multiplier;
            double monoStaminaFactor = staminaSkill == 0 ? 1 : DiffUtils.Pow(monoStaminaSkill / staminaSkill, 5);

            double staminaDifficultStrains = stamina.CountTopWeightedStrains(staminaDifficultyValue);

            // As we don't have pattern integration in osu!taiko, we apply the other two skills relative to rhythm.
            patternMultiplier = DiffUtils.Pow(staminaSkill * colourSkill, 0.10);

            strainLengthBonus = 1 + 0.15 * DiffUtils.ReverseLerp(staminaDifficultStrains, 1000, 1555);

            double combinedRating = combinedDifficultyValue(rhythm, reading, colour, stamina, out double consistencyFactor);
            double starRating = rescale(combinedRating * 1.4);

            // Calculate proportional contribution of each skill to the combinedRating.
            double skillRating = starRating / (rhythmSkill + readingSkill + colourSkill + staminaSkill);

            double rhythmDifficulty = rhythmSkill * skillRating;
            double readingDifficulty = readingSkill * skillRating;
            double colourDifficulty = colourSkill * skillRating;
            double staminaDifficulty = staminaSkill * skillRating;
            double mechanicalDifficulty = colourDifficulty + staminaDifficulty; // Mechanical difficulty is the sum of colour and stamina difficulties.

            TaikoDifficultyAttributes attributes = new TaikoDifficultyAttributes
            {
                StarRating = starRating,
                Mods = mods,
                MechanicalDifficulty = mechanicalDifficulty,
                RhythmDifficulty = rhythmDifficulty,
                ReadingDifficulty = readingDifficulty,
                ColourDifficulty = colourDifficulty,
                StaminaDifficulty = staminaDifficulty,
                MonoStaminaFactor = monoStaminaFactor,
                StaminaTopStrains = staminaDifficultStrains,
                ConsistencyFactor = consistencyFactor,
                MaxCombo = beatmap.GetMaxCombo(),
            };

            return attributes;
        }

        /// <summary>
        /// Returns the combined star rating of the beatmap, calculated using peak strains from all sections of the map.
        /// </summary>
        /// <remarks>
        /// For each section, the peak strains of all separate skills are combined into a single peak strain for the section.
        /// The resulting partial rating of the beatmap is a weighted sum of the combined peaks (higher peaks are weighted more).
        /// </remarks>
        private double combinedDifficultyValue(Rhythm rhythm, Reading reading, Colour colour, Stamina stamina, out double consistencyFactor)
        {
            List<double> peaks = combinePeaks(
                rhythm.GetCurrentStrainPeaksList(),
                reading.GetCurrentStrainPeaksList(),
                colour.GetCurrentStrainPeaksList(),
                stamina.GetCurrentStrainPeaksList()
            );

            if (peaks.Count == 0)
            {
                consistencyFactor = 0;
                return 0;
            }

            peaks.Sort(static (a, b) => b.CompareTo(a));

            double difficulty = 0;
            double weight = 1;

            var span = CollectionsMarshal.AsSpan(peaks);
            for (int i = 0; i < span.Length; i++)
            {
                difficulty += span[i] * weight;
                weight *= 0.9;
            }

            List<double> hitObjectStrainPeaks = combinePeaks(
                rhythm.GetObjectDifficulties(),
                reading.GetObjectDifficulties(),
                colour.GetObjectDifficulties(),
                stamina.GetObjectDifficulties()
            );

            if (hitObjectStrainPeaks.Count == 0)
            {
                consistencyFactor = 0;
                return 0;
            }

            // The average of the top 5% of strain peaks from hit objects.
            hitObjectStrainPeaks.Sort(static (a, b) => b.CompareTo(a));
            int topCount = 1 + hitObjectStrainPeaks.Count / 20;
            var objSpan = CollectionsMarshal.AsSpan(hitObjectStrainPeaks);
            double topSum = 0;
            for (int i = 0; i < topCount; i++)
                topSum += objSpan[i];
            double topAverageHitObjectStrain = topSum / topCount;

            // Calculates a consistency factor as the sum of difficulty from hit objects compared to if every object were as hard as the hardest.
            // The top average strain is used instead of the very hardest to prevent exceptionally hard objects lowering the factor.
            double allSum = 0;
            for (int i = 0; i < objSpan.Length; i++)
                allSum += objSpan[i];

            consistencyFactor = allSum / (topAverageHitObjectStrain * hitObjectStrainPeaks.Count);

            return difficulty;
        }

        /// <summary>
        /// Combines lists of peak strains from multiple skills into a list of single peak strains for each section.
        /// </summary>
        private List<double> combinePeaks(IReadOnlyList<double> rhythmPeaks, IReadOnlyList<double> readingPeaks, IReadOnlyList<double> colourPeaks, IReadOnlyList<double> staminaPeaks)
        {
            var combinedPeaks = new List<double>(colourPeaks.Count);

            for (int i = 0; i < colourPeaks.Count; i++)
            {
                double rhythmPeak = rhythmPeaks[i] * rhythm_skill_multiplier * patternMultiplier;
                double readingPeak = readingPeaks[i] * reading_skill_multiplier;
                double colourPeak = isRelax ? 0 : colourPeaks[i] * colour_skill_multiplier; // There is no colour difficulty in relax.
                double staminaPeak = staminaPeaks[i] * stamina_skill_multiplier * strainLengthBonus;
                staminaPeak /= isConvert || isRelax ? 1.5 : 1.0; // Available finger count is increased by 150%, thus we adjust accordingly.

                double peak = DiffUtils.Norm(2, DiffUtils.Norm(1.5, colourPeak, staminaPeak), rhythmPeak, readingPeak);

                // Sections with 0 strain are excluded to avoid worst-case time complexity of the following sort (e.g. /b/2351871).
                // These sections will not contribute to the difficulty.
                if (peak > 0)
                    combinedPeaks.Add(peak);
            }

            return combinedPeaks;
        }

        /// <summary>
        /// Applies a final re-scaling of the star rating.
        /// </summary>
        /// <param name="sr">The raw star rating value before re-scaling.</param>
        private static double rescale(double sr)
        {
            if (sr < 0)
                return sr;

            return 10.43 * Math.Log(sr / 8 + 1);
        }
    }
}
