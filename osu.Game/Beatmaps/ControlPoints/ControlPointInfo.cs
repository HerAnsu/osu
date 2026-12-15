// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using JetBrains.Annotations;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using osu.Framework.Lists;
using osu.Framework.Utils;
using osu.Game.Screens.Edit;
using osu.Game.Utils;

namespace osu.Game.Beatmaps.ControlPoints
{
    [Serializable]
    [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public class ControlPointInfo : IDeepCloneable<ControlPointInfo>
    {
        /// <summary>
        /// Invoked on any change to the set of control points.
        /// </summary>
        [CanBeNull]
        public event Action ControlPointsChanged;

        internal void NotifyGroupItemAdded(ControlPoint controlPoint) => GroupItemAdded(controlPoint);

        internal void NotifyGroupItemChanged(ControlPoint controlPoint) => raiseControlPointsChanged(controlPoint);

        internal void NotifyGroupItemRemoved(ControlPoint controlPoint) => GroupItemRemoved(controlPoint);

        private void attachGroupHandlers(ControlPointGroup group)
        {
            group.OwnerInfo = this;
        }

        private void detachGroupHandlers(ControlPointGroup group)
        {
            if (ReferenceEquals(group.OwnerInfo, this))
                group.OwnerInfo = null;
        }

        /// <summary>
        /// Monotonically incremented whenever the set or properties of control points change.
        /// </summary>
        [JsonIgnore]
        public int Version { get; private set; }

        private void raiseControlPointsChanged([CanBeNull] ControlPoint _ = null)
        {
            Version++;
            ControlPointsChanged?.Invoke();
        }

        /// <summary>
        /// All control points grouped by time.
        /// </summary>
        [JsonProperty]
        public IBindableList<ControlPointGroup> Groups => groups;

        protected readonly BindableList<ControlPointGroup> groups = new BindableList<ControlPointGroup>();

        /// <summary>
        /// All timing points.
        /// </summary>
        [JsonProperty]
        public IReadOnlyList<TimingControlPoint> TimingPoints => timingPoints;

        internal SortedList<TimingControlPoint> TimingPointsList => timingPoints;

        private readonly SortedList<TimingControlPoint> timingPoints = new SortedList<TimingControlPoint>(Comparer<TimingControlPoint>.Default);

        /// <summary>
        /// All effect points.
        /// </summary>
        [JsonProperty]
        public IReadOnlyList<EffectControlPoint> EffectPoints => effectPoints;

        internal SortedList<EffectControlPoint> EffectPointsList => effectPoints;

        private readonly SortedList<EffectControlPoint> effectPoints = new SortedList<EffectControlPoint>(Comparer<EffectControlPoint>.Default);

        /// <summary>
        /// All control points, of all types.
        /// </summary>
        [JsonIgnore]
        public IEnumerable<ControlPoint> AllControlPoints
        {
            get
            {
                var list = new List<ControlPoint>();
                for (int i = 0; i < groups.Count; i++)
                {
                    var g = groups[i];
                    int count = g.ControlPointCount;
                    for (int j = 0; j < count; j++)
                        list.Add(g.GetControlPointAt(j));
                }
                return list;
            }
        }

        /// <summary>
        /// Finds the effect control point that is active at <paramref name="time"/>.
        /// </summary>
        /// <param name="time">The time to find the effect control point at.</param>
        /// <returns>The effect control point.</returns>
        [NotNull]
        public EffectControlPoint EffectPointAt(double time) => BinarySearchWithFallback(effectPoints, time, EffectControlPoint.DEFAULT);

        [NotNull]
        public EffectControlPoint EffectPointAt(double time, out double validFrom, out double validUntil)
        {
            if (effectPoints.Count == 0)
            {
                validFrom = double.NegativeInfinity;
                validUntil = double.PositiveInfinity;
                return EffectControlPoint.DEFAULT;
            }

            return binarySearchWithRange(effectPoints, time, EffectControlPoint.DEFAULT, out validFrom, out validUntil);
        }

        /// <summary>
        /// Finds the timing control point that is active at <paramref name="time"/>.
        /// </summary>
        /// <param name="time">The time to find the timing control point at.</param>
        /// <returns>The timing control point.</returns>
        [NotNull]
        public TimingControlPoint TimingPointAt(double time) => BinarySearchWithFallback(timingPoints, time, timingPoints.Count > 0 ? timingPoints[0] : TimingControlPoint.DEFAULT);

        [NotNull]
        public TimingControlPoint TimingPointAt(double time, out double validFrom, out double validUntil)
        {
            int count = timingPoints.Count;

            if (count == 0)
            {
                validFrom = double.NegativeInfinity;
                validUntil = double.PositiveInfinity;
                return TimingControlPoint.DEFAULT;
            }

            if (count == 1)
            {
                validFrom = double.NegativeInfinity;
                validUntil = double.PositiveInfinity;
                return timingPoints[0];
            }

            return binarySearchWithRange(timingPoints, time, timingPoints[0], out validFrom, out validUntil);
        }

        private static T binarySearchWithRange<T>(SortedList<T> list, double time, T fallback, out double validFrom, out double validUntil)
            where T : class, IControlPoint
        {
            int count = list.Count;

            double firstTime = list[0].Time;
            if (time < firstTime)
            {
                validFrom = double.NegativeInfinity;
                validUntil = firstTime;
                return fallback;
            }

            double lastTime = list[^1].Time;
            if (time >= lastTime)
            {
                validFrom = lastTime;
                validUntil = double.PositiveInfinity;
                return list[^1];
            }

            if (count == 1)
            {
                validFrom = double.PositiveInfinity;
                validUntil = double.NegativeInfinity;
                return fallback;
            }

            int index = BinarySearch(list, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            if ((uint)index < (uint)count)
            {
                var point = list[index];
                validFrom = point.Time;
                validUntil = index + 1 < count ? list[index + 1].Time : double.PositiveInfinity;
                return point;
            }

            validFrom = double.PositiveInfinity;
            validUntil = double.NegativeInfinity;
            return fallback;
        }

        /// <summary>
        /// Finds the first timing point that is active strictly after <paramref name="time"/>, or null if no such point exists.
        /// </summary>
        /// <param name="time">The time after which to find the timing control point.</param>
        /// <returns>The timing control point.</returns>
        [CanBeNull]
        public TimingControlPoint TimingPointAfter(double time)
        {
            int index = BinarySearch(timingPoints, time, EqualitySelection.Rightmost);
            index = index < 0 ? ~index : index + 1;
            return (uint)index < (uint)timingPoints.Count ? timingPoints[index] : null;
        }

        private int cachedBpmVersion = -1;
        private double cachedBpmMaximum;
        private double cachedBpmMinimum;

        private void ensureBpmCacheValid()
        {
            if (cachedBpmVersion == Version)
                return;

            TimingControlPoint minPoint = null;
            TimingControlPoint maxPoint = null;

            for (int i = 0; i < timingPoints.Count; i++)
            {
                var c = timingPoints[i];
                if (c.BeatLength > 0 && double.IsFinite(c.BeatLength))
                {
                    if (minPoint == null || c.BeatLength < minPoint.BeatLength)
                        minPoint = c;
                    if (maxPoint == null || c.BeatLength > maxPoint.BeatLength)
                        maxPoint = c;
                }
            }

            var fastPoint = minPoint ?? TimingControlPoint.DEFAULT;
            var slowPoint = maxPoint ?? TimingControlPoint.DEFAULT;

            cachedBpmMaximum = fastPoint.BeatLength > 0 && double.IsFinite(fastPoint.BeatLength) ? 60000 / fastPoint.BeatLength : 60000 / TimingControlPoint.DEFAULT_BEAT_LENGTH;
            cachedBpmMinimum = slowPoint.BeatLength > 0 && double.IsFinite(slowPoint.BeatLength) ? 60000 / slowPoint.BeatLength : 60000 / TimingControlPoint.DEFAULT_BEAT_LENGTH;
            cachedBpmVersion = Version;
        }

        /// <summary>
        /// Finds the maximum BPM represented by any timing control point.
        /// </summary>
        [JsonIgnore]
        public double BPMMaximum
        {
            get
            {
                ensureBpmCacheValid();
                return cachedBpmMaximum;
            }
        }

        /// <summary>
        /// Finds the minimum BPM represented by any timing control point.
        /// </summary>
        [JsonIgnore]
        public double BPMMinimum
        {
            get
            {
                ensureBpmCacheValid();
                return cachedBpmMinimum;
            }
        }

        /// <summary>
        /// Remove all <see cref="ControlPointGroup"/>s and return to a pristine state.
        /// </summary>
        public virtual void Clear()
        {
            Version++;
            for (int i = 0; i < groups.Count; i++)
                detachGroupHandlers(groups[i]);
            groups.Clear();
            timingPoints.Clear();
            effectPoints.Clear();
        }

        /// <summary>
        /// Add a new <see cref="ControlPoint"/>. Note that the provided control point may not be added if the correct state is already present at the provided time.
        /// </summary>
        /// <param name="time">The time at which the control point should be added.</param>
        /// <param name="controlPoint">The control point to add.</param>
        /// <returns>Whether the control point was added.</returns>
        public bool Add(double time, ControlPoint controlPoint)
        {
            if (CheckAlreadyExisting(time, controlPoint))
                return false;

            GroupAt(time, true).Add(controlPoint);
            return true;
        }

        internal bool TryAddToGroup(double time, ControlPoint controlPoint, ref ControlPointGroup cachedGroup, ref bool isNewGroup)
        {
            if (CheckAlreadyExisting(time, controlPoint))
                return false;

            if (cachedGroup == null)
                cachedGroup = groupAt(time, true, out isNewGroup);

            if (isNewGroup)
                cachedGroup.AddFast(controlPoint);
            else
                cachedGroup.Add(controlPoint);

            return true;
        }

        public ControlPointGroup GroupAt(double time, bool addIfNotExisting = false)
            => groupAt(time, addIfNotExisting, out _);

        private ControlPointGroup groupAt(double time, bool addIfNotExisting, out bool isNewGroup)
        {
            int i = findGroupIndex(time);

            if (i >= 0)
            {
                isNewGroup = false;
                return groups[i];
            }

            if (addIfNotExisting)
            {
                var newGroup = new ControlPointGroup(time);
                attachGroupHandlers(newGroup);

                int insertIndex = ~i;
                if (insertIndex == groups.Count)
                    groups.Add(newGroup);
                else
                    groups.Insert(insertIndex, newGroup);

                isNewGroup = true;
                return newGroup;
            }

            isNewGroup = false;
            return null;
        }

        private int findGroupIndex(double time)
        {
            int n = groups.Count;
            if (n == 0) return -1;
            if (time < groups[0].Time) return -1;
            if (time == groups[0].Time) return 0;
            if (time > groups[^1].Time) return ~n;
            if (time == groups[^1].Time) return n - 1;

            int l = 0;
            int r = n - 1;

            while (l <= r)
            {
                int pivot = l + ((r - l) >> 1);
                double groupTime = groups[pivot].Time;

                if (groupTime < time)
                    l = pivot + 1;
                else if (groupTime > time)
                    r = pivot - 1;
                else
                    return pivot;
            }

            return ~l;
        }

        public void RemoveGroup(ControlPointGroup group)
        {
            if (group == null)
                return;

            for (int i = group.ControlPointCount - 1; i >= 0; i--)
                group.Remove(group.GetControlPointAt(i));

            detachGroupHandlers(group);

            groups.Remove(group);
            Version++;
        }

        /// <summary>
        /// Returns the time on the given beat divisor closest to the given time.
        /// </summary>
        /// <param name="time">The time to find the closest snapped time to.</param>
        /// <param name="beatDivisor">The beat divisor to snap to.</param>
        /// <param name="referenceTime">An optional reference point to use for timing point lookup.</param>
        public double GetClosestSnappedTime(double time, int beatDivisor, double? referenceTime = null)
        {
            if (!double.IsFinite(time))
                return 0;

            beatDivisor = Math.Max(1, beatDivisor);

            var timingPoint = TimingPointAt(referenceTime ?? time);
            double snappedTime = getClosestPositiveSnappedTime(timingPoint, time, beatDivisor);

            if (Math.Abs(snappedTime - timingPoint.Time) < 1e-4)
                snappedTime = timingPoint.Time;

            if (referenceTime.HasValue)
                return snappedTime;

            // If there is a timing point right after the given time, we should check if it is closer than the snapped time and snap to it.
            var timingPointAfter = TimingPointAfter(time);
            if (timingPointAfter != null)
            {
                if (Math.Abs(snappedTime - timingPointAfter.Time) < 1e-4)
                    return timingPointAfter.Time;

                if (Math.Abs(time - timingPointAfter.Time) < Math.Abs(time - snappedTime))
                    return timingPointAfter.Time;
            }

            return snappedTime;
        }

        /// <summary>
        /// Returns the time on *ANY* valid beat divisor, favouring the divisor closest to the given time.
        /// </summary>
        /// <param name="time">The time to find the closest snapped time to.</param>
        public double GetClosestSnappedTime(double time) => GetClosestSnappedTime(time, GetClosestBeatDivisor(time));

        /// <summary>
        /// Returns the beat snap divisor closest to the given time. If two are equally close, the smallest divisor is returned.
        /// </summary>
        /// <param name="time">The time to find the closest beat snap divisor to.</param>
        /// <param name="referenceTime">An optional reference point to use for timing point lookup.</param>
        public int GetClosestBeatDivisor(double time, double? referenceTime = null)
        {
            if (!double.IsFinite(time))
                return 1;

            TimingControlPoint timingPoint = TimingPointAt(referenceTime ?? time);

            int closestDivisor = 0;
            double closestTime = double.MaxValue;

            // `getClosestSnappedTime()` only returns positive time values.
            // due to that, if `time` is allowed to be negative, the loop lower below could return bogus results
            // as the "snapped time" will not necessarily be "closest" at that point.
            // compensate for this by moving `time` by enough beat lengths to go back to the positives.
            double timingBeatLength = timingPoint.BeatLength > 0 && double.IsFinite(timingPoint.BeatLength) ? timingPoint.BeatLength : TimingControlPoint.DEFAULT_BEAT_LENGTH;

            if (time < 0)
            {
                int offsetBeats = (int)Math.Ceiling(-time / timingBeatLength);
                time += offsetBeats * timingBeatLength;
            }

            foreach (int divisor in BindableBeatDivisor.PREDEFINED_DIVISORS)
            {
                double distanceFromSnap = Math.Abs(time - getClosestPositiveSnappedTime(timingPoint, time, divisor));

                if (Precision.DefinitelyBigger(closestTime, distanceFromSnap))
                {
                    closestDivisor = divisor;
                    closestTime = distanceFromSnap;
                }
            }

            return closestDivisor;
        }

        private static double getClosestPositiveSnappedTime(TimingControlPoint timingPoint, double time, int beatDivisor)
        {
            beatDivisor = Math.Max(1, beatDivisor);
            double timingBeatLength = timingPoint.BeatLength > 0 && double.IsFinite(timingPoint.BeatLength) ? timingPoint.BeatLength : TimingControlPoint.DEFAULT_BEAT_LENGTH;
            double beatLength = timingBeatLength / beatDivisor;
            double beats = (Math.Max(time, 0) - timingPoint.Time) / beatLength;

            if (!double.IsFinite(beats))
                return Math.Max(time, 0);

            int roundedBeats = (int)Math.Clamp(Math.Round(beats, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

            int fullBeats = roundedBeats / beatDivisor;
            int subBeats = roundedBeats % beatDivisor;
            double snappedTime = timingPoint.Time + fullBeats * timingBeatLength + (subBeats * timingBeatLength) / beatDivisor;

            if (Math.Abs(snappedTime) < 1e-4)
                snappedTime = 0;
            else if (Math.Abs(snappedTime - Math.Round(snappedTime)) < 1e-4)
                snappedTime = Math.Round(snappedTime);

            if (snappedTime >= 0)
                return snappedTime;

            snappedTime += beatLength;
            if (Math.Abs(snappedTime) < 1e-4)
                snappedTime = 0;
            else if (Math.Abs(snappedTime - Math.Round(snappedTime)) < 1e-4)
                snappedTime = Math.Round(snappedTime);

            return snappedTime;
        }

        /// <summary>
        /// Binary searches one of the control point lists to find the active control point at <paramref name="time"/>.
        /// Includes logic for returning a specific point when no matching point is found.
        /// </summary>
        /// <param name="list">The list to search.</param>
        /// <param name="time">The time to find the control point at.</param>
        /// <param name="fallback">The control point to use when <paramref name="time"/> is before any control points.</param>
        /// <returns>The active control point at <paramref name="time"/>, or a fallback <see cref="ControlPoint"/> if none found.</returns>
        public static T BinarySearchWithFallback<T>(IReadOnlyList<T> list, double time, T fallback)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            if (list is List<T> concreteList)
                return BinarySearchWithFallback(CollectionsMarshal.AsSpan(concreteList), time, fallback);

            if (list is SortedList<T> sortedList)
                return BinarySearchWithFallback(sortedList, time, fallback);

            return binarySearchWithFallbackSlow(list, time, fallback);
        }

        public static T BinarySearchWithFallback<T>(SortedList<T> list, double time, T fallback)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            int count = list.Count;
            if (count == 0)
                return fallback;

            if (count == 1)
                return time >= list[0].Time ? list[0] : fallback;

            if (time >= list[^1].Time)
                return list[^1];

            if (time < list[0].Time)
                return fallback;

            int index = BinarySearch(list, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return (uint)index < (uint)count ? list[index] : fallback;
        }

        public static T BinarySearchWithFallback<T>(ReadOnlySpan<T> span, double time, T fallback)
            where T : class, IControlPoint
        {
            int count = span.Length;
            if (count == 0)
                return fallback;

            if (count == 1)
                return time >= span[0].Time ? span[0] : fallback;

            if (time >= span[^1].Time)
                return span[^1];

            if (time < span[0].Time)
                return fallback;

            int index = BinarySearch(span, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return (uint)index < (uint)count ? span[index] : fallback;
        }

        private static T binarySearchWithFallbackSlow<T>(IReadOnlyList<T> list, double time, T fallback)
            where T : class, IControlPoint
        {
            int count = list.Count;
            if (count == 0)
                return fallback;

            if (count == 1)
                return time >= list[0].Time ? list[0] : fallback;

            if (time >= list[^1].Time)
                return list[^1];

            if (time < list[0].Time)
                return fallback;

            int index = binarySearchSlow(list, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return (uint)index < (uint)count ? list[index] : fallback;
        }

        /// <summary>
        /// Binary searches one of the control point lists to find the active control point at <paramref name="time"/>.
        /// </summary>
        /// <param name="list">The list to search.</param>
        /// <param name="time">The time to find the control point at.</param>
        /// <returns>The active control point at <paramref name="time"/>. Will return <c>null</c> if there are no control points, or if the time is before the first control point.</returns>
        public static T BinarySearch<T>(IReadOnlyList<T> list, double time)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            if (list is List<T> concreteList)
                return BinarySearch(CollectionsMarshal.AsSpan(concreteList), time);

            if (list is SortedList<T> sortedList)
                return BinarySearch(sortedList, time);

            return binarySearchSlow(list, time);
        }

        public static T BinarySearch<T>(SortedList<T> list, double time)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            int count = list.Count;
            if (count == 0)
                return null;

            if (count == 1)
                return time >= list[0].Time ? list[0] : null;

            if (time >= list[^1].Time)
                return list[^1];

            if (time < list[0].Time)
                return null;

            int index = BinarySearch(list, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return index >= 0 ? list[index] : null;
        }

        public static T BinarySearch<T>(ReadOnlySpan<T> span, double time)
            where T : class, IControlPoint
        {
            int count = span.Length;
            if (count == 0)
                return null;

            if (count == 1)
                return time >= span[0].Time ? span[0] : null;

            if (time >= span[^1].Time)
                return span[^1];

            if (time < span[0].Time)
                return null;

            int index = BinarySearch(span, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return index >= 0 ? span[index] : null;
        }

        private static T binarySearchSlow<T>(IReadOnlyList<T> list, double time)
            where T : class, IControlPoint
        {
            int count = list.Count;
            if (count == 0)
                return null;

            if (count == 1)
                return time >= list[0].Time ? list[0] : null;

            if (time >= list[^1].Time)
                return list[^1];

            if (time < list[0].Time)
                return null;

            int index = binarySearchSlow(list, time, EqualitySelection.Rightmost);

            if (index < 0)
                index = ~index - 1;

            return index >= 0 ? list[index] : null;
        }

        /// <summary>
        /// Binary searches one of the control point lists to find the active control point at <paramref name="time"/>.
        /// </summary>
        /// <param name="list">The list to search.</param>
        /// <param name="time">The time to find the control point at.</param>
        /// <param name="equalitySelection">Determines which index to return if there are multiple exact matches.</param>
        /// <returns>The index of the control point at <paramref name="time"/>. Will return the complement of the index of the control point after <paramref name="time"/> if no exact match is found.</returns>
        public static int BinarySearch<T>(IReadOnlyList<T> list, double time, EqualitySelection equalitySelection)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            if (list is List<T> concreteList)
                return BinarySearch(CollectionsMarshal.AsSpan(concreteList), time, equalitySelection);

            if (list is SortedList<T> sortedList)
                return BinarySearch(sortedList, time, equalitySelection);

            return binarySearchSlow(list, time, equalitySelection);
        }

        public static int BinarySearch<T>(SortedList<T> list, double time, EqualitySelection equalitySelection)
            where T : class, IControlPoint
        {
            ArgumentNullException.ThrowIfNull(list);

            int n = list.Count;

            if (n == 0)
                return -1;

            if (time < list[0].Time)
                return -1;

            if (time > list[^1].Time)
                return ~n;

            int l = 0;
            int r = n - 1;
            bool equalityFound = false;

            while (l <= r)
            {
                int pivot = l + ((r - l) >> 1);
                double itemTime = list[pivot].Time;

                if (itemTime < time)
                    l = pivot + 1;
                else if (itemTime > time)
                    r = pivot - 1;
                else
                {
                    equalityFound = true;

                    switch (equalitySelection)
                    {
                        case EqualitySelection.Leftmost:
                            r = pivot - 1;
                            break;

                        case EqualitySelection.Rightmost:
                            l = pivot + 1;
                            break;

                        default:
                        case EqualitySelection.FirstFound:
                            return pivot;
                    }
                }
            }

            if (!equalityFound) return ~l;

            switch (equalitySelection)
            {
                case EqualitySelection.Leftmost:
                    return l;

                default:
                case EqualitySelection.Rightmost:
                    return l - 1;
            }
        }

        public static int BinarySearch<T>(ReadOnlySpan<T> span, double time, EqualitySelection equalitySelection)
            where T : class, IControlPoint
        {
            int n = span.Length;

            if (n == 0)
                return -1;

            if (time < span[0].Time)
                return -1;

            if (time > span[^1].Time)
                return ~n;

            int l = 0;
            int r = n - 1;
            bool equalityFound = false;

            while (l <= r)
            {
                int pivot = l + ((r - l) >> 1);
                double itemTime = span[pivot].Time;

                if (itemTime < time)
                    l = pivot + 1;
                else if (itemTime > time)
                    r = pivot - 1;
                else
                {
                    equalityFound = true;

                    switch (equalitySelection)
                    {
                        case EqualitySelection.Leftmost:
                            r = pivot - 1;
                            break;

                        case EqualitySelection.Rightmost:
                            l = pivot + 1;
                            break;

                        default:
                        case EqualitySelection.FirstFound:
                            return pivot;
                    }
                }
            }

            if (!equalityFound) return ~l;

            switch (equalitySelection)
            {
                case EqualitySelection.Leftmost:
                    return l;

                default:
                case EqualitySelection.Rightmost:
                    return l - 1;
            }
        }

        private static int binarySearchSlow<T>(IReadOnlyList<T> list, double time, EqualitySelection equalitySelection)
            where T : class, IControlPoint
        {
            int n = list.Count;

            if (n == 0)
                return -1;

            if (time < list[0].Time)
                return -1;

            if (time > list[^1].Time)
                return ~n;

            int l = 0;
            int r = n - 1;
            bool equalityFound = false;

            while (l <= r)
            {
                int pivot = l + ((r - l) >> 1);

                if (list[pivot].Time < time)
                    l = pivot + 1;
                else if (list[pivot].Time > time)
                    r = pivot - 1;
                else
                {
                    equalityFound = true;

                    switch (equalitySelection)
                    {
                        case EqualitySelection.Leftmost:
                            r = pivot - 1;
                            break;

                        case EqualitySelection.Rightmost:
                            l = pivot + 1;
                            break;

                        default:
                        case EqualitySelection.FirstFound:
                            return pivot;
                    }
                }
            }

            if (!equalityFound) return ~l;

            switch (equalitySelection)
            {
                case EqualitySelection.Leftmost:
                    return l;

                default:
                case EqualitySelection.Rightmost:
                    return l - 1;
            }
        }

        /// <summary>
        /// Check whether <paramref name="newPoint"/> should be added.
        /// </summary>
        /// <param name="time">The time to find the timing control point at.</param>
        /// <param name="newPoint">A point to be added.</param>
        /// <returns>Whether the new point should be added.</returns>
        protected virtual bool CheckAlreadyExisting(double time, ControlPoint newPoint)
        {
            ControlPoint existing = null;

            switch (newPoint)
            {
                case TimingControlPoint:
                    // Timing points are a special case and need to be added regardless of fallback availability.
                    existing = BinarySearch(timingPoints, time);
                    break;

                case EffectControlPoint:
                    existing = EffectPointAt(time);
                    break;
            }

            return newPoint?.IsRedundant(existing) == true;
        }

        protected virtual void GroupItemAdded(ControlPoint controlPoint)
        {
            switch (controlPoint)
            {
                case TimingControlPoint typed:
                    timingPoints.Add(typed);
                    break;

                case EffectControlPoint typed:
                    effectPoints.Add(typed);
                    break;

                default:
                    throw new ArgumentException($"A control point of unexpected type {controlPoint.GetType()} was added to this {nameof(ControlPointInfo)}");
            }

            raiseControlPointsChanged();
        }

        protected virtual void GroupItemRemoved(ControlPoint controlPoint)
        {
            switch (controlPoint)
            {
                case TimingControlPoint typed:
                    timingPoints.Remove(typed);
                    break;

                case EffectControlPoint typed:
                    effectPoints.Remove(typed);
                    break;
            }

            raiseControlPointsChanged();
        }

        protected virtual ControlPointInfo CreateInstance() => new ControlPointInfo();

        protected ControlPointGroup CreateAndAddGroup(double time)
        {
            var newGroup = new ControlPointGroup(time);
            attachGroupHandlers(newGroup);

            groups.Add(newGroup);
            return newGroup;
        }

        public virtual ControlPointInfo DeepClone()
        {
            var controlPointInfo = CreateInstance();

            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var newGroup = controlPointInfo.CreateAndAddGroup(group.Time);
                int count = group.ControlPointCount;

                for (int j = 0; j < count; j++)
                    newGroup.AddFast(group.GetControlPointAt(j).DeepClone());
            }

            return controlPointInfo;
        }
    }

    public enum EqualitySelection
    {
        FirstFound,
        Leftmost,
        Rightmost
    }
}
