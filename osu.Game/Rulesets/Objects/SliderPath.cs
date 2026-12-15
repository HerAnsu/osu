// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Utils;
using osu.Game.Rulesets.Objects.Types;
using osuTK;

namespace osu.Game.Rulesets.Objects
{
    public class SliderPath
    {
        /// <summary>
        /// The current version of this <see cref="SliderPath"/>. Updated when any change to the path occurs.
        /// </summary>
        [JsonIgnore]
        public IBindable<int> Version => version ??= new Bindable<int>(versionValue);

        private Bindable<int>? version;
        private int versionValue;

        public event Action? Invalidated;

        private double? expectedDistanceValue;
        private Bindable<double?>? expectedDistanceBindable;

        /// <summary>
        /// Direct read of the expected distance without lazily allocating <see cref="ExpectedDistance"/>.
        /// </summary>
        internal double? ExpectedDistanceValue => expectedDistanceValue;

        /// <summary>
        /// The user-set distance of the path. If non-null, <see cref="Distance"/> will match this value,
        /// and the path will be shortened/lengthened to match this length.
        /// </summary>
        public Bindable<double?> ExpectedDistance
        {
            get
            {
                if (expectedDistanceBindable == null)
                {
                    expectedDistanceBindable = new Bindable<double?>(expectedDistanceValue);
                    expectedDistanceBindable.ValueChanged += onExpectedDistanceChanged;
                }

                return expectedDistanceBindable;
            }
        }

        private void onExpectedDistanceChanged(ValueChangedEvent<double?> e)
        {
            expectedDistanceValue = e.NewValue;
            invalidate();
        }

        /// <summary>
        /// Should be used to check whether placement can continue after a user editor operation.
        /// </summary>
        public bool HasValidLengthForPlacement => Precision.DefinitelyBigger(Distance, 0, 1);

        private PointSnapshot[]? sharedControlPoints;
        private PointSnapshot[]? cachedSnapshot;
        private BindableList<PathControlPoint>? controlPointsBindable;
        private bool suppressInvalidation;

        /// <summary>
        /// The control points of the path.
        /// </summary>
        public BindableList<PathControlPoint> ControlPoints
        {
            get
            {
                if (controlPointsBindable == null)
                {
                    var list = new BindableList<PathControlPoint>();

                    if (sharedControlPoints != null && sharedControlPoints.Length > 0)
                    {
                        var onChanged = invalidateAction ??= invalidate;
                        var materialized = new PathControlPoint[sharedControlPoints.Length];

                        for (int i = 0; i < sharedControlPoints.Length; i++)
                        {
                            var snap = sharedControlPoints[i];
                            var cp = new PathControlPoint(snap.Position, snap.Type);
                            cp.Changed += onChanged;
                            materialized[i] = cp;
                        }

                        list.AddRange(materialized);
                        sharedControlPoints = null;
                    }

                    list.CollectionChanged += onControlPointsCollectionChanged;
                    controlPointsBindable = list;
                }

                return controlPointsBindable;
            }
        }

        /// <summary>
        /// Returns the position of the final control point without forcing materialization of <see cref="ControlPoints"/>.
        /// </summary>
        [JsonIgnore]
        public Vector2 LastControlPointPosition
        {
            get
            {
                if (controlPointsBindable != null)
                    return controlPointsBindable[^1].Position;

                return sharedControlPoints![^1].Position;
            }
        }

        private ComputedPathData? computedPath;
        private Action? invalidateAction;

        [ThreadStatic]
        private static PathScratchBuffers? thread_scratch_buffers;

        /// <summary>
        /// Creates a new <see cref="SliderPath"/>.
        /// </summary>
        public SliderPath()
        {
        }

        private void onControlPointsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
        {
            var onChanged = invalidateAction ??= invalidate;

            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Debug.Assert(args.NewItems != null);

                    foreach (object? newItem in args.NewItems)
                        ((PathControlPoint)newItem).Changed += onChanged;

                    break;

                case NotifyCollectionChangedAction.Reset:
                case NotifyCollectionChangedAction.Remove:
                    if (args.OldItems != null)
                    {
                        foreach (object? oldItem in args.OldItems)
                        {
                            if (oldItem is PathControlPoint cp)
                                cp.Changed -= onChanged;
                        }
                    }

                    break;
            }

            invalidate();
        }

        /// <summary>
        /// Copies control points, expected distance, and (when compatible) the immutable precomputed curve cache from <paramref name="source"/>.
        /// </summary>
        public void CopyFrom(SliderPath source)
        {
            ComputedPathData? reusableCache = null;

            if (source.OptimiseCatmull == optimiseCatmull || !source.hasCatmullSegments())
                reusableCache = source.ensureValid();

            PointSnapshot[]? snapshot = source.getOrCreateSnapshot();

            if (controlPointsBindable == null)
            {
                sharedControlPoints = snapshot;
                cachedSnapshot = snapshot;

                if (expectedDistanceBindable != null)
                {
                    suppressInvalidation = true;
                    expectedDistanceBindable.Value = source.expectedDistanceValue;
                    suppressInvalidation = false;
                }
                else
                {
                    expectedDistanceValue = source.expectedDistanceValue;
                }

                computedPath = reusableCache;
                bumpVersionAndNotify();
                return;
            }

            suppressInvalidation = true;

            if (controlPointsBindable.Count > 0)
                controlPointsBindable.Clear();

            if (snapshot != null && snapshot.Length > 0)
            {
                var clonedPoints = new PathControlPoint[snapshot.Length];
                for (int i = 0; i < snapshot.Length; i++)
                {
                    var s = snapshot[i];
                    clonedPoints[i] = new PathControlPoint(s.Position, s.Type);
                }

                controlPointsBindable.AddRange(clonedPoints);
            }

            if (expectedDistanceBindable != null)
                expectedDistanceBindable.Value = source.expectedDistanceValue;
            else
                expectedDistanceValue = source.expectedDistanceValue;

            suppressInvalidation = false;

            cachedSnapshot = snapshot;
            computedPath = reusableCache;
            bumpVersionAndNotify();
        }

        /// <summary>
        /// Reflects all control points and cached path geometry vertically across the X axis (negating Y).
        /// Preserves precomputed arc lengths without re-approximating splines.
        /// </summary>
        public void FlipVertically()
        {
            if (controlPointsBindable != null)
            {
                suppressInvalidation = true;
                for (int i = 0; i < controlPointsBindable.Count; i++)
                {
                    var cp = controlPointsBindable[i];
                    cp.Position = new Vector2(cp.Position.X, -cp.Position.Y);
                }
                suppressInvalidation = false;
                cachedSnapshot = null;
            }
            else if (sharedControlPoints != null)
            {
                var flipped = new PointSnapshot[sharedControlPoints.Length];
                for (int i = 0; i < sharedControlPoints.Length; i++)
                {
                    var s = sharedControlPoints[i];
                    flipped[i] = new PointSnapshot(new Vector2(s.Position.X, -s.Position.Y), s.Type);
                }

                sharedControlPoints = flipped;
                cachedSnapshot = flipped;
            }

            if (computedPath != null)
            {
                var src = computedPath.CalculatedPath;
                var dst = src.Length == 0 ? Array.Empty<Vector2>() : new Vector2[src.Length];
                for (int i = 0; i < src.Length; i++)
                    dst[i] = new Vector2(src[i].X, -src[i].Y);

                computedPath = new ComputedPathData(dst, computedPath.CumulativeLength, computedPath.SegmentEndDistances, computedPath.CalculatedLength, computedPath.PathDistance);
            }

            bumpVersionAndNotify();
        }

        /// <summary>
        /// Reflects all control points and cached path geometry horizontally across the Y axis (negating X).
        /// Preserves precomputed arc lengths without re-approximating splines.
        /// </summary>
        public void FlipHorizontally()
        {
            if (controlPointsBindable != null)
            {
                suppressInvalidation = true;
                for (int i = 0; i < controlPointsBindable.Count; i++)
                {
                    var cp = controlPointsBindable[i];
                    cp.Position = new Vector2(-cp.Position.X, cp.Position.Y);
                }
                suppressInvalidation = false;
                cachedSnapshot = null;
            }
            else if (sharedControlPoints != null)
            {
                var flipped = new PointSnapshot[sharedControlPoints.Length];
                for (int i = 0; i < sharedControlPoints.Length; i++)
                {
                    var s = sharedControlPoints[i];
                    flipped[i] = new PointSnapshot(new Vector2(-s.Position.X, s.Position.Y), s.Type);
                }

                sharedControlPoints = flipped;
                cachedSnapshot = flipped;
            }

            if (computedPath != null)
            {
                var src = computedPath.CalculatedPath;
                var dst = src.Length == 0 ? Array.Empty<Vector2>() : new Vector2[src.Length];
                for (int i = 0; i < src.Length; i++)
                    dst[i] = new Vector2(-src[i].X, src[i].Y);

                computedPath = new ComputedPathData(dst, computedPath.CumulativeLength, computedPath.SegmentEndDistances, computedPath.CalculatedLength, computedPath.PathDistance);
            }

            bumpVersionAndNotify();
        }

        private PointSnapshot[]? getOrCreateSnapshot()
        {
            if (cachedSnapshot != null)
                return cachedSnapshot;

            if (sharedControlPoints != null)
                return cachedSnapshot = sharedControlPoints;

            if (controlPointsBindable == null || controlPointsBindable.Count == 0)
                return null;

            int count = controlPointsBindable.Count;
            var snap = new PointSnapshot[count];
            for (int i = 0; i < count; i++)
            {
                var cp = controlPointsBindable[i];
                snap[i] = new PointSnapshot(cp.Position, cp.Type);
            }

            return cachedSnapshot = snap;
        }

        private bool hasCatmullSegments()
        {
            if (controlPointsBindable != null)
            {
                int count = controlPointsBindable.Count;
                for (int i = 0; i < count; i++)
                {
                    if (controlPointsBindable[i].Type?.Type == SplineType.Catmull)
                        return true;
                }

                return false;
            }

            if (sharedControlPoints != null)
            {
                for (int i = 0; i < sharedControlPoints.Length; i++)
                {
                    if (sharedControlPoints[i].Type?.Type == SplineType.Catmull)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Creates a new <see cref="SliderPath"/> initialised with a list of control points.
        /// </summary>
        /// <param name="controlPoints">An optional set of <see cref="PathControlPoint"/>s to initialise the path with.</param>
        /// <param name="expectedDistance">A user-set distance of the path that may be shorter or longer than the true distance between all control points.
        /// The path will be shortened/lengthened to match this length. If null, the path will use the true distance between all control points.</param>
        [JsonConstructor]
        public SliderPath(PathControlPoint[] controlPoints, double? expectedDistance = null)
        {
            if (controlPoints != null && controlPoints.Length > 0)
                ControlPoints.AddRange(controlPoints);
            expectedDistanceValue = expectedDistance;
        }

        public SliderPath(IReadOnlyList<PathControlPoint> controlPoints, double? expectedDistance = null)
        {
            if (controlPoints != null && controlPoints.Count > 0)
                ControlPoints.AddRange(controlPoints);
            expectedDistanceValue = expectedDistance;
        }

        internal SliderPath(PointSnapshot[] controlPoints, double? expectedDistance = null)
        {
            if (controlPoints.Length > 0)
            {
                sharedControlPoints = controlPoints;
                cachedSnapshot = controlPoints;
            }

            expectedDistanceValue = expectedDistance;
        }

        internal bool IsAlmostZeroLength()
        {
            if (computedPath != null)
                return Precision.AlmostEquals(computedPath.PathDistance, 0);

            var points = sharedControlPoints;
            if (points != null && points.Length >= 2)
            {
                bool expectedOk = !expectedDistanceValue.HasValue
                                  || (double.IsFinite(expectedDistanceValue.Value) && expectedDistanceValue.Value > 1e-3);

                if (expectedOk)
                {
                    int segStart = 0;

                    for (int i = 1; i < points.Length; i++)
                    {
                        if (points[i].Type != null || i == points.Length - 1)
                        {
                            float distSq = Vector2.DistanceSquared(points[segStart].Position, points[i].Position);
                            if (float.IsFinite(distSq) && distSq > 0.01f)
                                return false;

                            segStart = i;
                        }
                    }
                }
            }

            return Precision.AlmostEquals(Distance, 0);
        }

        public SliderPath(PathType type, Vector2[] controlPoints, double? expectedDistance = null)
        {
            if (controlPoints != null && controlPoints.Length > 0)
            {
                var snap = new PointSnapshot[controlPoints.Length];
                for (int i = 0; i < controlPoints.Length; i++)
                    snap[i] = new PointSnapshot(controlPoints[i], i == 0 ? type : null);

                sharedControlPoints = snap;
                cachedSnapshot = snap;
            }

            expectedDistanceValue = expectedDistance;
        }

        /// <summary>
        /// The distance of the path after lengthening/shortening to account for <see cref="ExpectedDistance"/>.
        /// </summary>
        [JsonIgnore]
        public double Distance => ensureValid().PathDistance;

        /// <summary>
        /// The distance of the path prior to lengthening/shortening to account for <see cref="ExpectedDistance"/>.
        /// </summary>
        public double CalculatedDistance => ensureValid().CalculatedLength;

        /// <summary>
        /// Path vertices after lengthening/shortening to account for <see cref="ExpectedDistance"/>.
        /// </summary>
        public IReadOnlyList<Vector2> CalculatedPath => ensureValid().CalculatedPath;

        private bool optimiseCatmull;

        /// <summary>
        /// Whether to optimise Catmull path segments, usually resulting in removing bulbs around stacked knots.
        /// </summary>
        /// <remarks>
        /// This changes the path shape and should therefore not be used.
        /// </remarks>
        public bool OptimiseCatmull
        {
            get => optimiseCatmull;
            set
            {
                optimiseCatmull = value;
                invalidate();
            }
        }

        /// <summary>
        /// Computes the slider path until a given progress that ranges from 0 (beginning of the slider)
        /// to 1 (end of the slider) and stores the generated path in the given list.
        /// </summary>
        /// <param name="path">The list to be filled with the computed path.</param>
        /// <param name="p0">Start progress. Ranges from 0 (beginning of the slider) to 1 (end of the slider).</param>
        /// <param name="p1">End progress. Ranges from 0 (beginning of the slider) to 1 (end of the slider).</param>
        public void GetPathToProgress(List<Vector2> path, double p0, double p1)
        {
            var data = ensureValid();
            var calculatedPath = data.CalculatedPath;
            var cumulativeLength = data.CumulativeLength;

            double d0 = progressToDistance(data, p0);
            double d1 = progressToDistance(data, p1);

            path.Clear();

            if (calculatedPath.Length == 0)
            {
                path.Add(Vector2.Zero);
                path.Add(Vector2.Zero);
                return;
            }

            int i;
            if (d0 <= 0)
            {
                i = 0;
            }
            else
            {
                i = indexOfDistance(cumulativeLength, d0);
                while (i > 0 && cumulativeLength[i - 1] >= d0)
                    i--;
            }

            int iEnd;
            if (d1 >= data.CalculatedLength)
            {
                iEnd = calculatedPath.Length;
            }
            else
            {
                iEnd = indexOfDistance(cumulativeLength, d1);
                while (iEnd < calculatedPath.Length && cumulativeLength[iEnd] <= d1)
                    iEnd++;
            }

            int innerCount = Math.Max(0, iEnd - i);
            path.EnsureCapacity(innerCount + 2);

            path.Add(interpolateVertices(calculatedPath, cumulativeLength, i, d0));

            if (innerCount > 0)
            {
                path.AddRange(calculatedPath.AsSpan(i, innerCount));
                i = iEnd;
            }

            path.Add(interpolateVertices(calculatedPath, cumulativeLength, i, d1));
        }

        /// <summary>
        /// Computes the position on the slider at a given progress that ranges from 0 (beginning of the path)
        /// to 1 (end of the path).
        /// </summary>
        /// <param name="progress">Ranges from 0 (beginning of the path) to 1 (end of the path).</param>
        public Vector2 PositionAt(double progress)
        {
            var data = ensureValid();
            var calculatedPath = data.CalculatedPath;

            if (calculatedPath.Length == 0)
                return Vector2.Zero;

            if (progress <= 0 || !double.IsFinite(progress))
                return calculatedPath[0];

            if (progress >= 1)
                return calculatedPath[^1];

            if (calculatedPath.Length == 2)
            {
                if (Precision.AlmostEquals(0, data.PathDistance))
                    return calculatedPath[0];

                float wf = (float)progress;
                Vector2 p0 = calculatedPath[0];
                Vector2 p1 = calculatedPath[1];
                return new Vector2(p0.X + (p1.X - p0.X) * wf, p0.Y + (p1.Y - p0.Y) * wf);
            }

            double d = progress * data.PathDistance;
            return interpolateVertices(calculatedPath, data.CumulativeLength, indexOfDistance(data.CumulativeLength, d), d);
        }

        /// <summary>
        /// Returns the control points belonging to the same segment as the one given.
        /// The first point has a PathType which all other points inherit.
        /// </summary>
        /// <param name="controlPoint">One of the control points in the segment.</param>
        public List<PathControlPoint> PointsInSegment(PathControlPoint controlPoint)
        {
            bool found = false;
            List<PathControlPoint> pointsInCurrentSegment = new List<PathControlPoint>();

            for (int i = 0; i < ControlPoints.Count; i++)
            {
                PathControlPoint point = ControlPoints[i];
                if (point.Type != null)
                {
                    if (!found)
                        pointsInCurrentSegment.Clear();
                    else
                    {
                        pointsInCurrentSegment.Add(point);
                        break;
                    }
                }

                pointsInCurrentSegment.Add(point);

                if (point == controlPoint)
                    found = true;
            }

            return pointsInCurrentSegment;
        }

        /// <summary>
        /// Returns the progress values at which (control point) segments of the path end.
        /// Ranges from 0 (beginning of the path) to 1 (end of the path) to infinity (beyond the end of the path).
        /// </summary>
        /// <remarks>
        /// <see cref="PositionAt"/> truncates the progression values to [0,1],
        /// so you can't use this method in conjunction with that one to retrieve the positions of segment ends beyond the end of the path.
        /// </remarks>
        /// <example>
        /// <para>
        /// In case <see cref="Distance"/> is less than <see cref="CalculatedDistance"/>,
        /// the last segment ends after the end of the path, hence it returns a value greater than 1.
        /// </para>
        /// <para>
        /// In case <see cref="Distance"/> is greater than <see cref="CalculatedDistance"/>,
        /// the last segment ends before the end of the path, hence it returns a value less than 1.
        /// </para>
        /// </example>
        public IEnumerable<double> GetSegmentEnds()
        {
            var data = ensureValid();
            var segmentEndDistances = data.SegmentEndDistances;

            if (segmentEndDistances.Length == 0)
                return Array.Empty<double>();

            double dist = data.PathDistance;
            if (dist <= 0 || !double.IsFinite(dist))
                return new double[segmentEndDistances.Length];

            double[] ends = new double[segmentEndDistances.Length];
            for (int i = 0; i < ends.Length; i++)
                ends[i] = segmentEndDistances[i] / dist;

            return ends;
        }

        private void invalidate()
        {
            if (suppressInvalidation)
                return;

            computedPath = null;
            cachedSnapshot = null;
            bumpVersionAndNotify();
        }

        private void bumpVersionAndNotify()
        {
            versionValue++;
            if (version != null)
                version.Value = versionValue;
            Invalidated?.Invoke();
        }

        private ComputedPathData ensureValid()
        {
            var existing = computedPath;
            if (existing != null)
                return existing;

            var scratch = thread_scratch_buffers ??= new PathScratchBuffers();
            double optimisedLength = calculatePath(scratch.CalculatedPath, scratch.SegmentEnds);
            var data = calculateLength(scratch.CalculatedPath, scratch.CumulativeLength, scratch.SegmentEnds, scratch.SegmentEndDistances, optimisedLength);

            computedPath = data;
            return data;
        }

        private double calculatePath(List<Vector2> calculatedPath, List<int> segmentEnds)
        {
            calculatedPath.Clear();
            segmentEnds.Clear();
            double optimisedLength = 0;

            var bindablePoints = controlPointsBindable;
            var snapshotPoints = sharedControlPoints;
            int controlPointCount = bindablePoints != null ? bindablePoints.Count : (snapshotPoints?.Length ?? 0);
            if (controlPointCount == 0)
                return 0;

            Vector2[]? rentedVertices = null;
            Span<Vector2> vertices = controlPointCount <= 128
                ? stackalloc Vector2[controlPointCount]
                : (rentedVertices = ArrayPool<Vector2>.Shared.Rent(controlPointCount)).AsSpan(0, controlPointCount);

            try
            {
                if (bindablePoints != null)
                {
                    for (int i = 0; i < controlPointCount; i++)
                        vertices[i] = bindablePoints[i].Position;
                }
                else
                {
                    for (int i = 0; i < controlPointCount; i++)
                        vertices[i] = snapshotPoints![i].Position;
                }

                calculatedPath.EnsureCapacity(controlPointCount);

                int start = 0;

                for (int i = 0; i < controlPointCount; i++)
                {
                    PathType? currentType = bindablePoints != null ? bindablePoints[i].Type : snapshotPoints![i].Type;
                    if (currentType == null && i < controlPointCount - 1)
                        continue;

                    // The current vertex ends the segment
                    var segmentVertices = vertices.Slice(start, i - start + 1);
                    PathType? startType = bindablePoints != null ? bindablePoints[start].Type : snapshotPoints![start].Type;
                    var segmentType = startType ?? PathType.LINEAR;

                    // No need to calculate path when there is only 1 vertex
                    if (segmentVertices.Length == 1)
                        calculatedPath.Add(segmentVertices[0]);
                    else if (segmentVertices.Length > 1)
                    {
                        if (segmentType.Type == SplineType.Linear)
                        {
                            bool skipFirst = calculatedPath.Count > 0 && calculatedPath[^1] == segmentVertices[0];
                            ReadOnlySpan<Vector2> subSpan = skipFirst ? segmentVertices.Slice(1) : segmentVertices;
                            calculatedPath.EnsureCapacity(calculatedPath.Count + subSpan.Length);
                            calculatedPath.AddRange(subSpan);
                        }
                        else if (segmentType.Type == SplineType.PerfectCurve && segmentVertices.Length == 3 && tryAppendCircularArc(calculatedPath, segmentVertices))
                        {
                            // Appended directly into calculatedPath with zero allocations.
                        }
                        else
                        {
                            List<Vector2> subPath = calculateSubPath(segmentVertices, segmentType, ref optimisedLength);

                            // Skip the first vertex if it is the same as the last vertex from the previous segment
                            bool skipFirst = calculatedPath.Count > 0 && subPath.Count > 0 && calculatedPath[^1] == subPath[0];
                            ReadOnlySpan<Vector2> subSpan = CollectionsMarshal.AsSpan(subPath);

                            if (skipFirst)
                                subSpan = subSpan.Slice(1);

                            calculatedPath.EnsureCapacity(calculatedPath.Count + subSpan.Length);
                            calculatedPath.AddRange(subSpan);
                        }
                    }

                    if (i > 0)
                    {
                        // Remember the index of the segment end
                        segmentEnds.Add(calculatedPath.Count - 1);
                    }

                    // Start the new segment at the current vertex
                    start = i;
                }
            }
            finally
            {
                if (rentedVertices != null)
                    ArrayPool<Vector2>.Shared.Return(rentedVertices);
            }

            return optimisedLength;
        }

        private static bool tryAppendCircularArc(List<Vector2> target, ReadOnlySpan<Vector2> subControlPoints)
        {
            CircularArcProperties circularArcProperties = new CircularArcProperties(subControlPoints);

            // `PathApproximator` will already internally revert to B-spline if the arc isn't valid.
            if (!circularArcProperties.IsValid)
                return false;

            // taken from https://github.com/ppy/osu-framework/blob/1201e641699a1d50d2f6f9295192dad6263d5820/osu.Framework/Utils/PathApproximator.cs#L181-L186
            int subPoints = (2f * circularArcProperties.Radius <= 0.1f) ? 2 : Math.Max(2, (int)Math.Ceiling(circularArcProperties.ThetaRange / (2.0 * Math.Acos(1f - (0.1f / circularArcProperties.Radius)))));

            // 1000 subpoints requires an arc length of at least ~120 thousand to occur
            // See here for calculations https://www.desmos.com/calculator/umj6jvmcz7
            if (subPoints >= 1000)
                return false;

            double thetaStart = circularArcProperties.ThetaStart;
            double dir = circularArcProperties.Direction;
            double thetaRange = circularArcProperties.ThetaRange;
            double radius = circularArcProperties.Radius;
            float centreX = circularArcProperties.Centre.X;
            float centreY = circularArcProperties.Centre.Y;

            (double curSin, double curCos) = Math.SinCos(thetaStart);
            Vector2 firstVertex = new Vector2(centreX + (float)(curCos * radius), centreY + (float)(curSin * radius));
            bool skipFirst = target.Count > 0 && target[^1] == firstVertex;
            int startIndex = skipFirst ? 1 : 0;
            int countToAdd = subPoints - startIndex;

            target.EnsureCapacity(target.Count + countToAdd);

            double step = dir * thetaRange / (subPoints - 1);
            (double stepSin, double stepCos) = Math.SinCos(step);

            if (!skipFirst)
                target.Add(firstVertex);

            int lastIndex = subPoints - 1;

            for (int i = 1; i < lastIndex; i++)
            {
                double nextCos = curCos * stepCos - curSin * stepSin;
                double nextSin = curSin * stepCos + curCos * stepSin;
                curCos = nextCos;
                curSin = nextSin;

                target.Add(new Vector2(centreX + (float)(curCos * radius), centreY + (float)(curSin * radius)));
            }

            if (lastIndex >= startIndex)
            {
                (double endSin, double endCos) = Math.SinCos(thetaStart + dir * thetaRange);
                target.Add(new Vector2(centreX + (float)(endCos * radius), centreY + (float)(endSin * radius)));
            }

            return true;
        }

        private List<Vector2> calculateSubPath(ReadOnlySpan<Vector2> subControlPoints, PathType type, ref double optimisedLength)
        {
            switch (type.Type)
            {
                case SplineType.Linear:
                    return PathApproximator.LinearToPiecewiseLinear(subControlPoints);

                case SplineType.PerfectCurve:
                {
                    if (subControlPoints.Length != 3)
                        break;

                    CircularArcProperties circularArcProperties = new CircularArcProperties(subControlPoints);

                    // `PathApproximator` will already internally revert to B-spline if the arc isn't valid.
                    if (!circularArcProperties.IsValid)
                        break;

                    // taken from https://github.com/ppy/osu-framework/blob/1201e641699a1d50d2f6f9295192dad6263d5820/osu.Framework/Utils/PathApproximator.cs#L181-L186
                    int subPoints = (2f * circularArcProperties.Radius <= 0.1f) ? 2 : Math.Max(2, (int)Math.Ceiling(circularArcProperties.ThetaRange / (2.0 * Math.Acos(1f - (0.1f / circularArcProperties.Radius)))));

                    // 1000 subpoints requires an arc length of at least ~120 thousand to occur
                    // See here for calculations https://www.desmos.com/calculator/umj6jvmcz7
                    if (subPoints >= 1000)
                        break;

                    List<Vector2> subPath = PathApproximator.CircularArcToPiecewiseLinear(subControlPoints);

                    // If for some reason a circular arc could not be fit to the 3 given points, fall back to a numerically stable bezier approximation.
                    if (subPath.Count == 0)
                        break;

                    return subPath;
                }

                case SplineType.Catmull:
                {
                    List<Vector2> subPath = PathApproximator.CatmullToPiecewiseLinear(subControlPoints);

                    if (!OptimiseCatmull)
                        return subPath;

                    // At draw time, osu!stable optimises paths by only keeping piecewise segments that are 6px apart.
                    // For the most part we don't care about this optimisation, and its additional heuristics are hard to reproduce in every implementation.
                    //
                    // However, it matters for Catmull paths which form "bulbs" around sequential knots with identical positions,
                    // so we'll apply a very basic form of the optimisation here and return a length representing the optimised portion.
                    // The returned length is important so that the optimisation doesn't cause the path to get extended to match the value of ExpectedDistance.

                    List<Vector2> optimisedPath = new List<Vector2>(subPath.Count);

                    Vector2? lastStart = null;
                    double lengthRemovedSinceStart = 0;

                    for (int i = 0; i < subPath.Count; i++)
                    {
                        if (lastStart == null)
                        {
                            optimisedPath.Add(subPath[i]);
                            lastStart = subPath[i];
                            continue;
                        }

                        Debug.Assert(i > 0);

                        double distFromStart = Vector2.Distance(lastStart.Value, subPath[i]);
                        lengthRemovedSinceStart += Vector2.Distance(subPath[i - 1], subPath[i]);

                        // See PathApproximator.catmull_detail.
                        const int catmull_detail = 50;
                        const int catmull_segment_length = catmull_detail * 2;

                        // Either 6px from the start, the last vertex at every knot, or the end of the path.
                        if (distFromStart > 6 || (i + 1) % catmull_segment_length == 0 || i == subPath.Count - 1)
                        {
                            optimisedPath.Add(subPath[i]);
                            optimisedLength += lengthRemovedSinceStart - distFromStart;

                            lastStart = null;
                            lengthRemovedSinceStart = 0;
                        }
                    }

                    return optimisedPath;
                }
            }

            return PathApproximator.BSplineToPiecewiseLinear(subControlPoints, type.Degree ?? subControlPoints.Length);
        }

        private ComputedPathData calculateLength(List<Vector2> calculatedPath, List<double> cumulativeLength, List<int> segmentEnds, List<double> segmentEndDistances, double optimisedLength)
        {
            double calculatedLength = optimisedLength;
            cumulativeLength.Clear();
            cumulativeLength.EnsureCapacity(calculatedPath.Count);
            cumulativeLength.Add(0);

            ReadOnlySpan<Vector2> pathSpan = CollectionsMarshal.AsSpan(calculatedPath);

            for (int i = 0; i < pathSpan.Length - 1; i++)
            {
                float dx = pathSpan[i + 1].X - pathSpan[i].X;
                float dy = pathSpan[i + 1].Y - pathSpan[i].Y;
                calculatedLength += MathF.Sqrt(dx * dx + dy * dy);
                cumulativeLength.Add(calculatedLength);
            }

            // Store the distances of the segment ends now, because after shortening the indices may be out of range
            segmentEndDistances.Clear();
            segmentEndDistances.EnsureCapacity(segmentEnds.Count);

            for (int i = 0; i < segmentEnds.Count; i++)
            {
                segmentEndDistances.Add(cumulativeLength[segmentEnds[i]]);
            }

            if (expectedDistanceValue is double expectedDistance && double.IsFinite(expectedDistance) && calculatedLength != expectedDistance)
            {
                expectedDistance = Math.Max(0, expectedDistance);

                // In osu-stable, if the last two path points of a slider are equal, extension is not performed.
                if (calculatedPath.Count >= 2 && calculatedPath[^1] == calculatedPath[^2] && expectedDistance > calculatedLength)
                {
                    cumulativeLength.Add(calculatedLength);
                    return buildComputedPathData(calculatedPath, cumulativeLength, segmentEndDistances, calculatedLength);
                }

                // The last length is always incorrect
                cumulativeLength.RemoveAt(cumulativeLength.Count - 1);

                int pathEndIndex = calculatedPath.Count - 1;

                if (calculatedLength > expectedDistance)
                {
                    // The path will be shortened further, in which case we should trim any more unnecessary lengths and their associated path segments
                    while (cumulativeLength.Count > 0 && cumulativeLength[^1] >= expectedDistance)
                    {
                        cumulativeLength.RemoveAt(cumulativeLength.Count - 1);
                        calculatedPath.RemoveAt(pathEndIndex--);
                    }
                }

                if (pathEndIndex <= 0)
                {
                    // The expected distance is negative or zero
                    // TODO: Perhaps negative path lengths should be disallowed altogether
                    cumulativeLength.Add(0);
                    return buildComputedPathData(calculatedPath, cumulativeLength, segmentEndDistances, calculatedLength);
                }

                // The direction of the segment to shorten or lengthen
                Vector2 diff = calculatedPath[pathEndIndex] - calculatedPath[pathEndIndex - 1];
                float lenSq = diff.LengthSquared;
                Vector2 dir = lenSq > Precision.FLOAT_EPSILON ? diff * (1f / MathF.Sqrt(lenSq)) : Vector2.UnitX;

                calculatedPath[pathEndIndex] = calculatedPath[pathEndIndex - 1] + dir * (float)(expectedDistance - cumulativeLength[^1]);
                cumulativeLength.Add(expectedDistance);
            }

            return buildComputedPathData(calculatedPath, cumulativeLength, segmentEndDistances, calculatedLength);
        }

        private static ComputedPathData buildComputedPathData(List<Vector2> calculatedPath, List<double> cumulativeLength, List<double> segmentEndDistances, double calculatedLength)
        {
            var pathArray = calculatedPath.Count == 0 ? Array.Empty<Vector2>() : calculatedPath.ToArray();
            var lenArray = cumulativeLength.Count == 0 ? Array.Empty<double>() : cumulativeLength.ToArray();
            var segArray = segmentEndDistances.Count == 0 ? Array.Empty<double>() : segmentEndDistances.ToArray();
            double pathDistance = lenArray.Length == 0 ? 0 : lenArray[^1];

            return new ComputedPathData(pathArray, lenArray, segArray, calculatedLength, pathDistance);
        }

        private static int indexOfDistance(double[] cumulativeLength, double d)
        {
            int i = Array.BinarySearch(cumulativeLength, d);
            if (i < 0) i = ~i;

            return i;
        }

        private static double progressToDistance(ComputedPathData data, double progress)
        {
            if (!double.IsFinite(progress))
                return 0;

            return Math.Clamp(progress, 0, 1) * data.PathDistance;
        }

        private static Vector2 interpolateVertices(Vector2[] calculatedPath, double[] cumulativeLength, int i, double d)
        {
            if (calculatedPath.Length == 0)
                return Vector2.Zero;

            if (i <= 0)
                return calculatedPath[0];
            if (i >= calculatedPath.Length)
                return calculatedPath[^1];

            Vector2 p0 = calculatedPath[i - 1];
            Vector2 p1 = calculatedPath[i];

            double d0 = cumulativeLength[i - 1];
            double d1 = cumulativeLength[i];

            // Avoid division by an almost-zero number in case two points are extremely close to each other.
            if (Precision.AlmostEquals(d0, d1))
                return p0;

            double w = (d - d0) / (d1 - d0);
            if (!double.IsFinite(w))
                return p0;

            float wf = (float)w;
            return new Vector2(p0.X + (p1.X - p0.X) * wf, p0.Y + (p1.Y - p0.Y) * wf);
        }

        internal readonly struct PointSnapshot
        {
            public readonly Vector2 Position;
            public readonly PathType? Type;

            public PointSnapshot(Vector2 position, PathType? type)
            {
                Position = position;
                Type = type;
            }
        }

        private sealed class ComputedPathData
        {
            public readonly Vector2[] CalculatedPath;
            public readonly double[] CumulativeLength;
            public readonly double[] SegmentEndDistances;
            public readonly double CalculatedLength;
            public readonly double PathDistance;

            public ComputedPathData(Vector2[] calculatedPath, double[] cumulativeLength, double[] segmentEndDistances, double calculatedLength, double pathDistance)
            {
                CalculatedPath = calculatedPath;
                CumulativeLength = cumulativeLength;
                SegmentEndDistances = segmentEndDistances;
                CalculatedLength = calculatedLength;
                PathDistance = pathDistance;
            }
        }

        private sealed class PathScratchBuffers
        {
            public readonly List<Vector2> CalculatedPath = new List<Vector2>(64);
            public readonly List<double> CumulativeLength = new List<double>(64);
            public readonly List<int> SegmentEnds = new List<int>(8);
            public readonly List<double> SegmentEndDistances = new List<double>(8);
        }
    }
}
