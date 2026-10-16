// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using BenchmarkDotNet.Attributes;
using NUnit.Framework;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Benchmarks
{
    public class BenchmarkGraphRendering : BenchmarkTest
    {
        private float[] sampleValues = null!;
        private SegmentedGraph<float> segmentedGraph = null!;

        public override void SetUp()
        {
            base.SetUp();

            sampleValues = Enumerable.Range(0, 100).Select(i => (float)Math.Sin(i * 0.1)).ToArray();
            segmentedGraph = new SegmentedGraph<float>(4)
            {
                Values = sampleValues
            };
        }

        [Benchmark]
        public string GetComboIndexString_Cached()
        {
            string last = string.Empty;
            for (int i = 0; i < 100; i++)
                last = OsuHitObject.GetComboIndexString(i);
            return last;
        }

        [Benchmark]
        public string GetComboIndexString_Uncached()
        {
            string last = string.Empty;
            for (int i = 0; i < 100; i++)
                last = (i + 1).ToString();
            return last;
        }

        [Benchmark]
        public int SegmentedGraph_TiersCalculation()
        {
            segmentedGraph.Values = sampleValues;
            return segmentedGraph.Values.Length;
        }

        [Test]
        public void TestCorrectness()
        {
            SetUp();

            Assert.That(GetComboIndexString_Cached(), Is.EqualTo("100"));
            Assert.That(GetComboIndexString_Uncached(), Is.EqualTo("100"));
            Assert.That(SegmentedGraph_TiersCalculation(), Is.EqualTo(100));

            for (int i = 0; i < 300; i++)
                Assert.That(OsuHitObject.GetComboIndexString(i), Is.EqualTo((i + 1).ToString()));
        }
    }
}
