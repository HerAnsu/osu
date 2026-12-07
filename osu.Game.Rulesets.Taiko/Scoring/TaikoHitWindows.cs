// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Taiko.Scoring
{
    public class TaikoHitWindows : HitWindows
    {
        public static readonly DifficultyRange GREAT_WINDOW_RANGE = new DifficultyRange(50, 35, 20);
        public static readonly DifficultyRange OK_WINDOW_RANGE = new DifficultyRange(120, 80, 50);
        public static readonly DifficultyRange MISS_WINDOW_RANGE = new DifficultyRange(135, 95, 70);

        private double great;
        private double ok;
        private double miss;

        public override bool IsHitResultAllowed(HitResult result)
        {
            switch (result)
            {
                case HitResult.Great:
                case HitResult.Ok:
                case HitResult.Miss:
                    return true;
            }

            return false;
        }

        [ThreadStatic]
        private static double cached_difficulty;

        [ThreadStatic]
        private static bool cached_valid;

        [ThreadStatic]
        private static double cached_great;

        [ThreadStatic]
        private static double cached_ok;

        [ThreadStatic]
        private static double cached_miss;

        public override void SetDifficulty(double difficulty)
        {
            ensureCache(difficulty);
            great = cached_great;
            ok = cached_ok;
            miss = cached_miss;
        }

        internal static double WindowForDifficulty(HitResult result, double difficulty)
        {
            ensureCache(difficulty);

            switch (result)
            {
                case HitResult.Great:
                    return cached_great;

                case HitResult.Ok:
                    return cached_ok;

                case HitResult.Miss:
                    return cached_miss;

                default:
                    throw new ArgumentOutOfRangeException(nameof(result), result, null);
            }
        }

        private static void ensureCache(double difficulty)
        {
            if (cached_valid && cached_difficulty == difficulty)
                return;

            cached_great = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(difficulty, GREAT_WINDOW_RANGE)) - 0.5;
            cached_ok = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(difficulty, OK_WINDOW_RANGE)) - 0.5;
            cached_miss = Math.Floor(IBeatmapDifficultyInfo.DifficultyRange(difficulty, MISS_WINDOW_RANGE)) - 0.5;
            cached_difficulty = difficulty;
            cached_valid = true;
        }

        public override double WindowFor(HitResult result)
        {
            switch (result)
            {
                case HitResult.Great:
                    return great;

                case HitResult.Ok:
                    return ok;

                case HitResult.Miss:
                    return miss;

                default:
                    throw new ArgumentOutOfRangeException(nameof(result), result, null);
            }
        }
    }
}
