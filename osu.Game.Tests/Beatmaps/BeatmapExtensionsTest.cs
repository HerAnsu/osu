// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Tests.Beatmaps
{
    public class BeatmapExtensionsTest
    {
        [Test]
        public void TestLengthCalculations()
        {
            var beatmap = new Beatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 5_000 },
                    new HitCircle { StartTime = 300_000 },
                    new Spinner { StartTime = 280_000, Duration = 40_000 }
                },
                Breaks =
                {
                    new BreakPeriod(50_000, 75_000),
                    new BreakPeriod(100_000, 150_000),
                }
            };

            Assert.That(beatmap.CalculatePlayableBounds(), Is.EqualTo((5_000, 320_000)));
            Assert.That(beatmap.CalculatePlayableLength(), Is.EqualTo(315_000)); // 320_000 - 5_000
            Assert.That(beatmap.CalculateDrainLength(), Is.EqualTo(240_000)); // 315_000 - (25_000 + 50_000) = 315_000 - 75_000
        }

        [Test]
        public void TestDrainLengthCannotGoNegative()
        {
            var beatmap = new Beatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 5_000 },
                    new HitCircle { StartTime = 300_000 },
                    new Spinner { StartTime = 280_000, Duration = 40_000 }
                },
                Breaks =
                {
                    new BreakPeriod(0, 350_000),
                }
            };

            Assert.That(beatmap.CalculatePlayableBounds(), Is.EqualTo((5_000, 320_000)));
            Assert.That(beatmap.CalculatePlayableLength(), Is.EqualTo(315_000)); // 320_000 - 5_000
            Assert.That(beatmap.CalculateDrainLength(), Is.EqualTo(0)); // break period encompasses entire beatmap
        }

        [Test]
        public void TestGetMostCommonBeatLength_ZeroTimingPoints()
        {
            var beatmap = new Beatmap();
            Assert.That(beatmap.GetMostCommonBeatLength(), Is.EqualTo(TimingControlPoint.DEFAULT_BEAT_LENGTH));
        }

        [Test]
        public void TestGetMostCommonBeatLength_SingleTimingPoint()
        {
            var beatmap = new Beatmap();
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            Assert.That(beatmap.GetMostCommonBeatLength(), Is.EqualTo(500));
        }

        [Test]
        public void TestGetMostCommonBeatLength_MultipleSameTimingPoints()
        {
            var beatmap = new Beatmap();
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 333.333333 });
            beatmap.ControlPointInfo.Add(10_000, new TimingControlPoint { BeatLength = 333.333333 });
            beatmap.ControlPointInfo.Add(20_000, new TimingControlPoint { BeatLength = 333.333333 });
            Assert.That(beatmap.GetMostCommonBeatLength(), Is.EqualTo(333.333333));
        }

        [Test]
        public void TestGetMostCommonBeatLength_MultipleDifferentTimingPoints()
        {
            var beatmap = new Beatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 0 },
                    new HitCircle { StartTime = 50_000 }
                }
            };

            // 0 - 10_000: 500ms (10_000ms duration)
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            // 10_000 - 50_000: 250ms (40_000ms duration)
            beatmap.ControlPointInfo.Add(10_000, new TimingControlPoint { BeatLength = 250 });

            Assert.That(beatmap.GetMostCommonBeatLength(), Is.EqualTo(250));
        }

        [Test]
        public void TestGetMostCommonBeatLength_TimingPointPastLastObject()
        {
            var beatmap = new Beatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 0 },
                    new HitCircle { StartTime = 10_000 }
                }
            };

            // 0 - 10_000: 500ms (10_000ms duration)
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            // 15_000: past last hitobject (duration 0)
            beatmap.ControlPointInfo.Add(15_000, new TimingControlPoint { BeatLength = 250 });

            Assert.That(beatmap.GetMostCommonBeatLength(), Is.EqualTo(500));
        }

        [Test]
        public void TestTotalBreakTime()
        {
            var beatmap = new Beatmap
            {
                Breaks =
                {
                    new BreakPeriod(10_000, 20_000), // 10_000
                    new BreakPeriod(30_000, 45_000)  // 15_000
                }
            };

            Assert.That(beatmap.TotalBreakTime, Is.EqualTo(25_000));
        }

        [Test]
        public void TestGetLastObjectTime()
        {
            var beatmap = new Beatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 1_000 },
                    new Spinner { StartTime = 5_000, Duration = 10_000 }, // ends at 15_000
                    new HitCircle { StartTime = 12_000 }
                }
            };

            Assert.That(beatmap.GetLastObjectTime(), Is.EqualTo(15_000));
        }

        [Test]
        public void TestGetLastObjectTime_ThrowsOnEmpty()
        {
            var beatmap = new Beatmap();
            Assert.Throws<InvalidOperationException>(() => beatmap.GetLastObjectTime());
        }

        [Test]
        public void TestCalculatePlayableBounds_Empty()
        {
            Assert.That(BeatmapExtensions.CalculatePlayableBounds(Array.Empty<HitObject>()), Is.EqualTo((0, 0)));
        }

        [Test]
        public void TestCalculatePlayableBounds_NonListEnumerable()
        {
            static IEnumerable<HitObject> getObjects()
            {
                yield return new HitCircle { StartTime = 2_000 };
                yield return new Spinner { StartTime = 5_000, Duration = 5_000 };
            }

            Assert.That(BeatmapExtensions.CalculatePlayableBounds(getObjects()), Is.EqualTo((2_000, 10_000)));
        }
    }
}
