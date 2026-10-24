// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public partial class HitObjectOrderedSelectionContainerTest
    {
        [Test]
        public void TestOrderingIsPreserved()
        {
            var container = new HitObjectOrderedSelectionContainer();

            double[] startTimes = { 500, 100, 400, 200, 300 };

            foreach (double t in startTimes)
                container.Add(new TestSelectionBlueprint(new HitObject { StartTime = t }));

            // Earliest start time is towards the end of Children list so they handle input first
            var orderedTimes = container.Children.Select(c => c.Item.StartTime).ToArray();
            Assert.That(orderedTimes, Is.EqualTo(new double[] { 500, 400, 300, 200, 100 }));
        }

        [Test]
        public void TestRemovalPreservesOrdering()
        {
            var container = new HitObjectOrderedSelectionContainer();

            var bp1 = new TestSelectionBlueprint(new HitObject { StartTime = 100 });
            var bp2 = new TestSelectionBlueprint(new HitObject { StartTime = 200 });
            var bp3 = new TestSelectionBlueprint(new HitObject { StartTime = 300 });
            var bp4 = new TestSelectionBlueprint(new HitObject { StartTime = 400 });

            container.Add(bp1);
            container.Add(bp2);
            container.Add(bp3);
            container.Add(bp4);

            container.Remove(bp2, false);

            var orderedTimes = container.Children.Select(c => c.Item.StartTime).ToArray();
            Assert.That(orderedTimes, Is.EqualTo(new double[] { 400, 300, 100 }));
        }

        [Test]
        public void TestBenchmarkAddRemovePerformance()
        {
            var container = new HitObjectOrderedSelectionContainer();

            const int count = 1000;
            var blueprints = new TestSelectionBlueprint[count];
            var rng = new Random(42);

            for (int i = 0; i < count; i++)
                blueprints[i] = new TestSelectionBlueprint(new HitObject { StartTime = rng.NextDouble() * 100000 });

            var sw = Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
                container.Add(blueprints[i]);

            sw.Stop();
            long addElapsedMs = sw.ElapsedMilliseconds;

            sw.Restart();

            for (int i = count - 1; i >= 0; i--)
                container.Remove(blueprints[i], false);

            sw.Stop();
            long removeElapsedMs = sw.ElapsedMilliseconds;

            TestContext.WriteLine($"Add {count} blueprints: {addElapsedMs} ms, Remove {count} blueprints: {removeElapsedMs} ms");
            Assert.Pass($"Add: {addElapsedMs} ms, Remove: {removeElapsedMs} ms");
        }

        private partial class TestSelectionBlueprint : SelectionBlueprint<HitObject>
        {
            public TestSelectionBlueprint(HitObject item)
                : base(item)
            {
            }
        }
    }
}
