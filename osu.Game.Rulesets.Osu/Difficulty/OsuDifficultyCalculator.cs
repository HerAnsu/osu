// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Difficulty.Skills;
using osu.Game.Rulesets.Osu.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    public class OsuDifficultyCalculator : DifficultyCalculator
    {
        public override int Version => 20260706;

        public OsuDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
            : base(ruleset, beatmap)
        {
        }

        protected override bool ShouldIncludeSkillForStrainWaveform(Skill skill)
        {
            if (skill is Aim aim && !aim.IncludeSliders)
                return false;

            return base.ShouldIncludeSkillForStrainWaveform(skill);
        }

        protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
        {
            Aim aim = null!;
            Aim aimWithoutSliders = null!;
            Speed speed = null!;
            Flashlight? flashlight = null;
            Reading reading = null!;

            for (int i = 0; i < skills.Length; i++)
            {
                switch (skills[i])
                {
                    case Aim a when a.IncludeSliders:
                        aim = a;
                        break;

                    case Aim a:
                        aimWithoutSliders = a;
                        break;

                    case Speed s:
                        speed = s;
                        break;

                    case Flashlight f:
                        flashlight = f;
                        break;

                    case Reading r:
                        reading = r;
                        break;
                }
            }

            if (beatmap.HitObjects.Count == 0)
            {
                return new OsuDifficultyAttributes
                {
                    Mods = mods,
                    FlashlightDifficulty = flashlight != null ? 0 : null,
                };
            }

            double aimDifficultyValue = aim.DifficultyValue();
            double aimNoSlidersDifficultyValue = aimWithoutSliders.DifficultyValue();
            double speedDifficultyValue = speed.DifficultyValue();
            double readingDifficultyValue = reading.DifficultyValue();

            double aimDifficultStrainCount = aim.CountTopWeightedStrains(aimDifficultyValue);
            double speedDifficultStrainCount = speed.CountTopWeightedObjectDifficulties(speedDifficultyValue);
            double readingDifficultNoteCount = reading.CountTopWeightedObjectDifficulties(readingDifficultyValue);

            double speedNotes = speed.RelevantObjectCount();

            double aimNoSlidersTopWeightedSliderCount = aimWithoutSliders.CountTopWeightedSliders(aimNoSlidersDifficultyValue);
            double aimNoSlidersDifficultStrainCount = aimWithoutSliders.CountTopWeightedStrains(aimNoSlidersDifficultyValue);

            double aimTopWeightedSliderFactor = aimNoSlidersTopWeightedSliderCount / Math.Max(1, aimNoSlidersDifficultStrainCount - aimNoSlidersTopWeightedSliderCount);

            double speedTopWeightedSliderCount = speed.CountTopWeightedSliders(speedDifficultyValue);
            double speedTopWeightedSliderFactor = speedTopWeightedSliderCount / Math.Max(1, speedDifficultStrainCount - speedTopWeightedSliderCount);

            double difficultSliders = aim.GetDifficultSliders();

            int hitCircleCount = 0;
            int sliderCount = 0;
            int spinnerCount = 0;

            var hitObjects = beatmap.HitObjects;
            if (hitObjects is List<HitObject> hitList)
            {
                var hitSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(hitList);
                for (int i = 0; i < hitSpan.Length; i++)
                {
                    switch (hitSpan[i])
                    {
                        case HitCircle:
                            hitCircleCount++;
                            break;

                        case Slider:
                            sliderCount++;
                            break;

                        case Spinner:
                            spinnerCount++;
                            break;
                    }
                }
            }
            else
            {
                for (int i = 0; i < hitObjects.Count; i++)
                {
                    switch (hitObjects[i])
                    {
                        case HitCircle:
                            hitCircleCount++;
                            break;

                        case Slider:
                            sliderCount++;
                            break;

                        case Spinner:
                            spinnerCount++;
                            break;
                    }
                }
            }

            int totalHits = hitObjects.Count;

            double aimRating = calculateAimDifficultyRating(aimDifficultyValue);
            double aimNoSlidersRating = calculateAimDifficultyRating(aimNoSlidersDifficultyValue);

            double sliderFactor = aimDifficultyValue > 0
                ? aimNoSlidersRating / aimRating
                : 1;

            double speedRating = calculateDifficultyRating(speedDifficultyValue);
            double readingRating = calculateDifficultyRating(readingDifficultyValue);

            double? flashlightRating = null;

            if (flashlight is not null)
                flashlightRating = calculateDifficultyRating(flashlight.DifficultyValue());

            double sliderNestedScorePerObject = LegacyScoreUtils.CalculateNestedScorePerObject(beatmap, totalHits);
            double legacyScoreBaseMultiplier = LegacyScoreUtils.CalculateDifficultyPeppyStars(WorkingBeatmap.Beatmap);

            var simulator = new OsuLegacyScoreSimulator();
            var scoreAttributes = simulator.Simulate(WorkingBeatmap.Beatmap, beatmap, legacyScoreBaseMultiplier);

            double baseAimPerformance = OsuPerformanceCalculator.DifficultyToPerformance(aimRating);
            double baseSpeedPerformance = HarmonicSkill.DifficultyToPerformance(speedRating);
            double baseReadingPerformance = HarmonicSkill.DifficultyToPerformance(readingRating);

            double baseFlashlightPerformance = flashlightRating != null
                ? Flashlight.DifficultyToPerformance(flashlightRating.Value)
                : 0.0;

            double baseCognitionPerformance = SumCognitionDifficulty(baseReadingPerformance, baseFlashlightPerformance);

            double basePerformance = DiffUtils.Norm(OsuPerformanceCalculator.PERFORMANCE_NORM_EXPONENT, baseAimPerformance, baseSpeedPerformance, baseCognitionPerformance);

            double starRating = calculateStarRating(basePerformance);

            OsuDifficultyAttributes attributes = new OsuDifficultyAttributes
            {
                StarRating = starRating,
                Mods = mods,
                AimDifficulty = aimRating,
                AimDifficultSliderCount = difficultSliders,
                SpeedDifficulty = speedRating,
                SpeedNoteCount = speedNotes,
                FlashlightDifficulty = flashlightRating,
                ReadingDifficulty = readingRating,
                SliderFactor = sliderFactor,
                AimDifficultStrainCount = aimDifficultStrainCount,
                SpeedDifficultStrainCount = speedDifficultStrainCount,
                ReadingDifficultNoteCount = readingDifficultNoteCount,
                AimTopWeightedSliderFactor = aimTopWeightedSliderFactor,
                SpeedTopWeightedSliderFactor = speedTopWeightedSliderFactor,
                MaxCombo = beatmap.GetMaxCombo(),
                HitCircleCount = hitCircleCount,
                SliderCount = sliderCount,
                SpinnerCount = spinnerCount,
                NestedScorePerObject = sliderNestedScorePerObject,
                LegacyScoreBaseMultiplier = legacyScoreBaseMultiplier,
                MaximumLegacyComboScore = scoreAttributes.ComboScore
            };

            return attributes;
        }

        public static double SumCognitionDifficulty(double reading, double flashlight)
        {
            if (reading <= 0)
                return flashlight;

            if (flashlight <= 0)
                return reading;

            // Nerf flashlight value in cognition sum when reading is greater than flashlight
            return DiffUtils.Norm(OsuPerformanceCalculator.PERFORMANCE_NORM_EXPONENT, reading, flashlight * Math.Clamp(flashlight / reading, 0.25, 1.0));
        }

        private double calculateAimDifficultyRating(double difficultyValue) => DiffUtils.Pow(difficultyValue, 0.63) * 0.02275;

        private double calculateDifficultyRating(double difficultyValue) => Math.Sqrt(difficultyValue) * 0.0675;

        private double calculateStarRating(double basePerformance)
        {
            return Math.Cbrt(basePerformance * OsuPerformanceCalculator.PERFORMANCE_BASE_MULTIPLIER);
        }

        protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
        {
            var hitObjects = beatmap.HitObjects;
            List<DifficultyHitObject> objects = new List<DifficultyHitObject>(hitObjects.Count);

            if (hitObjects.Count < 2)
                return objects;

            double clockRate = ModUtils.CalculateRateWithMods(mods);

            // The first jump is formed by the first two hitobjects of the map.
            // If the map has less than two OsuHitObjects, the enumerator will not return anything.
            if (hitObjects is List<HitObject> list)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
                var lastObj = span[0];
                for (int i = 1; i < span.Length; i++)
                {
                    var currentObj = span[i];
                    objects.Add(new OsuDifficultyHitObject(currentObj, lastObj, clockRate, objects, objects.Count));
                    lastObj = currentObj;
                }
            }
            else
            {
                var lastObj = hitObjects[0];
                for (int i = 1; i < hitObjects.Count; i++)
                {
                    var currentObj = hitObjects[i];
                    objects.Add(new OsuDifficultyHitObject(currentObj, lastObj, clockRate, objects, objects.Count));
                    lastObj = currentObj;
                }
            }

            return objects;
        }

        protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
        {
            bool hasFlashlight = false;
            for (int i = 0; i < mods.Length; i++)
            {
                if (mods[i] is OsuModFlashlight)
                {
                    hasFlashlight = true;
                    break;
                }
            }

            if (hasFlashlight)
            {
                return new Skill[]
                {
                    new Aim(mods, true),
                    new Aim(mods, false),
                    new Speed(mods),
                    new Reading(mods),
                    new Flashlight(mods, beatmap.HitObjects.Count)
                };
            }

            return new Skill[]
            {
                new Aim(mods, true),
                new Aim(mods, false),
                new Speed(mods),
                new Reading(mods)
            };
        }

        protected override Mod[] DifficultyAdjustmentMods => new Mod[]
        {
            new OsuModTouchDevice(),
            new OsuModDoubleTime(),
            new OsuModHalfTime(),
            new OsuModEasy(),
            new OsuModHardRock(),
            new OsuModFlashlight(),
            new OsuModHidden(),
        };
    }
}
