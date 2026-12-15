// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Difficulty.Skills
{
    public abstract class HarmonicSkill : Skill
    {
        private static readonly double[] pow_09_table = createPow09Table();

        private static double[] createPow09Table()
        {
            const int size = 4096;
            double[] table = new double[size];
            for (int i = 0; i < size; i++)
                table[i] = Math.Pow(i, 0.9);
            return table;
        }

        /// <summary>
        /// The sum of object weights, calculated during summation.
        /// Required for any calculations which need to normalise difficulty value.
        /// </summary>
        protected double ObjectWeightSum;

        /// <summary>
        /// Scaling factor applied as HarmonicScale / (1 + index) during weight calculations.
        /// A higher value will increase the influence of the hardest object difficulties during summation.
        /// </summary>
        protected virtual double HarmonicScale => 1.0;

        /// <summary>
        /// Exponent that controls the rate of which decay increases as the index increases.
        /// Values closer to 1 decay faster whilst lower values give more weight to lower object difficulties.
        /// </summary>
        protected virtual double DecayExponent => 0.9;

        protected HarmonicSkill(Mod[] mods)
            : base(mods)
        {
        }

        /// <summary>
        /// Returns the difficulty value of the current <see cref="DifficultyHitObject"/>. This value is calculated with or without respect to previous objects.
        /// </summary>
        protected abstract double ObjectDifficultyOf(DifficultyHitObject current);

        protected sealed override double ProcessInternal(DifficultyHitObject current)
            => ObjectDifficultyOf(current);

        /// <summary>
        /// Transforms the object difficulties specifically for final difficulty summation.
        /// This can be used to decrease weight of certain objects based on a skill-specific criteria.
        /// </summary>
        protected virtual List<double> GetTransformedDifficulties(List<double> difficulties) => difficulties;

        public override double DifficultyValue()
        {
            ObjectWeightSum = 0;

            if (ObjectDifficulties.Count == 0)
                return 0;

            List<double> difficulties = GetTransformedDifficulties(ObjectDifficulties);
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(difficulties);

            int positiveCount = 0;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] > 0)
                    positiveCount++;
            }

            if (positiveCount == 0)
                return 0;

            double[] rented = System.Buffers.ArrayPool<double>.Shared.Rent(positiveCount);
            try
            {
                int idx = 0;
                for (int i = 0; i < span.Length; i++)
                {
                    double val = span[i];
                    if (val > 0)
                        rented[idx++] = val;
                }

                Span<double> validSpan = rented.AsSpan(0, positiveCount);
                validSpan.Sort(static (a, b) => b.CompareTo(a)); // descending

                double difficulty = 0;
                double harmonicScale = HarmonicScale;
                double decayExponent = DecayExponent;
                bool usePow09Table = decayExponent == 0.9;
                double[] powTable = pow_09_table;

                for (int i = 0; i < validSpan.Length; i++)
                {
                    double obj = validSpan[i];
                    double harmonicTerm = 1.0 + harmonicScale / (1 + i);
                    double indexPow = usePow09Table && (uint)i < (uint)powTable.Length
                        ? powTable[i]
                        : DiffUtils.Pow(i, decayExponent);
                    double weight = harmonicTerm / (indexPow + harmonicTerm);

                    ObjectWeightSum += weight;
                    difficulty += obj * weight;
                }

                return difficulty;
            }
            finally
            {
                System.Buffers.ArrayPool<double>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Calculates the number of object difficulties weighted against the top object difficulty.
        /// </summary>
        public virtual double CountTopWeightedObjectDifficulties(double difficultyValue)
        {
            if (ObjectDifficulties.Count == 0)
                return 0.0;

            if (ObjectWeightSum == 0)
                return 0.0;

            double consistentTopObject = difficultyValue / ObjectWeightSum; // What would the top difficulty be if all object difficulties were identical

            if (consistentTopObject == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ObjectDifficulties);
            double invConsistentTopObject = 1.0 / consistentTopObject;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invConsistentTopObject, 0.88, 10, 1.1);

            return sum;
        }

        public static double DifficultyToPerformance(double difficulty) => 4.0 * DiffUtils.Pow(difficulty, 3);
    }
}
