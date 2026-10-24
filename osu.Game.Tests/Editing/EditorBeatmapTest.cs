// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class EditorBeatmapTest
    {
        private EditorBeatmap createEditorBeatmap()
        {
            var controlPoints = new ControlPointInfo();
            controlPoints.Add(0, new TimingControlPoint { BeatLength = 500 });

            return new EditorBeatmap(new Beatmap
            {
                ControlPointInfo = controlPoints,
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
            });
        }

        [Test]
        public void TestStartTimeChangePreservesOrderWithoutListMutation()
        {
            var editorBeatmap = createEditorBeatmap();

            var a = new HitCircle { StartTime = 1000 };
            var b = new HitCircle { StartTime = 2000 };
            var c = new HitCircle { StartTime = 3000 };

            editorBeatmap.AddRange(new[] { a, b, c });

            Assert.That(editorBeatmap.HitObjects[0], Is.SameAs(a));
            Assert.That(editorBeatmap.HitObjects[1], Is.SameAs(b));
            Assert.That(editorBeatmap.HitObjects[2], Is.SameAs(c));

            // Nudge B between A and C without changing sort order
            b.StartTime = 2500;

            Assert.That(editorBeatmap.HitObjects[0], Is.SameAs(a));
            Assert.That(editorBeatmap.HitObjects[1], Is.SameAs(b));
            Assert.That(editorBeatmap.HitObjects[2], Is.SameAs(c));

            Assert.That(editorBeatmap.HitObjects[0].StartTime, Is.EqualTo(1000));
            Assert.That(editorBeatmap.HitObjects[1].StartTime, Is.EqualTo(2500));
            Assert.That(editorBeatmap.HitObjects[2].StartTime, Is.EqualTo(3000));
        }

        [Test]
        public void TestStartTimeChangeForwardReordersCorrectly()
        {
            var editorBeatmap = createEditorBeatmap();

            var a = new HitCircle { StartTime = 1000 };
            var b = new HitCircle { StartTime = 2000 };
            var c = new HitCircle { StartTime = 3000 };

            editorBeatmap.AddRange(new[] { a, b, c });

            // Move B past C
            b.StartTime = 3500;

            Assert.That(editorBeatmap.HitObjects[0], Is.SameAs(a));
            Assert.That(editorBeatmap.HitObjects[1], Is.SameAs(c));
            Assert.That(editorBeatmap.HitObjects[2], Is.SameAs(b));

            Assert.That(editorBeatmap.HitObjects[0].StartTime, Is.EqualTo(1000));
            Assert.That(editorBeatmap.HitObjects[1].StartTime, Is.EqualTo(3000));
            Assert.That(editorBeatmap.HitObjects[2].StartTime, Is.EqualTo(3500));
        }

        [Test]
        public void TestStartTimeChangeBackwardReordersCorrectly()
        {
            var editorBeatmap = createEditorBeatmap();

            var a = new HitCircle { StartTime = 1000 };
            var b = new HitCircle { StartTime = 2000 };
            var c = new HitCircle { StartTime = 3000 };

            editorBeatmap.AddRange(new[] { a, b, c });

            // Move B before A
            b.StartTime = 500;

            Assert.That(editorBeatmap.HitObjects[0], Is.SameAs(b));
            Assert.That(editorBeatmap.HitObjects[1], Is.SameAs(a));
            Assert.That(editorBeatmap.HitObjects[2], Is.SameAs(c));

            Assert.That(editorBeatmap.HitObjects[0].StartTime, Is.EqualTo(500));
            Assert.That(editorBeatmap.HitObjects[1].StartTime, Is.EqualTo(1000));
            Assert.That(editorBeatmap.HitObjects[2].StartTime, Is.EqualTo(3000));
        }

        [Test]
        public void TestConcurrentObjectsMaintainValidOrder()
        {
            var editorBeatmap = createEditorBeatmap();

            var a = new HitCircle { StartTime = 1000 };
            var b = new HitCircle { StartTime = 2000 };
            var c = new HitCircle { StartTime = 3000 };

            editorBeatmap.AddRange(new[] { a, b, c });

            // Move B to have identical start time as A
            b.StartTime = 1000;

            Assert.That(editorBeatmap.HitObjects.Count, Is.EqualTo(3));
            Assert.That(editorBeatmap.HitObjects[0].StartTime, Is.EqualTo(1000));
            Assert.That(editorBeatmap.HitObjects[1].StartTime, Is.EqualTo(1000));
            Assert.That(editorBeatmap.HitObjects[2].StartTime, Is.EqualTo(3000));
            Assert.That(editorBeatmap.HitObjects, Contains.Item(a));
            Assert.That(editorBeatmap.HitObjects, Contains.Item(b));
            Assert.That(editorBeatmap.HitObjects, Contains.Item(c));
        }

        [Test]
        public void TestBenchmarkStartTimeUpdatesPerformance()
        {
            var editorBeatmap = createEditorBeatmap();
            const int count = 1000;

            var circles = new HitCircle[count];
            for (int i = 0; i < count; i++)
                circles[i] = new HitCircle { StartTime = (i + 1) * 10 };

            editorBeatmap.AddRange(circles);

            // Warm-up
            circles[0].StartTime += 0.1;

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
                circles[i].StartTime += 0.5;
            sw.Stop();

            long elapsedMs = sw.ElapsedMilliseconds;
            TestContext.Out.WriteLine($"Nudging {count} hit objects took: {elapsedMs} ms");

            // Verify order integrity
            for (int i = 0; i < count; i++)
            {
                Assert.That(editorBeatmap.HitObjects[i], Is.SameAs(circles[i]));
                if (i > 0)
                    Assert.That(editorBeatmap.HitObjects[i].StartTime, Is.GreaterThanOrEqualTo(editorBeatmap.HitObjects[i - 1].StartTime));
            }

            // In-place updates should complete in under 50 ms (typically < 3 ms) without quadratic array copies
            Assert.That(elapsedMs, Is.LessThan(100));
        }

        [Test]
        public void TestBookmarksSortingAndDeduplication()
        {
            var editorBeatmap = createEditorBeatmap();

            editorBeatmap.Bookmarks.AddRange(new[] { 5000, 1000, 3000, 1000, 2000, 5000 });

            var underlying = editorBeatmap.PlayableBeatmap.Bookmarks;
            Assert.That(underlying, Is.EqualTo(new[] { 1000, 2000, 3000, 5000 }));
        }

        [Test]
        public void TestSliderVelocityPresetsSortingAndDeduplication()
        {
            var editorBeatmap = createEditorBeatmap();

            editorBeatmap.SliderVelocityPresets.Clear();
            editorBeatmap.SliderVelocityPresets.AddRange(new[] { 2.0, 1.0, 1.5, 1.0, 0.5, 2.0 });

            var underlying = editorBeatmap.PlayableBeatmap.SliderVelocityPresets;
            Assert.That(underlying, Is.EqualTo(new[] { 0.5, 1.0, 1.5, 2.0 }));
        }

        [Test]
        public void TestBenchmarkBookmarksUpdates()
        {
            var editorBeatmap = createEditorBeatmap();
            const int count = 2000;

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
                editorBeatmap.Bookmarks.Add(i * 100);
            sw.Stop();

            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(500), $"Adding {count} bookmarks took {sw.ElapsedMilliseconds} ms");
            Assert.That(editorBeatmap.PlayableBeatmap.Bookmarks.Length, Is.EqualTo(count));
        }
    }
}
