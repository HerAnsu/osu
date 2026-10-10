// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class SliderCompletionToolTests
    {
        private class FakeToolContext : IToolContext
        {
            public List<HitObject> SelectedObjects { get; } = new List<HitObject>();
            public IReadOnlyList<HitObject> SelectedHitObjects => SelectedObjects;
            public IReadOnlyList<HitObject> AllHitObjects => SelectedObjects;
            public ControlPointInfo ControlPoints { get; } = new ControlPointInfo();
            public IBeatmapDifficultyInfo Difficulty { get; } = new BeatmapDifficulty { SliderMultiplier = 1.4f };
            public double CurrentTime { get; set; } = 1000;
            public bool MutationExecuted { get; private set; }

            public FakeToolContext()
            {
                ControlPoints.Add(1000, new TimingControlPoint { BeatLength = 500 });
            }

            public void Mutate(Action mutation)
            {
                MutationExecuted = true;
                mutation();
            }

            public void SaveState() { }
        }

        [Test]
        public void TestCanExecuteRequiresSlider()
        {
            var context = new FakeToolContext();
            var tool = new SliderCompletionTool();

            Assert.IsFalse(tool.CanExecute(context));

            context.SelectedObjects.Add(new HitCircle { StartTime = 1000 });
            Assert.IsFalse(tool.CanExecute(context));

            var slider = new Slider
            {
                StartTime = 1000,
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(140, 0), PathType.LINEAR)
                })
            };
            context.SelectedObjects.Add(slider);
            Assert.IsTrue(tool.CanExecute(context));
        }

        [Test]
        public void TestExecuteAppliesVelocityMutation()
        {
            var context = new FakeToolContext();
            var slider = new Slider
            {
                StartTime = 1000,
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(140, 0), PathType.LINEAR)
                })
            };
            context.SelectedObjects.Add(slider);

            var tool = new SliderCompletionTool
            {
                Options = new SliderCompletionOptions(
                    FreeVariable: FreeVariable.Velocity,
                    DurationUnit: DurationUnit.Beats,
                    TargetDuration: 2.0,
                    TargetLength: 140.0
                )
            };

            var result = tool.Execute(context);

            Assert.IsTrue(result.IsSuccess);
            Assert.IsTrue(context.MutationExecuted);
            Assert.AreEqual(0.5, slider.SliderVelocityMultiplier, 1e-3);
        }

        [Test]
        public void TestExecuteFailsWhenEmptySelection()
        {
            var context = new FakeToolContext();
            var tool = new SliderCompletionTool();

            var result = tool.Execute(context);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsFalse(context.MutationExecuted);
        }
    }
}
