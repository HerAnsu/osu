// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Primitives;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class EditorPerformanceBenchmarkTests
    {
        private List<OsuHitObject> testHitObjects = null!;
        private List<Slider> testSliders = null!;
        private Vector2 testQueryPoint;

        [SetUp]
        public void SetUp()
        {
            testHitObjects = new List<OsuHitObject>();
            testSliders = new List<Slider>();
            testQueryPoint = new Vector2(256, 192);

            for (int i = 0; i < 3000; i++)
            {
                double time = i * 150.0;
                float x = (float)(Math.Sin(i) * 200 + 256);
                float y = (float)(Math.Cos(i) * 150 + 192);

                if (i % 3 == 0)
                {
                    var slider = new Slider
                    {
                        StartTime = time,
                        Position = new Vector2(x, y),
                        Path = new SliderPath([
                            new PathControlPoint(Vector2.Zero, PathType.BEZIER),
                            new PathControlPoint(new Vector2(50, 25)),
                            new PathControlPoint(new Vector2(100, 0))
                        ], 150.0)
                    };
                    slider.ApplyDefaults(new ControlPointInfo(), new osu.Game.Beatmaps.BeatmapDifficulty());
                    testHitObjects.Add(slider);
                    testSliders.Add(slider);
                }
                else
                {
                    var circle = new HitCircle
                    {
                        StartTime = time,
                        Position = new Vector2(x, y)
                    };
                    circle.ApplyDefaults(new ControlPointInfo(), new osu.Game.Beatmaps.BeatmapDifficulty());
                    testHitObjects.Add(circle);
                }
            }
        }

        [Test]
        public void BenchmarkGeometryExtensionsSliderBoundingBox()
        {
            // Warmup
            foreach (var slider in testSliders.Take(50))
                _ = slider.GetBoundingBox();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                var s = testSliders[i % testSliders.Count];
                _ = s.GetBoundingBox();
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkGeometryExtensionsSliderBoundingBox] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes ({(double)totalAlloc / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkGeometryExtensionsSliderDistanceTo()
        {
            // Warmup
            foreach (var slider in testSliders.Take(50))
                _ = slider.DistanceTo(testQueryPoint);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                var s = testSliders[i % testSliders.Count];
                _ = s.DistanceTo(testQueryPoint);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkGeometryExtensionsSliderDistanceTo] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes ({(double)totalAlloc / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkGeometryUtilsSurroundingQuad()
        {
            var selectionSample = testHitObjects.Take(100).Cast<IHasPosition>().ToList();

            // Warmup
            _ = GeometryUtils.GetSurroundingQuad(selectionSample);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                _ = GeometryUtils.GetSurroundingQuad(selectionSample);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkGeometryUtilsSurroundingQuad] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes ({(double)totalAlloc / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkHitObjectTemporalUtilsGetVisible()
        {
            double curTime = 150000.0; // in the middle of the beatmap

            // Warmup
            _ = testHitObjects.GetVisibleHitObjects(curTime);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                _ = testHitObjects.GetVisibleHitObjects(curTime + (i % 20) * 100);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkHitObjectTemporalUtilsGetVisible] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes ({(double)totalAlloc / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkHitObjectTemporalUtilsGetRecent()
        {
            double curTime = 150000.0;

            // Warmup
            _ = testHitObjects.GetRecentHitObjects(curTime, 8);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                _ = testHitObjects.GetRecentHitObjects(curTime + (i % 20) * 100, 8);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkHitObjectTemporalUtilsGetRecent] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes ({(double)totalAlloc / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkFindInsertionIndex()
        {
            // Linear vs binary search simulation on 3000 items
            var list = testHitObjects.Cast<HitObject>().ToList();

            // Warmup
            for (int i = 0; i < 50; i++)
                _ = linearFindInsertionIndex(list, i * 300.0);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 2000;
            for (int i = 0; i < iterations; i++)
            {
                double targetTime = (i * 137.5) % 450000.0;
                _ = linearFindInsertionIndex(list, targetTime);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkFindInsertionIndex - Baseline Linear] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes");
        }

        [Test]
        public void BenchmarkFindInsertionIndexBinarySearch()
        {
            var list = testHitObjects.Cast<HitObject>().ToList();

            // Warmup
            for (int i = 0; i < 50; i++)
                _ = binaryFindInsertionIndex(list, i * 300.0);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            int iterations = 2000;
            for (int i = 0; i < iterations; i++)
            {
                double targetTime = (i * 137.5) % 450000.0;
                _ = binaryFindInsertionIndex(list, targetTime);
            }

            sw.Stop();
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAlloc = allocAfter - allocBefore;

            TestContext.WriteLine($"[BenchmarkFindInsertionIndex - Binary Search] Iterations: {iterations}, Elapsed: {sw.ElapsedMilliseconds} ms ({sw.ElapsedTicks} ticks), Allocated: {totalAlloc:N0} bytes");
        }

        [Test]
        public void TestBinaryFindInsertionIndexEquivalence()
        {
            var list = testHitObjects.Cast<HitObject>().ToList();

            for (double t = -100; t < 500000; t += 37.5)
            {
                int linear = linearFindInsertionIndex(list, t);
                int binary = binaryFindInsertionIndex(list, t);
                Assert.That(binary, Is.EqualTo(linear), $"Mismatch at time {t}");
            }
        }

        private static int linearFindInsertionIndex(IReadOnlyList<HitObject> list, double startTime)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].StartTime > startTime)
                    return i - 1;
            }

            return list.Count - 1;
        }

        private static int binaryFindInsertionIndex(IReadOnlyList<HitObject> list, double startTime)
        {
            int low = 0;
            int high = list.Count - 1;
            int result = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (list[mid].StartTime <= startTime)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result;
        }

        [Test]
        public void BenchmarkCanMergeBaselineVsOptimized()
        {
            var objects = testHitObjects.Take(50).ToList();

            // Baseline: LINQ Zip + Skip + Any
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeBaseline = GC.GetAllocatedBytesForCurrentThread();
            var swBaseline = Stopwatch.StartNew();
            int iterations = 5000;
            for (int i = 0; i < iterations; i++)
            {
                _ = canMergeBaseline(objects);
            }
            swBaseline.Stop();
            long totalAllocBaseline = GC.GetAllocatedBytesForCurrentThread() - allocBeforeBaseline;

            // Optimized: indexed loop
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeOpt = GC.GetAllocatedBytesForCurrentThread();
            var swOpt = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                _ = canMergeOptimized(objects);
            }
            swOpt.Stop();
            long totalAllocOpt = GC.GetAllocatedBytesForCurrentThread() - allocBeforeOpt;

            TestContext.WriteLine($"[CanMerge Baseline] Iterations: {iterations}, Elapsed: {swBaseline.ElapsedMilliseconds} ms, Allocated: {totalAllocBaseline:N0} bytes ({(double)totalAllocBaseline / iterations:F1} B/op)");
            TestContext.WriteLine($"[CanMerge Optimized] Iterations: {iterations}, Elapsed: {swOpt.ElapsedMilliseconds} ms, Allocated: {totalAllocOpt:N0} bytes ({(double)totalAllocOpt / iterations:F1} B/op)");

            Assert.That(canMergeOptimized(objects), Is.EqualTo(canMergeBaseline(objects)));
        }

        private static bool canMergeBaseline(IReadOnlyList<OsuHitObject> objects) =>
            objects.Count > 1
            && (objects.Any(h => h is Slider)
                || objects.Zip(objects.Skip(1), (h1, h2) => osu.Framework.Utils.Precision.DefinitelyBigger(Vector2.DistanceSquared(h1.Position, h2.Position), 1)).Any(x => x));

        private static bool canMergeOptimized(IReadOnlyList<OsuHitObject> objects)
        {
            if (objects.Count <= 1)
                return false;

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is Slider)
                    return true;
            }

            for (int i = 0; i < objects.Count - 1; i++)
            {
                if (osu.Framework.Utils.Precision.DefinitelyBigger(Vector2.DistanceSquared(objects[i].Position, objects[i + 1].Position), 1))
                    return true;
            }

            return false;
        }

        [Test]
        public void BenchmarkGetStateFromSelectionBaselineVsOptimized()
        {
            var objects = testHitObjects.Take(100).ToList();

            // Baseline: Any + All
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeBaseline = GC.GetAllocatedBytesForCurrentThread();
            var swBaseline = Stopwatch.StartNew();
            int iterations = 5000;
            for (int i = 0; i < iterations; i++)
            {
                _ = getStateFromSelectionBaseline(objects, h => h is Slider);
            }
            swBaseline.Stop();
            long totalAllocBaseline = GC.GetAllocatedBytesForCurrentThread() - allocBeforeBaseline;

            // Optimized: single pass IReadOnlyList
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeOpt = GC.GetAllocatedBytesForCurrentThread();
            var swOpt = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                _ = getStateFromSelectionOptimized(objects, h => h is Slider);
            }
            swOpt.Stop();
            long totalAllocOpt = GC.GetAllocatedBytesForCurrentThread() - allocBeforeOpt;

            TestContext.WriteLine($"[GetStateFromSelection Baseline] Iterations: {iterations}, Elapsed: {swBaseline.ElapsedMilliseconds} ms, Allocated: {totalAllocBaseline:N0} bytes ({(double)totalAllocBaseline / iterations:F1} B/op)");
            TestContext.WriteLine($"[GetStateFromSelection Optimized] Iterations: {iterations}, Elapsed: {swOpt.ElapsedMilliseconds} ms, Allocated: {totalAllocOpt:N0} bytes ({(double)totalAllocOpt / iterations:F1} B/op)");

            Assert.That(getStateFromSelectionOptimized(objects, h => h is Slider), Is.EqualTo(getStateFromSelectionBaseline(objects, h => h is Slider)));
        }

        private static TernaryState getStateFromSelectionBaseline<TObject>(IEnumerable<TObject> selection, Func<TObject, bool> func)
        {
            if (selection.Any(func))
                return selection.All(func) ? TernaryState.True : TernaryState.Indeterminate;

            return TernaryState.False;
        }

        private static TernaryState getStateFromSelectionOptimized<TObject>(IReadOnlyList<TObject> selection, Func<TObject, bool> func)
        {
            int count = selection.Count;
            if (count == 0)
                return TernaryState.False;

            bool hasAny = false;
            bool hasAll = true;

            for (int i = 0; i < count; i++)
            {
                if (func(selection[i]))
                    hasAny = true;
                else
                    hasAll = false;

                if (hasAny && !hasAll)
                    return TernaryState.Indeterminate;
            }

            if (!hasAny)
                return TernaryState.False;

            return hasAll ? TernaryState.True : TernaryState.False;
        }

        [Test]
        public void BenchmarkSelectionDragFrameBaselineVsOptimized()
        {
            var selectedItems = testHitObjects.Take(50).Cast<HitObject>().ToList();
            var localDelta = new Vector2(5, 5);

            // Baseline simulation of HandleMovement + moveObjects:
            // 1. selectedMovableObjects called in HandleMovement
            // 2. hitObjects.Any check
            // 3. moveSelectionInBounds calls selectedMovableObjects again
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeBaseline = GC.GetAllocatedBytesForCurrentThread();
            var swBaseline = Stopwatch.StartNew();
            int iterations = 1000;
            for (int i = 0; i < iterations; i++)
            {
                var hitObjects = selectedItems.OfType<OsuHitObject>().Where(h => h is not Spinner).ToArray();
                if (hitObjects.Any(h => osu.Framework.Utils.Precision.AlmostEquals(localDelta, -h.StackOffset)))
                    continue;

                foreach (var h in hitObjects)
                    h.Position += localDelta;

                var boundsObjects = selectedItems.OfType<OsuHitObject>().Where(h => h is not Spinner).ToArray();
                _ = GeometryUtils.GetSurroundingQuad(boundsObjects, true);
            }
            swBaseline.Stop();
            long totalAllocBaseline = GC.GetAllocatedBytesForCurrentThread() - allocBeforeBaseline;

            // Optimized: cached movable array + non-allocating loop + reuse in bounds check
            var cachedMovableObjects = selectedItems.OfType<OsuHitObject>().Where(h => h is not Spinner).ToArray();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeOpt = GC.GetAllocatedBytesForCurrentThread();
            var swOpt = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                var hitObjects = cachedMovableObjects;
                bool isStackCancel = false;
                for (int j = 0; j < hitObjects.Length; j++)
                {
                    if (osu.Framework.Utils.Precision.AlmostEquals(localDelta, -hitObjects[j].StackOffset))
                    {
                        isStackCancel = true;
                        break;
                    }
                }
                if (isStackCancel)
                    continue;

                for (int j = 0; j < hitObjects.Length; j++)
                    hitObjects[j].Position += localDelta;

                _ = GeometryUtils.GetSurroundingQuad(hitObjects, true);
            }
            swOpt.Stop();
            long totalAllocOpt = GC.GetAllocatedBytesForCurrentThread() - allocBeforeOpt;

            TestContext.WriteLine($"[SelectionDragFrame Baseline] Iterations: {iterations}, Elapsed: {swBaseline.ElapsedMilliseconds} ms, Allocated: {totalAllocBaseline:N0} bytes ({(double)totalAllocBaseline / iterations:F1} B/op)");
            TestContext.WriteLine($"[SelectionDragFrame Optimized] Iterations: {iterations}, Elapsed: {swOpt.ElapsedMilliseconds} ms, Allocated: {totalAllocOpt:N0} bytes ({(double)totalAllocOpt / iterations:F1} B/op)");
        }

        [Test]
        public void BenchmarkLargeSelectionMembership3000()
        {
            var items = new List<HitObject>(3000);
            for (int i = 0; i < 3000; i++)
                items.Add(new HitCircle { StartTime = i * 100 });

            // Baseline: linear scan in list of 3000 items for 3000 lookups (O(N^2))
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeBaseline = GC.GetAllocatedBytesForCurrentThread();
            var swBaseline = Stopwatch.StartNew();
            int foundBaseline = 0;
            for (int i = 0; i < 3000; i++)
            {
                if (items.Contains(items[i]))
                    foundBaseline++;
            }
            swBaseline.Stop();
            long allocBaseline = GC.GetAllocatedBytesForCurrentThread() - allocBeforeBaseline;

            // Optimized: O(1) hash set lookup
            var itemSet = new HashSet<HitObject>(items);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeOpt = GC.GetAllocatedBytesForCurrentThread();
            var swOpt = Stopwatch.StartNew();
            int foundOpt = 0;
            for (int i = 0; i < 3000; i++)
            {
                if (itemSet.Contains(items[i]))
                    foundOpt++;
            }
            swOpt.Stop();
            long allocOpt = GC.GetAllocatedBytesForCurrentThread() - allocBeforeOpt;

            Assert.AreEqual(foundBaseline, foundOpt);
            TestContext.WriteLine($"[LargeSelectionMembership Baseline (O(N^2))] Elapsed: {swBaseline.ElapsedMilliseconds} ms ({swBaseline.ElapsedTicks} ticks), Allocated: {allocBaseline} bytes");
            TestContext.WriteLine($"[LargeSelectionMembership Optimized (O(1))] Elapsed: {swOpt.ElapsedMilliseconds} ms ({swOpt.ElapsedTicks} ticks), Allocated: {allocOpt} bytes");
        }

        [Test]
        public void BenchmarkLargeSelectionBoundingBox3000()
        {
            var quads = new osu.Framework.Graphics.Primitives.Quad[3000];
            for (int i = 0; i < 3000; i++)
            {
                float x = (i % 64) * 8f;
                float y = (i / 64) * 8f;
                quads[i] = new osu.Framework.Graphics.Primitives.Quad(x, y, 64, 64);
            }

            var matrix = osuTK.Matrix3.CreateScale(1.5f);

            // Baseline: 3000 matrix multiplications per frame
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeBaseline = GC.GetAllocatedBytesForCurrentThread();
            var swBaseline = Stopwatch.StartNew();
            osu.Framework.Graphics.Primitives.RectangleF rectBaseline = default;
            int frames = 60;
            for (int f = 0; f < frames; f++)
            {
                rectBaseline = osu.Framework.Graphics.Primitives.Quad.FromRectangle(new osu.Framework.Graphics.Primitives.RectangleF(quads[0].TopLeft.X * matrix.M11, quads[0].TopLeft.Y * matrix.M22, quads[0].Width * matrix.M11, quads[0].Height * matrix.M22)).AABBFloat;
                for (int i = 1; i < 3000; i++)
                {
                    var transformed = osu.Framework.Graphics.Primitives.Quad.FromRectangle(new osu.Framework.Graphics.Primitives.RectangleF(quads[i].TopLeft.X * matrix.M11, quads[i].TopLeft.Y * matrix.M22, quads[i].Width * matrix.M11, quads[i].Height * matrix.M22)).AABBFloat;
                    rectBaseline = osu.Framework.Graphics.Primitives.RectangleF.Union(rectBaseline, transformed);
                }
            }
            swBaseline.Stop();
            long allocBaseline = GC.GetAllocatedBytesForCurrentThread() - allocBeforeBaseline;

            // Optimized: float min/max in screen space across 3000 quads + single matrix transformation
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long allocBeforeOpt = GC.GetAllocatedBytesForCurrentThread();
            var swOpt = Stopwatch.StartNew();
            osu.Framework.Graphics.Primitives.RectangleF rectOpt = default;
            for (int f = 0; f < frames; f++)
            {
                var first = quads[0].AABBFloat;
                float minX = first.Left;
                float minY = first.Top;
                float maxX = first.Right;
                float maxY = first.Bottom;

                for (int i = 1; i < 3000; i++)
                {
                    var aabb = quads[i].AABBFloat;
                    if (aabb.Left < minX) minX = aabb.Left;
                    if (aabb.Top < minY) minY = aabb.Top;
                    if (aabb.Right > maxX) maxX = aabb.Right;
                    if (aabb.Bottom > maxY) maxY = aabb.Bottom;
                }

                rectOpt = osu.Framework.Graphics.Primitives.Quad.FromRectangle(new osu.Framework.Graphics.Primitives.RectangleF(minX * matrix.M11, minY * matrix.M22, (maxX - minX) * matrix.M11, (maxY - minY) * matrix.M22)).AABBFloat;
            }
            swOpt.Stop();
            long allocOpt = GC.GetAllocatedBytesForCurrentThread() - allocBeforeOpt;

            Assert.AreEqual(rectBaseline.Left, rectOpt.Left, 0.001f);
            Assert.AreEqual(rectOpt.Width, rectBaseline.Width, 0.001f);
            TestContext.WriteLine($"[LargeSelectionBoundingBox Baseline (60 frames)] Elapsed: {swBaseline.ElapsedMilliseconds} ms ({swBaseline.ElapsedTicks} ticks)");
            TestContext.WriteLine($"[LargeSelectionBoundingBox Optimized (60 frames)] Elapsed: {swOpt.ElapsedMilliseconds} ms ({swOpt.ElapsedTicks} ticks)");
        }
    }
}
