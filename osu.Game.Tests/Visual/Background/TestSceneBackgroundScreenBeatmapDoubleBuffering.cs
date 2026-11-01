// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Screens;
using osu.Game.Screens.Backgrounds;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.Visual.Background
{
    [TestFixture]
    public partial class TestSceneBackgroundScreenBeatmapDoubleBuffering : OsuTestScene
    {
        private BackgroundScreenStack stack = null!;
        private BackgroundScreenBeatmap screen = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create stack and screen", () =>
            {
                Child = stack = new BackgroundScreenStack { RelativeSizeAxes = Axes.Both };
                stack.Push(screen = new BackgroundScreenBeatmap(CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value))));
            });
            AddUntilStep("screen loaded", () => screen.IsLoaded);
        }

        [Test]
        public void TestDoubleBufferingReusesDrawablesWithoutAllocation()
        {
            List<Graphics.Backgrounds.Background> initialBuffers = null!;

            AddStep("capture initial background instances", () =>
            {
                initialBuffers = screen.ChildrenOfType<Graphics.Backgrounds.Background>().ToList();
                Assert.That(initialBuffers.Count, Is.EqualTo(2), "Exactly two persistent background buffers should exist.");
            });

            // Switch across several beatmaps
            AddStep("set beatmap 1", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddStep("set beatmap 2", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddStep("set beatmap 3", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddAssert("background instances are strictly identical to initial buffers", () =>
            {
                var currentBuffers = screen.ChildrenOfType<Graphics.Backgrounds.Background>().ToList();
                return currentBuffers.Count == 2
                       && initialBuffers.Contains(currentBuffers[0])
                       && initialBuffers.Contains(currentBuffers[1]);
            });
        }
    }
}
