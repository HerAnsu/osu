// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Evaluators.Speed
{
    public static class SpeedEvaluator
    {
        private static readonly double decay_log = Math.Log(0.3) / 1000.0;

        /// <summary>
        /// Evaluates the difficulty of tapping the current object, based on:
        /// <list type="bullet">
        /// <item><description>time between pressing the previous and current object,</description></item>
        /// <item><description>and how easily they can be cheesed.</description></item>
        /// </list>
        /// </summary>
        public static double EvaluateDifficultyOf(DifficultyHitObject current)
        {
            if (current.BaseObject is Spinner)
                return 0;

            var osuCurrObj = (OsuDifficultyHitObject)current;
            return EvaluateDifficultyOf(osuCurrObj, Math.Exp(osuCurrObj.AdjustedDeltaTime * decay_log));
        }

        internal static double EvaluateDifficultyOf(OsuDifficultyHitObject osuCurrObj, double decay)
        {
            if (osuCurrObj.BaseObject is Spinner)
                return 0;

            const double min_speed_bonus_ms = 75.0; // 200 BPM 1/4th (DiffUtils.BPMToMilliseconds(200))
            const double speed_balancing_factor = 40;

            double strainTime = osuCurrObj.AdjustedDeltaTime;
            double doubleTapFeasibility = 1.0 - osuCurrObj.CalculateDoubleTapFeasibility((OsuDifficultyHitObject?)osuCurrObj.Next());

            // Cap deltatime to the OD 300 hitwindow.
            // 0.93 is derived from making sure 260bpm OD8 streams aren't nerfed harshly, whilst 0.92 limits the effect of the cap.
            strainTime /= Math.Clamp((strainTime / osuCurrObj.HitWindowGreat) / 0.93, 0.92, 1);

            // speedBonus will be 0.0 for BPM < 200
            double speedBonus = 0.0;

            // Add additional scaling bonus for streams/bursts higher than 200bpm
            if (strainTime < min_speed_bonus_ms)
            {
                double diff = (min_speed_bonus_ms - strainTime) * (1.0 / speed_balancing_factor);
                speedBonus = 0.75 * diff * diff;
            }

            // Base difficulty with all bonuses
            double speedDifficulty = (1 + speedBonus) * 1000 / strainTime;

            speedDifficulty *= 1.0 / (1.0 - decay);

            // Apply penalty if there's doubletappable doubles
            return speedDifficulty * doubleTapFeasibility;
        }
    }
}
