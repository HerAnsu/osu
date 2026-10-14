// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework.Timing;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public partial class SliderTickSamplePlaybackTest
    {
        [Test]
        public void TestRealTimeTickHitPlaysSamples()
        {
            var tick = new SliderTick { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1016 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderTick(tick)
            {
                Clock = framedClock
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.True);
        }

        [Test]
        public void TestRetrospectiveTickHitSuppressed()
        {
            var tick = new SliderTick { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1100 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderTick(tick)
            {
                Clock = framedClock
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.False);
        }

        [Test]
        public void TestRewindingTickHitSuppressed()
        {
            var tick = new SliderTick { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1050 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();
            // Simulate rewind frame (ElapsedFrameTime < 0)
            manualClock.CurrentTime = 1000;
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderTick(tick)
            {
                Clock = framedClock
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.False);
        }

        [Test]
        public void TestExplicitSuppressionSuppressesPlayback()
        {
            var tick = new SliderTick { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1010 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderTick(tick)
            {
                Clock = framedClock,
                SuppressSamplePlayback = true
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.False);
        }

        [Test]
        public void TestRepeatRealTimeHitPlaysSamples()
        {
            var slider = new Slider();
            var repeat = new SliderRepeat(slider) { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1016 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderRepeat(repeat)
            {
                Clock = framedClock
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.True);
        }

        [Test]
        public void TestRepeatRetrospectiveHitSuppressed()
        {
            var slider = new Slider();
            var repeat = new SliderRepeat(slider) { StartTime = 1000 };
            var manualClock = new ManualClock { CurrentTime = 1200 };
            var framedClock = new FramedClock(manualClock);
            framedClock.ProcessFrame();

            var drawable = new TestDrawableSliderRepeat(repeat)
            {
                Clock = framedClock
            };

            drawable.PlaySamples();

            Assert.That(drawable.SamplesRequestedPlaying, Is.False);
        }

        private partial class TestDrawableSliderTick : DrawableSliderTick
        {
            protected override float SamplePlaybackPosition => 0.5f;

            public TestDrawableSliderTick(SliderTick tick)
                : base(tick)
            {
                Samples = new PausableSkinnableSound();
            }

            public bool SamplesRequestedPlaying => Samples?.RequestedPlaying == true;
        }

        private partial class TestDrawableSliderRepeat : DrawableSliderRepeat
        {
            protected override float SamplePlaybackPosition => 0.5f;

            public TestDrawableSliderRepeat(SliderRepeat repeat)
                : base(repeat)
            {
                Samples = new PausableSkinnableSound();
            }

            public bool SamplesRequestedPlaying => Samples?.RequestedPlaying == true;
        }
    }
}
