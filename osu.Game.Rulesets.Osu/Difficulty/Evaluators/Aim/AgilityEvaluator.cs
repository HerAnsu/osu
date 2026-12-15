// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Evaluators.Aim
{
    public static class AgilityEvaluator
    {
        private static readonly double decay_log = Math.Log(0.2) / 1000.0;

        /// <summary>
        /// Evaluates the difficulty of fast aiming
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

            const double distance_cap = OsuDifficultyHitObject.NORMALISED_DIAMETER * 1.2; // 1.2 circles distance between centers

            var osuPrevObj = osuCurrObj.Index > 0 ? (OsuDifficultyHitObject)osuCurrObj.Previous() : null;

            double travelDistance = osuPrevObj?.LazyTravelDistance ?? 0;
            double distance = travelDistance + osuCurrObj.LazyJumpDistance;

            double distanceScaled = Math.Min(distance, distance_cap) * (1.0 / distance_cap);

            double agilityDifficulty = distanceScaled * 1000 / osuCurrObj.AdjustedDeltaTime;

            double scb = osuCurrObj.SmallCircleBonus;
            agilityDifficulty *= scb * Math.Sqrt(scb);

            agilityDifficulty *= 1.0 / (1.0 - decay);

            return agilityDifficulty;
        }
    }
}
