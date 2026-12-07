// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Scoring
{
    /// <summary>
    /// Calculates the multiplier to be applied to score with a given combination of mods.
    /// </summary>
    public class ScoreMultiplierCalculator
    {
        protected ScoreMultiplierContext Context { get; }

        private readonly List<CombinationMultiplierEntry> combinationMultipliers = [];
        private readonly Dictionary<Type, SingleMultiplierEntry> singleMultipliers = [];

        public ScoreMultiplierCalculator(ScoreMultiplierContext context)
        {
            Context = context;
        }

        /// <summary>
        /// Defines a flat, setting-independent score multiplier for the given <typeparamref name="TMod"/>.
        /// </summary>
        protected void Single<TMod>(double hasMultiplier)
            where TMod : Mod
        {
            singleMultipliers[typeof(TMod)] = new SingleMultiplierEntry(hasMultiplier);
        }

        /// <summary>
        /// Defines a setting-dependent score multiplier for the given <typeparamref name="TMod"/>.
        /// </summary>
        protected void Single<TMod>(Func<TMod, double> hasMultiplier)
            where TMod : Mod
        {
            singleMultipliers[typeof(TMod)] = new SingleMultiplierEntry(mod => hasMultiplier.Invoke((TMod)mod));
        }

        /// <summary>
        /// Defines a score multiplier specific to when both <typeparamref name="T1"/> and <typeparamref name="T2"/> mods are present.
        /// </summary>
        protected void Combination<T1, T2>(Func<T1, T2, double> hasMultiplier)
            where T1 : Mod
            where T2 : Mod
        {
            combinationMultipliers.Add(new CombinationMultiplierEntry(typeof(T1), typeof(T2), (m1, m2) => hasMultiplier((T1)m1, (T2)m2)));
        }

        /// <summary>
        /// Calculates the multiplier to be applied to score with the given <paramref name="mods"/>.
        /// </summary>
        public double CalculateFor(IEnumerable<Mod> mods)
        {
            if (mods is IReadOnlyList<Mod> modList)
                return calculateForList(modList);

            return calculateForEnumerable(mods);
        }

        private double calculateForList(IReadOnlyList<Mod> mods)
        {
            int count = mods.Count;

            if (count == 0)
                return 1;

            if (count == 1)
            {
                var singleMod = mods[0];
                return singleMultipliers.TryGetValue(singleMod.GetType(), out var entry) ? entry.Evaluate(singleMod) : 1;
            }

            if (count > 64)
                return calculateForEnumerable(mods);

            // Validate uniqueness of mod types (matching ToDictionary semantics) without allocating a Dictionary/HashSet.
            for (int i = 0; i < count; i++)
            {
                var type = mods[i].GetType();

                for (int j = i + 1; j < count; j++)
                {
                    if (mods[j].GetType() == type)
                        throw new ArgumentException($"An item with the same key has already been added. Key: {type}");
                }
            }

            double result = 1;
            ulong consumedMask = 0;

            if (combinationMultipliers.Count > 0)
            {
                for (int c = 0; c < combinationMultipliers.Count; c++)
                {
                    var combo = combinationMultipliers[c];
                    int firstIdx = -1;
                    int secondIdx = -1;

                    for (int i = 0; i < count; i++)
                    {
                        if ((consumedMask & (1UL << i)) != 0)
                            continue;

                        var modType = mods[i].GetType();

                        if (firstIdx < 0 && modType == combo.FirstType)
                            firstIdx = i;
                        else if (secondIdx < 0 && modType == combo.SecondType)
                            secondIdx = i;

                        if (firstIdx >= 0 && secondIdx >= 0)
                            break;
                    }

                    if (firstIdx >= 0 && secondIdx >= 0)
                    {
                        result *= combo.Multiplier(mods[firstIdx], mods[secondIdx]);
                        consumedMask |= (1UL << firstIdx) | (1UL << secondIdx);
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                if ((consumedMask & (1UL << i)) != 0)
                    continue;

                var mod = mods[i];
                if (singleMultipliers.TryGetValue(mod.GetType(), out var entry))
                    result *= entry.Evaluate(mod);
            }

            return result;
        }

        private double calculateForEnumerable(IEnumerable<Mod> mods)
        {
            var allModsByType = new Dictionary<Type, Mod>();

            foreach (var mod in mods)
                allModsByType.Add(mod.GetType(), mod);

            if (allModsByType.Count == 0)
                return 1;

            double result = 1;

            if (allModsByType.Count > 1 && combinationMultipliers.Count > 0)
            {
                for (int c = 0; c < combinationMultipliers.Count; c++)
                {
                    var combo = combinationMultipliers[c];

                    if (allModsByType.TryGetValue(combo.FirstType, out var firstMod)
                        && allModsByType.TryGetValue(combo.SecondType, out var secondMod))
                    {
                        result *= combo.Multiplier(firstMod, secondMod);
                        allModsByType.Remove(combo.FirstType);
                        allModsByType.Remove(combo.SecondType);
                    }
                }
            }

            foreach (var (modType, mod) in allModsByType)
            {
                if (singleMultipliers.TryGetValue(modType, out var entry))
                    result *= entry.Evaluate(mod);
            }

            return result;
        }

        private readonly struct SingleMultiplierEntry
        {
            private readonly double flatMultiplier;
            private readonly Func<Mod, double>? dynamicMultiplier;

            public SingleMultiplierEntry(double flatMultiplier)
            {
                this.flatMultiplier = flatMultiplier;
                dynamicMultiplier = null;
            }

            public SingleMultiplierEntry(Func<Mod, double> dynamicMultiplier)
            {
                flatMultiplier = 1;
                this.dynamicMultiplier = dynamicMultiplier;
            }

            public double Evaluate(Mod mod) => dynamicMultiplier != null ? dynamicMultiplier(mod) : flatMultiplier;
        }

        private readonly struct CombinationMultiplierEntry
        {
            public readonly Type FirstType;
            public readonly Type SecondType;
            public readonly Func<Mod, Mod, double> Multiplier;

            public CombinationMultiplierEntry(Type firstType, Type secondType, Func<Mod, Mod, double> multiplier)
            {
                FirstType = firstType;
                SecondType = secondType;
                Multiplier = multiplier;
            }
        }
    }

    /// <summary>
    /// Contextual information to pass to a <see cref="ScoreMultiplierContext"/>
    /// in order for it to calculate the correct multiplier.
    /// </summary>
    public class ScoreMultiplierContext
    {
        /// <summary>
        /// The difficulty info for the beatmap that the multipliers are calculated for.
        /// This must be the difficulty info for the beatmap BEFORE any mod application.
        /// </summary>
        public IBeatmapDifficultyInfo BeatmapDifficultyWithoutMods { get; }

        /// <summary>
        /// The score that the multipliers are calculated for.
        /// Mostly relevant and present in backwards compatibility scenarios.
        /// In usages where the current valid score multipliers are required, pass <see langword="null"/> or use a constructor that does not require this.
        /// </summary>
        public ScoreInfo? Score { get; }

        /// <summary>
        /// Constructs a new instance.
        /// </summary>
        /// <param name="beatmapDifficultyWithoutMods">
        /// The difficulty info for the beatmap that the multipliers are calculated for.
        /// This must be the difficulty info for the beatmap BEFORE any mod application.
        /// </param>
        /// <param name="score">
        /// The score that the multipliers are calculated for.
        /// Mostly relevant and present in backwards compatibility scenarios.
        /// In usages where the current valid score multipliers are required, pass <see langword="null"/> or omit this parameter entirely.
        /// </param>
        public ScoreMultiplierContext(IBeatmapDifficultyInfo beatmapDifficultyWithoutMods, ScoreInfo? score = null)
        {
            BeatmapDifficultyWithoutMods = beatmapDifficultyWithoutMods;
            Score = score;
        }
    }
}
