// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit.Components.TernaryButtons;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuDistanceSnapProvider : ComposerDistanceSnapProvider
    {
        public override double ReadCurrentDistanceSnap(HitObject before, HitObject after)
        {
            if (before is not OsuHitObject osuBefore || after is not OsuHitObject osuAfter)
                return 0;

            if (!double.IsFinite(osuBefore.StartTime) || !double.IsFinite(osuBefore.GetEndTime()) || !double.IsFinite(osuAfter.StartTime))
                return 0;

            // If the pair of hit objects in question here could feasibly be on the same stack, do not provide a distance snap value -
            // they're likely too close to one another for the distance snap value to be useful anyway even if they somehow are not.
            if (!float.IsFinite(osuBefore.EndPosition.X) || !float.IsFinite(osuBefore.EndPosition.Y) ||
                !float.IsFinite(osuAfter.Position.X) || !float.IsFinite(osuAfter.Position.Y))
                return 0;

            float unstackedDistance = Vector2.Distance(osuBefore.EndPosition, osuAfter.Position);
            if (!float.IsFinite(unstackedDistance) || unstackedDistance < OsuBeatmapProcessor.STACK_DISTANCE)
                return 0;

            IHasSliderVelocity? lastObjectWithVelocity = null;
            var hitObjects = EditorBeatmap.HitObjects;
            int afterIndex = EditorBeatmap.FindIndex(after);
            int startIndex = afterIndex >= 0 ? afterIndex - 1 : hitObjects.Count - 1;

            for (int i = startIndex; i >= 0; i--)
            {
                if (hitObjects[i] is IHasSliderVelocity sv)
                {
                    lastObjectWithVelocity = sv;
                    break;
                }
            }

            float expectedDistance = DurationToDistance(osuAfter.StartTime - osuBefore.GetEndTime(), osuBefore.StartTime, lastObjectWithVelocity);

            if (!float.IsFinite(expectedDistance) || expectedDistance <= 0)
                return 0;

            if (!float.IsFinite(osuBefore.StackedEndPosition.X) || !float.IsFinite(osuBefore.StackedEndPosition.Y) ||
                !float.IsFinite(osuAfter.StackedPosition.X) || !float.IsFinite(osuAfter.StackedPosition.Y))
                return 0;

            float actualDistance = Vector2.Distance(osuBefore.StackedEndPosition, osuAfter.StackedPosition);

            if (!float.IsFinite(actualDistance))
                return 0;

            double ratio = actualDistance / expectedDistance;
            return double.IsFinite(ratio) ? ratio : 0;
        }

        protected override bool AdjustDistanceSpacing(GlobalAction action, float amount)
        {
            // To allow better visualisation, ensure that the spacing grid is visible before adjusting.
            DistanceSnapToggle.Value = TernaryState.True;

            return base.AdjustDistanceSpacing(action, amount);
        }

        public override IEnumerable<DrawableTernaryButton> CreateTernaryButtons() => new[]
        {
            new DrawableTernaryButton<OsuAction>
            {
                Current = DistanceSnapToggle,
                Description = "Distance Snap",
                CreateIcon = () => new SpriteIcon { Icon = OsuIcon.EditorDistanceSnap },
                Action = OsuAction.EditorToggleDistanceSnap,
                Hotkey = new Hotkey(OsuRuleset.SHORT_NAME, Ruleset.EDITOR_VARIANT, (int)OsuAction.EditorToggleDistanceSnap),
            }
        };
    }
}
