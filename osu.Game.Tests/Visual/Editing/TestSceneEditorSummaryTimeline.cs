// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Testing;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.Timelines.Summary;
using osu.Game.Screens.Edit.Components.Timelines.Summary.Parts;
using osuTK;

namespace osu.Game.Tests.Visual.Editing
{
    [TestFixture]
    public partial class TestSceneEditorSummaryTimeline : EditorClockTestScene
    {
        [Cached(typeof(EditorBeatmap))]
        private readonly EditorBeatmap editorBeatmap;

        public TestSceneEditorSummaryTimeline()
        {
            var beatmap = CreateBeatmap(new OsuRuleset().RulesetInfo);

            beatmap.ControlPointInfo.Add(100000, new TimingControlPoint { BeatLength = 100 });
            beatmap.ControlPointInfo.Add(50000, new DifficultyControlPoint { SliderVelocity = 2 });
            beatmap.ControlPointInfo.Add(80000, new EffectControlPoint { KiaiMode = true });
            beatmap.ControlPointInfo.Add(110000, new EffectControlPoint { KiaiMode = false });
            beatmap.Bookmarks = new[] { 75000, 125000 };
            beatmap.Breaks.Add(new ManualBreakPeriod(90000, 120000));

            editorBeatmap = new EditorBeatmap(beatmap);
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create timeline", () =>
            {
                Clear();
                // required for track
                Beatmap.Value = CreateWorkingBeatmap(editorBeatmap.PlayableBeatmap);

                Add(new SummaryTimeline
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(500, 50)
                });
            });
        }

        [Test]
        public void TestDenseControlPointsDeletePreservesProximityFilter()
        {
            AddStep("add dense control points", () =>
            {
                for (int i = 0; i < 200; i++)
                    editorBeatmap.ControlPointInfo.Add(150000 + i * 5, new TimingControlPoint { BeatLength = 500 });
            });

            AddAssert("control point visual count remains small", () =>
            {
                var controlPointPart = this.ChildrenOfType<ControlPointPart>().Single();
                return controlPointPart.Children.Count < 20;
            });

            AddStep("delete a non-displayed control point", () =>
            {
                var controlPointPart = this.ChildrenOfType<ControlPointPart>().Single();
                var nonDisplayedGroup = editorBeatmap.ControlPointInfo.Groups.First(g => controlPointPart.Children.All(c => !ReferenceEquals(c.Group, g)));
                editorBeatmap.ControlPointInfo.RemoveGroup(nonDisplayedGroup);
            });

            AddAssert("control point visual count still remains small", () =>
            {
                var controlPointPart = this.ChildrenOfType<ControlPointPart>().Single();
                return controlPointPart.Children.Count < 20;
            });
        }

        [Test]
        public void TestStrainSummaryPartPresenceAndUpdates()
        {
            AddAssert("strain summary part exists", () => this.ChildrenOfType<StrainSummaryPart>().Any());

            AddStep("add hit objects", () =>
            {
                for (int i = 0; i < 50; i++)
                {
                    editorBeatmap.Add(new HitCircle
                    {
                        StartTime = 1000 + i * 500,
                        Position = new Vector2(i * 10 % 512, i * 8 % 384)
                    });
                }
            });

            AddUntilStep("strain graph has values", () =>
            {
                var part = this.ChildrenOfType<StrainSummaryPart>().Single();
                return part.StrainValues?.Any(v => v > 0) == true;
            });
        }
    }
}
