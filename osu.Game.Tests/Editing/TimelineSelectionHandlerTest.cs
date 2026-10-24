// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class TimelineSelectionHandlerTest
    {
        [Test]
        public void TestRangeSelectionAlgorithmMatchesLinq()
        {
            var hitObjects = new List<HitObject>();
            for (int i = 0; i < 2000; i++)
            {
                if (i % 5 == 0)
                {
                    hitObjects.Add(new Slider
                    {
                        StartTime = i * 200,
                        Path = new SliderPath(new[]
                        {
                            new PathControlPoint(),
                            new PathControlPoint(new osuTK.Vector2(100, 0))
                        })
                    });
                }
                else
                {
                    hitObjects.Add(new HitCircle { StartTime = i * 200 });
                }
            }

            // Test various ranges
            (double start, double end)[] testRanges =
            {
                (10000, 15000),
                (0, 5000),
                (390000, 400000),
                (25000, 25000),
                (50000, 50100),
            };

            foreach (var (rangeStart, rangeEnd) in testRanges)
            {
                double maxStartTime = rangeEnd;

                // Expected via LINQ
                var expected = new HashSet<HitObject>(hitObjects.Where(obj =>
                    obj.StartTime >= rangeStart && (obj.StartTime <= maxStartTime || obj.GetEndTime() <= rangeEnd)));

                // Actual via Binary Search algorithm used in TimelineSelectionHandler
                var actual = new HashSet<HitObject>();
                int total = hitObjects.Count;
                int low = 0;
                int high = total - 1;
                int startIndex = 0;

                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    if (hitObjects[mid].StartTime >= rangeStart)
                    {
                        startIndex = mid;
                        high = mid - 1;
                    }
                    else
                    {
                        low = mid + 1;
                    }
                }

                for (int i = startIndex; i < total; i++)
                {
                    var obj = hitObjects[i];
                    if (obj.StartTime > maxStartTime && obj.StartTime > rangeEnd)
                        break;

                    if (obj.StartTime >= rangeStart && (obj.StartTime <= maxStartTime || obj.GetEndTime() <= rangeEnd))
                        actual.Add(obj);
                }

                Assert.That(actual.SetEquals(expected), Is.True, $"Range [{rangeStart}, {rangeEnd}] did not match LINQ reference.");
            }
        }

        [Test]
        public void TestRangeSelectionPerformanceBenchmark()
        {
            const int object_count = 5000;
            var hitObjects = new List<HitObject>(object_count);
            for (int i = 0; i < object_count; i++)
                hitObjects.Add(new HitCircle { StartTime = i * 100 });

            const int iterations = 10000;
            var random = new Random(42);

            var sw = Stopwatch.StartNew();
            int totalSelected = 0;

            for (int iter = 0; iter < iterations; iter++)
            {
                double r1 = random.Next(0, 480000);
                double r2 = r1 + random.Next(1000, 5000);
                double rangeStart = Math.Min(r1, r2);
                double rangeEnd = Math.Max(r1, r2);
                double maxStartTime = rangeEnd;

                int total = hitObjects.Count;
                int low = 0;
                int high = total - 1;
                int startIndex = 0;

                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    if (hitObjects[mid].StartTime >= rangeStart)
                    {
                        startIndex = mid;
                        high = mid - 1;
                    }
                    else
                    {
                        low = mid + 1;
                    }
                }

                for (int i = startIndex; i < total; i++)
                {
                    var obj = hitObjects[i];
                    if (obj.StartTime > maxStartTime && obj.StartTime > rangeEnd)
                        break;

                    if (obj.StartTime >= rangeStart && (obj.StartTime <= maxStartTime || obj.GetEndTime() <= rangeEnd))
                        totalSelected++;
                }
            }

            sw.Stop();
            // 10,000 range selections on 5,000 hit objects should finish in under 100ms
            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(100), $"Benchmark took {sw.ElapsedMilliseconds} ms (total selected: {totalSelected})");
        }

        [Test]
        public void TestControlPointGroupBinarySearchMatchesContains()
        {
            var controlPointInfo = new ControlPointInfo();
            for (int i = 0; i < 500; i++)
                controlPointInfo.Add(i * 500, new TimingControlPoint { BeatLength = 500 });

            var groups = controlPointInfo.Groups;

            // Pick arbitrary groups to test
            for (int i = 0; i < groups.Count; i += 23)
            {
                var selected = groups[i];

                // Binary search logic from ControlPointList.onUndoRedo
                int count = groups.Count;
                int low = 0;
                int high = count - 1;
                bool found = false;

                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    var cur = groups[mid];

                    if (ReferenceEquals(cur, selected))
                    {
                        found = true;
                        break;
                    }

                    if (cur.Time < selected.Time)
                        low = mid + 1;
                    else if (cur.Time > selected.Time)
                        high = mid - 1;
                    else
                    {
                        int left = mid - 1;
                        while (left >= 0 && groups[left].Time == selected.Time)
                        {
                            if (ReferenceEquals(groups[left], selected)) { found = true; break; }
                            left--;
                        }
                        if (found) break;

                        int right = mid + 1;
                        while (right < count && groups[right].Time == selected.Time)
                        {
                            if (ReferenceEquals(groups[right], selected)) { found = true; break; }
                            right++;
                        }
                        break;
                    }
                }

                Assert.That(found, Is.True);
            }

            // Test non-existent group
            var ghostGroup = new ControlPointGroup(999999);
            int ghostLow = 0;
            int ghostHigh = groups.Count - 1;
            bool ghostFound = false;

            while (ghostLow <= ghostHigh)
            {
                int mid = ghostLow + ((ghostHigh - ghostLow) >> 1);
                var cur = groups[mid];

                if (ReferenceEquals(cur, ghostGroup))
                {
                    ghostFound = true;
                    break;
                }

                if (cur.Time < ghostGroup.Time)
                    ghostLow = mid + 1;
                else if (cur.Time > ghostGroup.Time)
                    ghostHigh = mid - 1;
                else
                    break;
            }

            Assert.That(ghostFound, Is.False);
        }
    }
}
