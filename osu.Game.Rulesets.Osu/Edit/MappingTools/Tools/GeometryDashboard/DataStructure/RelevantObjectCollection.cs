// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantObjectCollection : Dictionary<Type, List<IRelevantObject>>
    {
        private static readonly TimeComparer time_comparer = new();

        private sealed class TimeComparer : IComparer<IRelevantObject>
        {
            public int Compare(IRelevantObject? x, IRelevantObject? y)
            {
                if (ReferenceEquals(x, y)) return 0;
                if (x is null) return -1;
                if (y is null) return 1;
                return x.Time.CompareTo(y.Time);
            }
        }

        public new List<IRelevantObject> this[Type key]
        {
            get => TryGetValue(key, out var list) ? list : (base[key] = new List<IRelevantObject>());
            set => base[key] = value;
        }

        public void SortTimes()
        {
            foreach (var list in Values)
                list.Sort(time_comparer);
        }

        public void SortedInsert(IRelevantObject obj)
        {
            var list = this[obj.GetType()];
            int index = list.BinarySearch(obj, time_comparer);
            if (index < 0)
                index = ~index;
            else
            {
                while (index < list.Count && list[index].Time <= obj.Time)
                    index++;
            }
            list.Insert(index, obj);
        }

        public void MergeWith(RelevantObjectCollection other)
        {
            if (other is null) return;

            foreach (var (key, otherList) in other)
            {
                if (TryGetValue(key, out var existingList))
                    this[key] = SortedMerge(existingList, otherList);
                else
                    Add(key, new List<IRelevantObject>(otherList));
            }
        }

        public static RelevantObjectCollection Merge(RelevantObjectCollection collection1, RelevantObjectCollection collection2)
        {
            var result = new RelevantObjectCollection();
            if (collection1 is null && collection2 is null) return result;
            if (collection1 is null) return collection2!;
            if (collection2 is null) return collection1!;

            foreach (var (key, list1) in collection1)
            {
                result.Add(key, collection2.TryGetValue(key, out var list2)
                    ? SortedMerge(list1, list2)
                    : new List<IRelevantObject>(list1));
            }

            foreach (var (key, list2) in collection2)
            {
                if (!collection1.ContainsKey(key))
                    result.Add(key, new List<IRelevantObject>(list2));
            }

            return result;
        }

        public List<IRelevantObject> GetSortedSubset(IEnumerable<Type> keys)
        {
            var distinctKeys = new List<Type>();
            foreach (var key in keys)
            {
                if (!distinctKeys.Contains(key))
                    distinctKeys.Add(key);
            }

            if (distinctKeys.Count == 1)
            {
                return TryGetValue(distinctKeys[0], out var list) ? new List<IRelevantObject>(list) : [];
            }

            var result = new List<IRelevantObject>();
            for (int i = 0; i < distinctKeys.Count; i++)
            {
                if (TryGetValue(distinctKeys[i], out var list))
                    result = SortedMerge(result, list);
            }
            return result;
        }

        public RelevantObjectCollection GetSubset(SelectionPredicateCollection predicate, RelevantObjectsGenerator generator)
        {
            var result = new RelevantObjectCollection();

            if (predicate is null or { Predicates.Count: 0 })
            {
                foreach (var kvp in this)
                    result.Add(kvp.Key, new List<IRelevantObject>(kvp.Value));
                return result;
            }

            foreach (var kvp in this)
            {
                var filtered = new List<IRelevantObject>(kvp.Value.Count);
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    var o = kvp.Value[i];
                    if (predicate.Check(o, generator))
                        filtered.Add(o);
                }
                result.Add(kvp.Key, filtered);
            }

            return result;
        }

        public static List<IRelevantObject> SortedMerge(List<IRelevantObject> list1, List<IRelevantObject> list2)
        {
            var newList = new List<IRelevantObject>(list1.Count + list2.Count);
            int index1 = 0;
            int index2 = 0;

            while (index1 < list1.Count && index2 < list2.Count)
                newList.Add(list1[index1].Time < list2[index2].Time ? list1[index1++] : list2[index2++]);

            while (index1 < list1.Count)
                newList.Add(list1[index1++]);

            while (index2 < list2.Count)
                newList.Add(list2[index2++]);

            return newList;
        }

        public bool FindSimilar(IRelevantObject obj, double acceptableDifference, out IRelevantObject? similarObject)
        {
            similarObject = null;
            if (obj is null) return false;

            if (TryGetValue(obj.GetType(), out var list))
            {
                double bestDist = double.PositiveInfinity;
                IRelevantObject? bestCandidate = null;

                for (int i = 0; i < list.Count; i++)
                {
                    var candidate = list[i];
                    if (candidate.Disposed) continue;
                    double dist = obj.DistanceTo(candidate);
                    if (dist < acceptableDifference && dist < bestDist)
                    {
                        bestDist = dist;
                        bestCandidate = candidate;
                    }
                }

                if (bestCandidate is not null)
                {
                    similarObject = bestCandidate;
                    return true;
                }
            }

            return false;
        }

        public void RemoveRelevantObject(IRelevantObject relevantObject)
        {
            if (relevantObject is not null && TryGetValue(relevantObject.GetType(), out var list))
                list.Remove(relevantObject);
        }

        public int GetCount()
        {
            int count = 0;
            foreach (var list in Values)
                count += list.Count;
            return count;
        }
    }
}
