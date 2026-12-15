// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Utils;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Evaluators;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    public class Reading : HarmonicSkill
    {
        private readonly bool hasHiddenMod;
        private readonly bool hasTouchDevice;
        private readonly bool hasMagnetised;
        private readonly float magnetisedStrength;
        private readonly bool hasRelax;
        private readonly bool hasAutopilot;

        public Reading(Mod[] mods)
            : base(mods)
        {
            for (int i = 0; i < mods.Length; i++)
            {
                switch (mods[i])
                {
                    case OsuModHidden hidden when !hidden.OnlyFadeApproachCircles.Value:
                        hasHiddenMod = true;
                        break;

                    case OsuModTouchDevice:
                        hasTouchDevice = true;
                        break;

                    case OsuModMagnetised magnetised:
                        hasMagnetised = true;
                        magnetisedStrength = magnetised.AttractionStrength.Value;
                        break;

                    case OsuModRelax:
                        hasRelax = true;
                        break;

                    case OsuModAutopilot:
                        hasAutopilot = true;
                        break;
                }
            }
        }

        private static readonly double strain_decay_log = Math.Log(0.8) / 1000.0;

        private double currentStrain;
        private double lastOd = double.NaN;
        private double lastOdFactor = 1.0;

        private double reducedNoteCount;
        private double? reducedDuration;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static double strainDecay(double ms) => Math.Exp(ms * strain_decay_log);

        protected override double ObjectDifficultyOf(DifficultyHitObject current)
        {
            const double skill_multiplier = 2.5;
            const double reduced_difficulty_duration = 60 * 1000;

            double decay = strainDecay(current.DeltaTime);

            currentStrain *= decay;
            currentStrain += calculateAdjustedDifficulty(current) * (1 - decay) * skill_multiplier;

            // This currently operates under the assumption that `ObjectDifficultyOf` is called once per object, and in order.
            // Under that assumption, we can trust that `current.StartTime` refers to the start time of the first object in the case that `reducedDuration` is yet to be set.
            reducedDuration ??= current.StartTime + reduced_difficulty_duration;

            // This relies on the same assumption, as calling in order means that we can safely increase the note count until we reach the first object after the reduced duration.
            if (current.StartTime <= reducedDuration)
                reducedNoteCount++;

            return currentStrain;
        }

        private double calculateAdjustedDifficulty(DifficultyHitObject current)
        {
            double difficulty = ReadingEvaluator.EvaluateDifficultyOf(current, hasHiddenMod);

            if (hasTouchDevice)
                difficulty = DiffUtils.Pow(difficulty, 0.89);

            if (hasMagnetised)
                difficulty *= 1.0 - magnetisedStrength;

            if (hasRelax)
                difficulty *= 0.4;

            if (hasAutopilot)
                difficulty *= 0.1;

            double od = Math.Max(0, ((OsuDifficultyHitObject)current).OverallDifficulty);
            if (od != lastOd)
            {
                lastOd = od;
                lastOdFactor = 0.825 + DiffUtils.Pow(od, 2.2) / 1125.0;
            }

            difficulty *= lastOdFactor;

            return difficulty;
        }

        protected override List<double> GetTransformedDifficulties(List<double> difficulties)
        {
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(difficulties);
            var result = new List<double>(difficulties.Count);
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] > 0)
                    result.Add(span[i]);
            }

            const double reduced_difficulty_base_line = 0.0; // Assume the first seconds are completely memorised

            var resultSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(result);
            int limit = (int)Math.Min(resultSpan.Length, reducedNoteCount);
            for (int i = 0; i < limit; i++)
            {
                double scale = Math.Log10(Interpolation.Lerp(1, 10, Math.Clamp(i / reducedNoteCount, 0, 1)));
                resultSpan[i] *= Interpolation.Lerp(reduced_difficulty_base_line, 1.0, scale);
            }

            return result;
        }

        public override double CountTopWeightedObjectDifficulties(double difficultyValue)
        {
            if (ObjectDifficulties.Count == 0)
                return 0.0;

            if (ObjectWeightSum == 0)
                return 0.0;

            double consistentTopNote = difficultyValue / ObjectWeightSum; // What would the top difficulty be if all object difficulties were identical

            if (consistentTopNote == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ObjectDifficulties);
            double invConsistentTopNote = 1.0 / consistentTopNote;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invConsistentTopNote, 1.15, 5, 1.1);

            return sum;
        }
    }
}
