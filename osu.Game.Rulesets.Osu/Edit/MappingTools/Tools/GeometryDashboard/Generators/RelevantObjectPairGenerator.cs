// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public static class RelevantObjectPairGenerator
    {
        public static IEnumerable<object[]> GetParametersList(
            Type[] dependencies,
            RelevantObjectCollection collection,
            bool sequential)
        {
            return sequential ? GeneratePairsSequential(dependencies, collection) : GeneratePairsDense(dependencies, collection);
        }

        public static IEnumerable<object[]> GeneratePairsSequential(
            Type[] dependencies,
            RelevantObjectCollection collection)
        {
            if (dependencies.Length == 0)
            {
                yield return [];
                yield break;
            }

            if (collection is null)
                yield break;

            // Fast path for homogeneous dependencies (e.g. [Point, Point], [Point, Point, Point])
            bool isHomogeneous = true;
            for (int d = 1; d < dependencies.Length; d++)
            {
                if (dependencies[d] != dependencies[0])
                {
                    isHomogeneous = false;
                    break;
                }
            }

            if (isHomogeneous)
            {
                var targetType = dependencies[0];
                if (!collection.TryGetValue(targetType, out var list))
                    yield break;

                var inheritable = new List<IRelevantObject>(list.Count);
                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (list[idx].IsInheritable)
                        inheritable.Add(list[idx]);
                }

                if (inheritable.Count < dependencies.Length)
                    yield break;

                inheritable.Sort((a, b) => a.Time.CompareTo(b.Time));

                int k = dependencies.Length;
                for (int start = 0; start <= inheritable.Count - k; start++)
                {
                    object[] window = new object[k];
                    for (int j = 0; j < k; j++)
                        window[j] = inheritable[start + j];
                    yield return window;
                }

                yield break;
            }

            var sortedObjects = collection.GetSortedSubset([.. dependencies]);
            if (sortedObjects.Count < dependencies.Length)
                yield break;

            int i = 0;
            int firstIndex = 0;
            var indicesFound = new List<int>(dependencies.Length);
            var combination = new IRelevantObject[dependencies.Length];

            while (i < sortedObjects.Count)
            {
                var obj = sortedObjects[i];
                if (!obj.IsInheritable)
                {
                    i++;
                    continue;
                }

                var type = obj.GetType();
                int indexOfType = -1;

                for (int j = 0; j < dependencies.Length; j++)
                {
                    if (indicesFound.Contains(j) || type != dependencies[j]) continue;
                    indexOfType = j;
                    indicesFound.Add(j);
                    break;
                }

                if (indexOfType != -1)
                {
                    if (indicesFound.Count == 1)
                    {
                        firstIndex = i;
                        combination = new IRelevantObject[dependencies.Length];
                    }

                    combination[indexOfType] = obj;

                    if (indicesFound.Count == dependencies.Length)
                    {
                        object[] result = new object[dependencies.Length];
                        Array.Copy(combination, result, dependencies.Length);
                        yield return result;

                        indicesFound.Clear();
                        i = firstIndex;
                    }
                }

                i++;
            }
        }

        public static IEnumerable<object[]> GeneratePairsDense(
            Type[] dependencies,
            RelevantObjectCollection collection)
        {
            if (dependencies.Length == 0)
            {
                yield return [];
                yield break;
            }

            if (collection is null)
                yield break;

            // Fast paths for unary and homogeneous binary dependencies
            if (dependencies.Length == 1)
            {
                var targetType = dependencies[0];
                if (!collection.TryGetValue(targetType, out var list))
                    yield break;

                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (list[idx].IsInheritable)
                        yield return [list[idx]];
                }

                yield break;
            }

            if (dependencies.Length == 2 && dependencies[0] == dependencies[1])
            {
                var targetType = dependencies[0];
                if (!collection.TryGetValue(targetType, out var list))
                    yield break;

                var filtered = new List<IRelevantObject>(list.Count);
                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (list[idx].IsInheritable)
                        filtered.Add(list[idx]);
                }

                for (int i = 0; i < filtered.Count; i++)
                {
                    for (int j = i + 1; j < filtered.Count; j++)
                    {
                        yield return [filtered[i], filtered[j]];
                    }
                }

                yield break;
            }

            // Pre-filter inheritable objects by required type
            Dictionary<Type, IRelevantObject[]> typeObjects = [];
            Dictionary<Type, int> requiredTypeCounts = [];

            foreach (var type in dependencies)
            {
                if (!requiredTypeCounts.TryAdd(type, 1))
                    requiredTypeCounts[type]++;
            }

            foreach (var (type, neededCount) in requiredTypeCounts)
            {
                if (!collection.TryGetValue(type, out var list))
                    yield break;

                var filtered = new List<IRelevantObject>(list.Count);
                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (list[idx].IsInheritable)
                        filtered.Add(list[idx]);
                }

                if (filtered.Count < neededCount)
                    yield break;

                typeObjects[type] = filtered.ToArray();
            }

            object[] currentCombination = new object[dependencies.Length];
            int[] usedIndices = new int[dependencies.Length];

            foreach (object[] combination in generateCombinationsRecursive(0))
                yield return combination;

            IEnumerable<object[]> generateCombinationsRecursive(int slot)
            {
                if (slot == dependencies.Length)
                {
                    yield return (object[])currentCombination.Clone();
                    yield break;
                }

                var targetType = dependencies[slot];
                var candidates = typeObjects[targetType];

                // If an earlier slot has the identical type, start from previous index + 1 to avoid duplicate combinations
                int minIndex = 0;
                for (int prevSlot = 0; prevSlot < slot; prevSlot++)
                {
                    if (dependencies[prevSlot] == targetType)
                    {
                        minIndex = usedIndices[prevSlot] + 1;
                    }
                }

                for (int i = minIndex; i < candidates.Length; i++)
                {
                    currentCombination[slot] = candidates[i];
                    usedIndices[slot] = i;

                    foreach (object[] comb in generateCombinationsRecursive(slot + 1))
                        yield return comb;
                }
            }
        }
    }
}
