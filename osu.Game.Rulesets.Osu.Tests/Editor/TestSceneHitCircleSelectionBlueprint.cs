// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Edit;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Editor
{
    public partial class TestSceneHitCircleSelectionBlueprint : SelectionBlueprintTestScene
    {
        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        private HitCircle hitCircle;
        private DrawableHitCircle drawableObject;
        private TestBlueprint blueprint;

        [SetUp]
        public void Setup() => Schedule(() =>
        {
            Clear();

            EditorClock.Seek(0);
            EditorClock.Stop();

            hitCircle = new HitCircle { Position = new Vector2(256, 192) };
            hitCircle.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { CircleSize = 2 });

            Add(drawableObject = new DrawableHitCircle(hitCircle));
            AddBlueprint(blueprint = new TestBlueprint(hitCircle), drawableObject);
        });

        [Test]
        public void TestInitialState()
        {
            AddAssert("blueprint positioned over hitobject", () => blueprint.CirclePiece.Position == hitCircle.Position);
        }

        [Test]
        public void TestMoveHitObject()
        {
            AddStep("move hitobject", () => hitCircle.Position = new Vector2(300, 225));
            AddAssert("blueprint positioned over hitobject", () => blueprint.CirclePiece.Position == hitCircle.Position);
        }

        [Test]
        public void TestMoveAfterApplyingDefaults()
        {
            AddStep("apply defaults", () => hitCircle.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty { CircleSize = 2 }));
            AddStep("move hitobject", () => hitCircle.Position = new Vector2(300, 225));
            AddAssert("blueprint positioned over hitobject", () => blueprint.CirclePiece.Position == hitCircle.Position);
        }

        [Test]
        public void TestStackedHitObject()
        {
            AddStep("set stacking", () => hitCircle.StackHeight = 5);
            AddAssert("blueprint positioned over hitobject", () => blueprint.CirclePiece.Position == hitCircle.StackedPosition);
        }

        [Test]
        public void TestHitAnimationRestoredWhenShowHitMarkersOff()
        {
            AddStep("disable hit markers", () => config.SetValue(OsuSetting.EditorShowHitMarkers, false));
            AddStep("seek after start time", () => EditorClock.Seek(hitCircle.StartTime + 100));
            AddUntilStep("drawable state is Hit", () => drawableObject.State.Value == ArmedState.Hit);

            AddStep("re-enable hit markers", () => config.SetValue(OsuSetting.EditorShowHitMarkers, true));
        }

        [Test]
        public void TestNotSelectableAfterStartTimeWhenHitMarkersDisabled()
        {
            AddStep("deselect blueprint", () => blueprint.Deselect());
            AddStep("disable hit markers", () => config.SetValue(OsuSetting.EditorShowHitMarkers, false));
            AddStep("seek after start time", () => EditorClock.Seek(hitCircle.StartTime + 50));
            AddAssert("blueprint is not selectable", () => !blueprint.IsSelectable);

            AddStep("select blueprint", () => blueprint.Select());
            AddAssert("selected blueprint is selectable", () => blueprint.IsSelectable);

            AddStep("deselect blueprint", () => blueprint.Deselect());
            AddStep("seek before start time", () => EditorClock.Seek(hitCircle.StartTime - 50));
            AddAssert("blueprint is selectable", () => blueprint.IsSelectable);

            AddStep("re-enable hit markers", () => config.SetValue(OsuSetting.EditorShowHitMarkers, true));
        }

        private partial class TestBlueprint : HitCircleSelectionBlueprint
        {
            public new HitCirclePiece CirclePiece => base.CirclePiece;

            public TestBlueprint(HitCircle circle)
                : base(circle)
            {
            }
        }
    }
}
