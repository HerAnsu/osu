// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Evaluators.Speed;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    /// <summary>
    /// Represents the skill required to press keys with regards to keeping up with the speed at which objects need to be hit.
    /// </summary>
    public class Speed : HarmonicSkill
    {
        private readonly List<double> sliderStrains = new List<double>();

        public override void EnsureCapacity(int expectedHitObjects)
        {
            base.EnsureCapacity(expectedHitObjects);
            if (expectedHitObjects / 2 > sliderStrains.Capacity)
                sliderStrains.EnsureCapacity(expectedHitObjects / 2);
        }

        private double currentStrain;

        protected override double HarmonicScale => 20;
        protected override double DecayExponent => 0.9;

        private readonly bool hasRelax;
        private readonly bool hasAutopilot;

        public Speed(Mod[] mods)
            : base(mods)
        {
            for (int i = 0; i < mods.Length; i++)
            {
                switch (mods[i])
                {
                    case OsuModRelax:
                        hasRelax = true;
                        break;

                    case OsuModAutopilot:
                        hasAutopilot = true;
                        break;
                }
            }
        }

        private static readonly double strain_decay_log = System.Math.Log(0.3) / 1000.0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static double strainDecay(double ms) => System.Math.Exp(ms * strain_decay_log);

        protected override double ObjectDifficultyOf(DifficultyHitObject current)
        {
            const double skill_multiplier = 1.16;

            if (hasRelax)
                return 0;

            var osuCurrent = (OsuDifficultyHitObject)current;
            double decay = strainDecay(osuCurrent.AdjustedDeltaTime);

            currentStrain *= decay;
            currentStrain += calculateAdjustedDifficulty(osuCurrent, decay) * (1 - decay) * skill_multiplier;

            double currentRhythm = RhythmEvaluator.EvaluateDifficultyOf(current);

            double totalStrain = currentStrain * currentRhythm;

            if (current.BaseObject is Slider)
                sliderStrains.Add(totalStrain);

            return totalStrain;
        }

        private double calculateAdjustedDifficulty(OsuDifficultyHitObject current, double decay)
        {
            double difficulty = SpeedEvaluator.EvaluateDifficultyOf(current, decay);

            if (hasAutopilot)
                difficulty *= 0.5;

            return difficulty;
        }

        public double RelevantObjectCount()
        {
            if (ObjectDifficulties.Count == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ObjectDifficulties);
            double maxStrain = 0;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] > maxStrain)
                    maxStrain = span[i];
            }

            if (maxStrain == 0)
                return 0;

            double invMaxStrain = 1.0 / maxStrain;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invMaxStrain, 0.5, 12.0);

            return sum;
        }

        public double CountTopWeightedSliders(double difficultyValue)
        {
            if (sliderStrains.Count == 0)
                return 0;

            if (ObjectWeightSum == 0)
                return 0.0;

            double consistentTopObject = difficultyValue / ObjectWeightSum; // What would the top note be if all note values were identical

            if (consistentTopObject == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sliderStrains);
            double invConsistentTopObject = 1.0 / consistentTopObject;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invConsistentTopObject, 0.88, 10, 1.1);

            return sum;
        }
    }
}
