// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Difficulty
{
    public abstract class PerformanceCalculator
    {
        protected readonly Ruleset Ruleset;

        protected PerformanceCalculator(Ruleset ruleset)
        {
            Ruleset = ruleset;
        }

        public Task<PerformanceAttributes> CalculateAsync(IScoreInfo score, DifficultyAttributes attributes, CancellationToken cancellationToken)
            => Task.Run(() => CreatePerformanceAttributes(score, instantiateMods(score), attributes), cancellationToken);

        public PerformanceAttributes Calculate(IScoreInfo score, DifficultyAttributes attributes)
            => CreatePerformanceAttributes(score, instantiateMods(score), attributes);

        public PerformanceAttributes Calculate(IScoreInfo score, IWorkingBeatmap beatmap)
        {
            var mods = instantiateMods(score);
            return CreatePerformanceAttributes(score, mods, Ruleset.CreateDifficultyCalculator(beatmap).Calculate(mods));
        }

        private Mod[] instantiateMods(IScoreInfo score)
        {
            if (score.Mods is IReadOnlyList<IConfiguredMod> list)
            {
                if (list.Count == 0)
                    return Array.Empty<Mod>();

                var result = new Mod[list.Count];
                for (int i = 0; i < list.Count; i++)
                    result[i] = list[i].ToMod(Ruleset);

                return result;
            }

            return score.Mods.Select(m => m.ToMod(Ruleset)).ToArray();
        }

        /// <summary>
        /// Creates <see cref="PerformanceAttributes"/> to describe a score's performance.
        /// </summary>
        /// <param name="score">The score to create the attributes for.</param>
        /// <param name="mods">The instantiated mods for the score.</param>
        /// <param name="attributes">The difficulty attributes for the beatmap relating to the score.</param>
        protected abstract PerformanceAttributes CreatePerformanceAttributes(IScoreInfo score, Mod[] mods, DifficultyAttributes attributes);
    }
}
