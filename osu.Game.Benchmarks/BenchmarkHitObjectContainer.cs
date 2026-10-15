// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using BenchmarkDotNet.Attributes;
using NUnit.Framework;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.UI;

namespace osu.Game.Benchmarks
{
    public partial class BenchmarkHitObjectContainer : BenchmarkTest
    {
        private HitObjectContainer container = null!;
        private List<TestDrawableHitObject> activeObjects = null!;

        [Params(20, 100)]
        public int ObjectCount { get; set; } = 50;

        public override void SetUp()
        {
            base.SetUp();

            container = new HitObjectContainer();
            activeObjects = new List<TestDrawableHitObject>(ObjectCount);

            for (int i = 0; i < ObjectCount; i++)
            {
                var hitObject = new HitObject { StartTime = i * 100 };
                var drawable = new TestDrawableHitObject(hitObject);
                activeObjects.Add(drawable);
                container.Add(drawable);
            }
        }

        [Benchmark]
        public int Query_AliveObjects_Iterate_100Times()
        {
            int total = 0;
            for (int i = 0; i < 100; i++)
            {
                foreach (var obj in container.AliveObjects)
                    total += (int)obj.HitObject.StartTime;
            }
            return total;
        }

        [Benchmark]
        public double Query_AliveObjects_FirstOrDefault_100Times()
        {
            double sum = 0;
            for (int i = 0; i < 100; i++)
            {
                var first = container.AliveObjects.FirstOrDefault();
                if (first != null)
                    sum += first.HitObject.StartTime;
            }
            return sum;
        }

        [Benchmark]
        public int Add_And_Remove_Objects()
        {
            var tempContainer = new HitObjectContainer();
            var list = new List<TestDrawableHitObject>(50);

            for (int i = 0; i < 50; i++)
            {
                var d = new TestDrawableHitObject(new HitObject { StartTime = (50 - i) * 50 });
                list.Add(d);
                tempContainer.Add(d);
            }

            int count = tempContainer.AliveObjects.Count();

            for (int i = 0; i < 50; i++)
                tempContainer.Remove(list[i]);

            return count;
        }

        [Benchmark]
        public int Dynamic_StartTime_Resort()
        {
            for (int i = 0; i < activeObjects.Count; i++)
                activeObjects[i].HitObject.StartTime += (i % 2 == 0 ? 50 : -50);

            return container.AliveObjects.Count();
        }

        [Test]
        public void TestCorrectness()
        {
            SetUp();

            int sum = Query_AliveObjects_Iterate_100Times();
            Assert.That(sum, Is.GreaterThan(0));

            double firstSum = Query_AliveObjects_FirstOrDefault_100Times();
            Assert.That(firstSum, Is.GreaterThanOrEqualTo(0));

            int count = Add_And_Remove_Objects();
            Assert.That(count, Is.EqualTo(50));

            int sortedCount = Dynamic_StartTime_Resort();
            Assert.That(sortedCount, Is.EqualTo(ObjectCount));
        }

        private partial class TestDrawableHitObject : DrawableHitObject
        {
            public TestDrawableHitObject(HitObject hitObject)
                : base(hitObject)
            {
            }
        }
    }
}
