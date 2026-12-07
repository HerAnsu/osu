// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Taiko.Difficulty.Preprocessing;

namespace osu.Game.Rulesets.Taiko.Difficulty.Utils
{
    /// <summary>
    /// Normalises deltaTime values for TaikoDifficultyHitObjects.
    /// </summary>
    public static class DeltaTimeNormaliser
    {
        [ThreadStatic]
        private static List<double>? scratch_deltas;

        /// <summary>
        /// Computes the normalised deltaTime value for <paramref name="hitObjects"/>[<paramref name="targetIndex"/>]
        /// without allocating intermediate collections or lookup dictionaries.
        /// </summary>
        internal static double NormaliseValueFor(
            IReadOnlyList<TaikoDifficultyHitObject> hitObjects,
            int targetIndex,
            double marginOfError)
        {
            int count = hitObjects.Count;
            double targetDelta = hitObjects[targetIndex].DeltaTime;

            if (count <= 1)
                return targetDelta;

            var deltas = scratch_deltas ??= new List<double>(32);
            deltas.Clear();
            deltas.EnsureCapacity(count);

            for (int i = 0; i < count; i++)
                deltas.Add(hitObjects[i].DeltaTime);

            deltas.Sort();

            // Deduplicate in-place while preserving ascending order.
            int uniqueCount = 1;
            for (int i = 1; i < deltas.Count; i++)
            {
                if (deltas[i] != deltas[uniqueCount - 1])
                    deltas[uniqueCount++] = deltas[i];
            }

            // Scan sorted unique values into clusters (within marginOfError of each cluster's first value)
            // and return the median of the cluster containing targetDelta.
            int clusterStart = 0;
            while (clusterStart < uniqueCount)
            {
                double firstVal = deltas[clusterStart];
                int clusterEnd = clusterStart + 1;

                while (clusterEnd < uniqueCount && Math.Abs(deltas[clusterEnd] - firstVal) <= marginOfError)
                    clusterEnd++;

                if (targetDelta <= deltas[clusterEnd - 1])
                {
                    int clusterLen = clusterEnd - clusterStart;
                    int mid = clusterStart + clusterLen / 2;
                    return clusterLen % 2 == 1
                        ? deltas[mid]
                        : (deltas[mid - 1] + deltas[mid]) / 2;
                }

                clusterStart = clusterEnd;
            }

            return targetDelta;
        }

        /// <summary>
        /// Combines deltaTime values that differ by at most <paramref name="marginOfError"/>
        /// and replaces each value with the median of its range. This is used to reduce timing noise
        /// and improve rhythm grouping consistency, especially for maps with inconsistent or 'off-snapped' timing.
        /// </summary>
        public static Dictionary<TaikoDifficultyHitObject, double> Normalise(
            IReadOnlyList<TaikoDifficultyHitObject> hitObjects,
            double marginOfError)
        {
            int count = hitObjects.Count;
            var result = new Dictionary<TaikoDifficultyHitObject, double>(count);

            if (count == 0)
                return result;

            var deltas = scratch_deltas ??= new List<double>(32);
            deltas.Clear();
            deltas.EnsureCapacity(count);

            for (int i = 0; i < count; i++)
                deltas.Add(hitObjects[i].DeltaTime);

            deltas.Sort();

            int uniqueCount = 1;
            for (int i = 1; i < deltas.Count; i++)
            {
                if (deltas[i] != deltas[uniqueCount - 1])
                    deltas[uniqueCount++] = deltas[i];
            }

            var medianLookup = new Dictionary<double, double>(uniqueCount);

            int clusterStart = 0;
            while (clusterStart < uniqueCount)
            {
                double firstVal = deltas[clusterStart];
                int clusterEnd = clusterStart + 1;

                while (clusterEnd < uniqueCount && Math.Abs(deltas[clusterEnd] - firstVal) <= marginOfError)
                    clusterEnd++;

                int clusterLen = clusterEnd - clusterStart;
                int mid = clusterStart + clusterLen / 2;
                double median = clusterLen % 2 == 1
                    ? deltas[mid]
                    : (deltas[mid - 1] + deltas[mid]) / 2;

                for (int i = clusterStart; i < clusterEnd; i++)
                    medianLookup[deltas[i]] = median;

                clusterStart = clusterEnd;
            }

            for (int i = 0; i < count; i++)
            {
                var h = hitObjects[i];
                result[h] = medianLookup.TryGetValue(h.DeltaTime, out double median) ? median : h.DeltaTime;
            }

            return result;
        }
    }
}
