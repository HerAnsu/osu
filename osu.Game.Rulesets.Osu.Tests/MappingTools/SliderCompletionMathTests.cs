// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class SliderCompletionMathTests
    {
        private const double beat_length = 500.0; // 120 BPM
        private const double slider_multiplier = 1.4;

        [Test]
        public void TestCalculateVelocityMatchesTargetDuration()
        {
            // At 120 BPM (500ms beat), multiplier 1.4:
            // Standard length for 1 beat at 1.0x SV is 100 * 1.4 = 140px.
            // If target duration is 2 beats (1000ms) with length 140px, velocity should be 0.5x.
            var options = new SliderCompletionOptions(
                FreeVariable: FreeVariable.Velocity,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: 2.0,
                TargetLength: 140.0,
                TargetVelocity: 1.0
            );

            var result = SliderCompletionMath.Calculate(beat_length, slider_multiplier, options);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(0.5, result.SliderVelocity, 1e-4);
            Assert.AreEqual(140.0, result.Length, 1e-3);
            Assert.AreEqual(1000.0, result.DurationMs, 1e-2);
            Assert.AreEqual(2.0, result.DurationBeats, 1e-4);
        }

        [Test]
        public void TestCalculateLengthMatchesTargetVelocityAndDuration()
        {
            // For duration 1 beat (500ms) and SV 2.0x, length should be 140 * 2 = 280px.
            var options = new SliderCompletionOptions(
                FreeVariable: FreeVariable.Length,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: 1.0,
                TargetLength: 100.0,
                TargetVelocity: 2.0
            );

            var result = SliderCompletionMath.Calculate(beat_length, slider_multiplier, options);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(280.0, result.Length, 1e-3);
            Assert.AreEqual(2.0, result.SliderVelocity, 1e-4);
            Assert.AreEqual(500.0, result.DurationMs, 1e-2);
            Assert.AreEqual(1.0, result.DurationBeats, 1e-4);
        }

        [Test]
        public void TestCalculateDurationMatchesTargetLengthAndVelocity()
        {
            // For length 280px and SV 1.0x, duration should be 2 beats (1000ms).
            var options = new SliderCompletionOptions(
                FreeVariable: FreeVariable.Duration,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: 1.0,
                TargetLength: 280.0,
                TargetVelocity: 1.0
            );

            var result = SliderCompletionMath.Calculate(beat_length, slider_multiplier, options);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(2.0, result.DurationBeats, 1e-4);
            Assert.AreEqual(1000.0, result.DurationMs, 1e-2);
            Assert.AreEqual(280.0, result.Length, 1e-3);
            Assert.AreEqual(1.0, result.SliderVelocity, 1e-4);
        }

        [Test]
        public void TestRoundTripReversibility()
        {
            // Solve Velocity for 350px over 2.5 beats
            var step1 = SliderCompletionMath.Calculate(beat_length, slider_multiplier, new SliderCompletionOptions(
                FreeVariable: FreeVariable.Velocity,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: 2.5,
                TargetLength: 350.0
            ));
            Assert.IsTrue(step1.IsValid);

            // Using that resolved SV, solve for Length with target duration 2.5 beats
            var step2 = SliderCompletionMath.Calculate(beat_length, slider_multiplier, new SliderCompletionOptions(
                FreeVariable: FreeVariable.Length,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: 2.5,
                TargetVelocity: step1.SliderVelocity
            ));
            Assert.IsTrue(step2.IsValid);
            Assert.AreEqual(350.0, step2.Length, 0.05);

            // Using that resolved Length and SV, solve for Duration
            var step3 = SliderCompletionMath.Calculate(beat_length, slider_multiplier, new SliderCompletionOptions(
                FreeVariable: FreeVariable.Duration,
                DurationUnit: DurationUnit.Beats,
                TargetLength: step2.Length,
                TargetVelocity: step1.SliderVelocity
            ));
            Assert.IsTrue(step3.IsValid);
            Assert.AreEqual(2.5, step3.DurationBeats, 0.01);
        }

        [TestCase(0.0)]
        [TestCase(-100.0)]
        public void TestBoundaryFalsificationInvalidBeatLength(double invalidBeatLength)
        {
            var options = new SliderCompletionOptions();
            var result = SliderCompletionMath.Calculate(invalidBeatLength, slider_multiplier, options);
            Assert.IsFalse(result.IsValid);
            Assert.IsNotNull(result.ErrorMessage);
        }

        [TestCase(0.0)]
        [TestCase(-1.0)]
        public void TestBoundaryFalsificationInvalidMultiplier(double invalidMultiplier)
        {
            var options = new SliderCompletionOptions();
            var result = SliderCompletionMath.Calculate(beat_length, invalidMultiplier, options);
            Assert.IsFalse(result.IsValid);
            Assert.IsNotNull(result.ErrorMessage);
        }

        [TestCase(0.0)]
        [TestCase(-50.0)]
        public void TestBoundaryFalsificationZeroOrNegativeTargetInputs(double invalidInput)
        {
            var options = new SliderCompletionOptions(
                FreeVariable: FreeVariable.Velocity,
                TargetDuration: invalidInput,
                TargetLength: 100.0
            );
            var result = SliderCompletionMath.Calculate(beat_length, slider_multiplier, options);
            Assert.IsFalse(result.IsValid);
        }
    }
}
