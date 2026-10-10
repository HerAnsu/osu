// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class VelocityCurveMathTests
    {
        private const double beat_length = 500.0; // 120 BPM

        [Test]
        public void TestSampleCurveLinearProgression()
        {
            var options = new VelocityCurveOptions(
                CurveType: CurveType.Linear,
                StartVelocity: 1.0,
                EndVelocity: 2.0,
                LengthBeats: 4.0,
                StepBeats: 1.0
            );

            var samples = VelocityCurveMath.SampleCurve(beat_length, options);

            // 0, 1, 2, 3, 4 beats -> 5 samples
            Assert.AreEqual(5, samples.Count);
            Assert.AreEqual(1.0, samples[0].Velocity, 1e-3);
            Assert.AreEqual(1.25, samples[1].Velocity, 1e-3);
            Assert.AreEqual(1.5, samples[2].Velocity, 1e-3);
            Assert.AreEqual(1.75, samples[3].Velocity, 1e-3);
            Assert.AreEqual(2.0, samples[4].Velocity, 1e-3);
        }

        [Test]
        public void TestSampleCurveEaseInProducesAcceleration()
        {
            var options = new VelocityCurveOptions(
                CurveType: CurveType.EaseIn,
                StartVelocity: 1.0,
                EndVelocity: 3.0,
                LengthBeats: 2.0,
                StepBeats: 0.5
            );

            var samples = VelocityCurveMath.SampleCurve(beat_length, options);

            Assert.AreEqual(5, samples.Count);
            Assert.AreEqual(1.0, samples[0].Velocity, 1e-3);
            Assert.AreEqual(3.0, samples[4].Velocity, 1e-3);

            // In EaseIn, midpoint velocity (at 50% progress) is 1.0 + (3.0 - 1.0) * 0.25 = 1.5
            Assert.AreEqual(1.5, samples[2].Velocity, 1e-3);
        }

        [Test]
        public void TestSampleStreamPositionsAreBoundedInPlayfield()
        {
            var options = new VelocityCurveOptions(
                Target: VelocityCurveTarget.AcceleratingStream,
                CurveType: CurveType.EaseOut,
                StartVelocity: 0.5,
                EndVelocity: 3.0,
                LengthBeats: 8.0,
                StepBeats: 0.25,
                StreamAngleDeg: 45f,
                StreamCurvatureDeg: 12f,
                StreamBaseSpacing: 60.0
            );

            Vector2 origin = new Vector2(256, 192);
            var placements = VelocityCurveMath.SampleStreamPositions(origin, beat_length, options);

            Assert.Greater(placements.Count, 10);

            foreach (var p in placements)
            {
                Assert.GreaterOrEqual(p.Position.X, 0f, "X position fell outside playfield");
                Assert.LessOrEqual(p.Position.X, 512f, "X position exceeded playfield width");
                Assert.GreaterOrEqual(p.Position.Y, 0f, "Y position fell outside playfield");
                Assert.LessOrEqual(p.Position.Y, 384f, "Y position exceeded playfield height");
            }
        }

        [Test]
        public void TestSampleStreamSpacingScalesWithVelocity()
        {
            // Accelerated stream from 0.5x to 4.0x
            var options = new VelocityCurveOptions(
                Target: VelocityCurveTarget.AcceleratingStream,
                CurveType: CurveType.Linear,
                StartVelocity: 0.5,
                EndVelocity: 4.0,
                LengthBeats: 4.0,
                StepBeats: 1.0,
                StreamAngleDeg: 0f, // purely horizontal to test distance cleanly
                StreamCurvatureDeg: 0f,
                StreamBaseSpacing: 50.0
            );

            var placements = VelocityCurveMath.SampleStreamPositions(new Vector2(20, 100), beat_length, options);

            Assert.AreEqual(5, placements.Count);

            // First step distance (at progress 0.25, velocity = 0.5 + 3.5 * 0.25 = 1.375)
            float dist1 = Vector2.Distance(placements[0].Position, placements[1].Position);
            // Last step distance (at progress 1.0, velocity = 4.0)
            float distLast = Vector2.Distance(placements[3].Position, placements[4].Position);

            Assert.Greater(distLast, dist1, "Later circles in accelerating stream must have greater spacing");
        }

        [TestCase(0.0)]
        [TestCase(-100.0)]
        public void TestBoundaryFalsificationInvalidInputs(double invalidDuration)
        {
            var options = new VelocityCurveOptions(LengthBeats: invalidDuration);
            var samples = VelocityCurveMath.SampleCurve(beat_length, options);
            Assert.IsEmpty(samples);
        }
    }
}
