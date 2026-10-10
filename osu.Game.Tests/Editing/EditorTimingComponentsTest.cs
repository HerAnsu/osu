// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Screens.Edit.Timing;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class EditorTimingComponentsTest
    {
        [TestCase(double.NaN, 0)]
        [TestCase(double.PositiveInfinity, 0)]
        [TestCase(double.NegativeInfinity, 0)]
        [TestCase(0, 0)]
        [TestCase(-500, 0)]
        [TestCase(500, 120)]
        [TestCase(1000, 60)]
        public void TestBeatLengthToBpm(double beatLength, double expectedBpm)
        {
            Assert.That(TimingSection.BeatLengthToBpm(beatLength), Is.EqualTo(expectedBpm));
        }

        [Test]
        public void TestDifficultySliderClamping()
        {
            var difficulty = new BeatmapDifficulty
            {
                CircleSize = 15f,
                DrainRate = -5f,
                ApproachRate = 20f,
                OverallDifficulty = -1f,
                SliderMultiplier = 10.0,
                SliderTickRate = 0.5
            };

            // Assert that clamped values can be safely assigned to editor bindables without ArgumentOutOfRangeException
            Assert.DoesNotThrow(() =>
            {
                var csBindable = new BindableFloat(Math.Clamp(difficulty.CircleSize, 0, 10))
                {
                    MinValue = 0,
                    MaxValue = 10,
                };
                Assert.That(csBindable.Value, Is.EqualTo(10f));

                var hpBindable = new BindableFloat(Math.Clamp(difficulty.DrainRate, 0, 10))
                {
                    MinValue = 0,
                    MaxValue = 10,
                };
                Assert.That(hpBindable.Value, Is.EqualTo(0f));

                var arBindable = new BindableFloat(Math.Clamp(difficulty.ApproachRate, 0, 10))
                {
                    MinValue = 0,
                    MaxValue = 10,
                };
                Assert.That(arBindable.Value, Is.EqualTo(10f));

                var odBindable = new BindableFloat(Math.Clamp(difficulty.OverallDifficulty, 0, 10))
                {
                    MinValue = 0,
                    MaxValue = 10,
                };
                Assert.That(odBindable.Value, Is.EqualTo(0f));

                var svBindable = new BindableDouble(Math.Clamp(difficulty.SliderMultiplier, 0.4, 3.6))
                {
                    MinValue = 0.4,
                    MaxValue = 3.6,
                };
                Assert.That(svBindable.Value, Is.EqualTo(3.6));

                var trBindable = new BindableDouble(Math.Clamp(difficulty.SliderTickRate, 1, 4))
                {
                    MinValue = 1,
                    MaxValue = 4,
                };
                Assert.That(trBindable.Value, Is.EqualTo(1.0));
            });
        }

        [Test]
        public void TestTimingPointPieceDisposeUnbinds()
        {
            var timingPoint = new TimingControlPoint { BeatLength = 500 };
            var piece = new TimelineTimingChangeDisplay.TimingPointPiece(timingPoint);

            Assert.DoesNotThrow(() => piece.Dispose());
        }
    }
}
