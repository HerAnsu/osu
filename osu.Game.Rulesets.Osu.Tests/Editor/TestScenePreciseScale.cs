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
using osu.Game.Tests.Beatmaps;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Tests.Editor
{
    public partial class TestScenePreciseScale : TestSceneOsuEditor
    {
        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new TestBeatmap(ruleset);

        [Test]
        public void TestScaleCopiedObjectsWithPopoverOpen()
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

            AddStep("press scale hotkey", () =>
            {
                InputManager.PressKey(Key.ControlLeft);
                InputManager.Key(Key.E);
                InputManager.ReleaseKey(Key.ControlLeft);
            });
            AddUntilStep("popover present", getPopover, () => Is.Not.Null);

            AddStep("scale group A by 1.5", () => getPopover().ChildrenOfType<TextBox>().Single().Current.Value = "1.5");

            AddStep("add and select group B (simulating paste)", () =>
            {
                b1 = new HitCircle { Position = new Vector2(50), StartTime = 2000 };
                b2 = new HitCircle { Position = new Vector2(150), StartTime = 3000 };
                EditorBeatmap.AddRange(new[] { b1, b2 });

                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.AddRange(new[] { b1, b2 });
            });

            AddUntilStep("popover still present", getPopover, () => Is.Not.Null);

            Vector2 a1PosAfterGroupA = Vector2.Zero;
            Vector2 a2PosAfterGroupA = Vector2.Zero;
            AddStep("remember group A positions", () =>
            {
                a1PosAfterGroupA = a1.Position;
                a2PosAfterGroupA = a2.Position;
            });

            AddStep("scale group B by 1.2", () => getPopover().ChildrenOfType<TextBox>().Single().Current.Value = "1.2");

            AddAssert("group A remained unchanged", () =>
                a1.Position == a1PosAfterGroupA &&
                a2.Position == a2PosAfterGroupA);

            AddAssert("group B scaled", () =>
                b1.Position != new Vector2(50) || b2.Position != new Vector2(150));

            PreciseScalePopover? getPopover() => this.ChildrenOfType<PreciseScalePopover>().SingleOrDefault();
        }
    }
}
