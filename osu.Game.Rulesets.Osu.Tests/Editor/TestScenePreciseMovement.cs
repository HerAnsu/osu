// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Edit;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit.Components;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.Editor
{
    public partial class TestScenePreciseMovement : TestSceneOsuEditor
    {
        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset);

        [Test]
        public void TestMoveCopiedObjectsWithPopoverOpen()
        {
            HitCircle a1 = null!;
            HitCircle a2 = null!;
            HitCircle b1 = null!;
            HitCircle b2 = null!;

            AddStep("setup initial objects", () =>
            {
                EditorBeatmap.Clear();
                a1 = new HitCircle { Position = new Vector2(100), StartTime = 0 };
                a2 = new HitCircle { Position = new Vector2(200), StartTime = 1000 };
                EditorBeatmap.AddRange(new[] { a1, a2 });
            });

            AddStep("select group A", () =>
            {
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.AddRange(new[] { a1, a2 });
            });

            AddStep("click move button", () => this.ChildrenOfType<EditorToolButton>().First(b => b.Text == "Move").TriggerClick());
            AddUntilStep("popover present", getPopover, () => Is.Not.Null);

            AddStep("move group A by X +50", () => getPopover().ChildrenOfType<TextBox>().First().Current.Value = "50");

            AddAssert("group A moved", () =>
                a1.Position == new Vector2(150, 100) &&
                a2.Position == new Vector2(250, 200));

            AddStep("add and select group B (simulating paste)", () =>
            {
                b1 = new HitCircle { Position = new Vector2(50), StartTime = 2000 };
                b2 = new HitCircle { Position = new Vector2(150), StartTime = 3000 };
                EditorBeatmap.AddRange(new[] { b1, b2 });

                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.AddRange(new[] { b1, b2 });
            });

            AddUntilStep("popover still present", getPopover, () => Is.Not.Null);

            AddStep("move group B by X +30", () => getPopover().ChildrenOfType<TextBox>().First().Current.Value = "30");

            AddAssert("group A remains at its moved position", () =>
                a1.Position == new Vector2(150, 100) &&
                a2.Position == new Vector2(250, 200));

            AddAssert("group B moved", () =>
                b1.Position == new Vector2(80, 50) &&
                b2.Position == new Vector2(180, 150));

            PreciseMovementPopover? getPopover() => this.ChildrenOfType<PreciseMovementPopover>().SingleOrDefault();
        }
    }
}
