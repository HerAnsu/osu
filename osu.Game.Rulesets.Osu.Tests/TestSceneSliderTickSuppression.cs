// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture]
    public partial class TestSceneSliderTickSuppression : OsuTestScene
    {
        [Test]
        public void TestTicksSuppressedInEditorWhenBypassed()
        {
            Slider slider = null!;
            DrawableSlider drawableSlider = null!;
            ManualClock manualClock = null!;

            AddStep("create slider", () =>
            {
                slider = new Slider
                {
                    StartTime = 1000,
                    Position = new Vector2(256, 192),
                    Path = new SliderPath(PathType.LINEAR, new[]
                    {
                        Vector2.Zero,
                        new Vector2(300, 0)
                    })
                };

                slider.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { SliderTickRate = 3 });

                manualClock = new ManualClock { CurrentTime = 1000 };
                var framedClock = new FramedClock(manualClock);
                framedClock.ProcessFrame();
                drawableSlider = new DrawableSlider(slider)
                {
                    Clock = framedClock
                };

                Child = drawableSlider;
            });

            AddAssert("has slider ticks", () => drawableSlider.ChildrenOfType<DrawableSliderTick>().Any());

            AddStep("seek halfway through slider", () =>
            {
                manualClock.CurrentTime = slider.StartTime + slider.Duration / 2;
                ((FramedClock)drawableSlider.Clock).ProcessFrame();
                drawableSlider.UpdateSubTree();
            });

            AddStep("suppress hit animations", () => drawableSlider.SuppressHitAnimations());

            AddAssert("past ticks are hidden", () =>
            {
                var ticks = drawableSlider.ChildrenOfType<DrawableSliderTick>().ToList();
                return ticks.Count > 0 && ticks.Where(t => t.HitObject.StartTime <= manualClock.CurrentTime).All(t => t.Alpha == 0);
            });

            AddAssert("future ticks remain visible", () =>
            {
                var ticks = drawableSlider.ChildrenOfType<DrawableSliderTick>().ToList();
                return ticks.Count > 0 && ticks.Where(t => t.HitObject.StartTime > manualClock.CurrentTime).All(t => t.Alpha == 1);
            });

            AddStep("seek to slider start", () =>
            {
                manualClock.CurrentTime = slider.StartTime;
                ((FramedClock)drawableSlider.Clock).ProcessFrame();
                drawableSlider.UpdateSubTree();
            });

            AddStep("suppress hit animations at slider start", () => drawableSlider.SuppressHitAnimations());

            AddAssert("all ticks become visible", () =>
            {
                var ticks = drawableSlider.ChildrenOfType<DrawableSliderTick>().ToList();
                return ticks.Count > 0 && ticks.All(t => t.Alpha > 0);
            });

            AddStep("restore hit animations", () => drawableSlider.RestoreHitAnimations());
        }
    }
}
