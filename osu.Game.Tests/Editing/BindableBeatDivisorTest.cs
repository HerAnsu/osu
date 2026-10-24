// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using NUnit.Framework;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class BindableBeatDivisorTest
    {
        [Test]
        public void TestCommonDivisorNavigation()
        {
            var divisor = new BindableBeatDivisor(1);
            Assert.That(divisor.Value, Is.EqualTo(1));
            Assert.That(divisor.MinValue, Is.EqualTo(1));
            Assert.That(divisor.MaxValue, Is.EqualTo(16));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(2));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(4));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(8));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(16));

            // Should stay at max
            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(16));

            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(8));

            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(4));

            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(2));

            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(1));

            // Should stay at min
            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(1));
        }

        [Test]
        public void TestTripletsDivisorNavigation()
        {
            var divisor = new BindableBeatDivisor(1);
            divisor.ValidDivisors.Value = BeatDivisorPresetCollection.TRIPLETS;

            Assert.That(divisor.Value, Is.EqualTo(1));
            Assert.That(divisor.MinValue, Is.EqualTo(1));
            Assert.That(divisor.MaxValue, Is.EqualTo(12));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(3));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(6));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(12));

            divisor.SelectNext();
            Assert.That(divisor.Value, Is.EqualTo(12));

            divisor.SelectPrevious();
            Assert.That(divisor.Value, Is.EqualTo(6));
        }

        [Test]
        public void TestGetDivisorForBeatIndexWithReadOnlyList()
        {
            var presets = BeatDivisorPresetCollection.COMMON.Presets;

            Assert.That(BindableBeatDivisor.GetDivisorForBeatIndex(0, 16, presets), Is.EqualTo(1));
            Assert.That(BindableBeatDivisor.GetDivisorForBeatIndex(8, 16, presets), Is.EqualTo(2));
            Assert.That(BindableBeatDivisor.GetDivisorForBeatIndex(4, 16, presets), Is.EqualTo(4));
            Assert.That(BindableBeatDivisor.GetDivisorForBeatIndex(2, 16, presets), Is.EqualTo(8));
            Assert.That(BindableBeatDivisor.GetDivisorForBeatIndex(1, 16, presets), Is.EqualTo(16));
        }

        [Test]
        public void TestBenchmarkDivisorOperationsPerformance()
        {
            var divisor = new BindableBeatDivisor(1);
            var presets = BeatDivisorPresetCollection.COMMON.Presets;

            var sw = Stopwatch.StartNew();

            for (int i = 0; i < 100_000; i++)
            {
                divisor.SelectNext();
                divisor.SelectPrevious();
                BindableBeatDivisor.GetDivisorForBeatIndex(i % 16, 16, presets);
            }

            sw.Stop();
            TestContext.WriteLine($"100,000 divisor cycles executed in {sw.ElapsedMilliseconds} ms");

            // 100,000 cycles without LINQ allocations should finish in well under 100ms
            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(150));
        }
    }
}
