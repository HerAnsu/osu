// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Evaluators;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    /// <summary>
    /// Represents the skill required to memorise and hit every object in a map with the Flashlight mod enabled.
    /// </summary>
    public class Flashlight : StrainSkill
    {
        private readonly int totalObjects;
        private readonly bool hasFlashlight;
        private readonly bool hasTouchDevice;
        private readonly bool hasMagnetised;
        private readonly float magnetisedStrength;
        private readonly bool hasDeflate;
        private readonly float deflateInitialScale;
        private readonly bool hasRelax;
        private readonly bool hasAutopilot;
        private readonly bool hasHidden;
        private readonly bool hiddenFadesApproachCircles;

        public Flashlight(Mod[] mods, int totalObjects)
            : base(mods)
        {
            this.totalObjects = totalObjects;

            for (int i = 0; i < mods.Length; i++)
            {
                switch (mods[i])
                {
                    case OsuModFlashlight:
                        hasFlashlight = true;
                        break;

                    case OsuModTouchDevice:
                        hasTouchDevice = true;
                        break;

                    case OsuModMagnetised magnetised:
                        hasMagnetised = true;
                        magnetisedStrength = magnetised.AttractionStrength.Value;
                        break;

                    case OsuModDeflate deflate:
                        hasDeflate = true;
                        deflateInitialScale = deflate.StartScale.Value;
                        break;

                    case OsuModRelax:
                        hasRelax = true;
                        break;

                    case OsuModAutopilot:
                        hasAutopilot = true;
                        break;

                    case OsuModHidden hidden:
                        hasHidden = true;

                        if (!hidden.OnlyFadeApproachCircles.Value)
                            hiddenFadesApproachCircles = true;
                        break;
                }
            }
        }

        private static readonly double strain_decay_log = Math.Log(0.15) / 1000.0;

        private double currentStrain;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static double strainDecay(double ms) => Math.Exp(ms * strain_decay_log);

        protected override double CalculateInitialStrain(double time, DifficultyHitObject current) => currentStrain * strainDecay(time - current.Previous().StartTime);

        protected override double StrainValueAt(DifficultyHitObject current)
        {
            const double skill_multiplier = 0.058;

            if (!hasFlashlight)
                return 0;

            currentStrain *= strainDecay(current.DeltaTime);
            currentStrain += calculateAdjustedDifficulty(current) * skill_multiplier;

            return currentStrain;
        }

        private double calculateAdjustedDifficulty(DifficultyHitObject current)
        {
            double difficulty = FlashlightEvaluator.EvaluateDifficultyOf(current, hasHidden, hiddenFadesApproachCircles);

            if (hasTouchDevice)
                difficulty = DiffUtils.Pow(difficulty, 0.9);

            if (hasMagnetised)
                difficulty *= 1.0 - magnetisedStrength;

            if (hasDeflate)
                difficulty *= Math.Clamp(DiffUtils.ReverseLerp(deflateInitialScale, 11, 1), 0.1, 1);

            if (hasRelax)
                difficulty *= 0.7;

            if (hasAutopilot)
                difficulty *= 0.4;

            double od = Math.Max(0, ((OsuDifficultyHitObject)current).OverallDifficulty);
            difficulty *= 0.985 + od * od * (1.0 / 4000.0);

            return difficulty;
        }

        public override double DifficultyValue()
        {
            var peaks = GetCurrentStrainPeaksList();
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(peaks);
            double sum = 0;

            for (int i = 0; i < span.Length; i++)
                sum += span[i];

            // Account for shorter maps having a higher ratio of 0 combo/100 combo flashlight radius.
            sum *= 0.7 + 0.1 * Math.Min(1.0, totalObjects / 200.0) +
                   (totalObjects > 200 ? 0.2 * Math.Min(1.0, (totalObjects - 200) / 200.0) : 0.0);

            return sum;
        }

        public static double DifficultyToPerformance(double difficulty) => 25 * DiffUtils.Pow(difficulty, 2);
    }
}
