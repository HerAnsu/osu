// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Edit.Blueprints.HitCircles.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Edit;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints
{
    public abstract partial class OsuSelectionBlueprint<T> : HitObjectSelectionBlueprint<T>
        where T : OsuHitObject
    {
        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private EditorBeatmap? editorBeatmap { get; set; }

        protected new DrawableOsuHitObject? DrawableObject => base.DrawableObject as DrawableOsuHitObject;

        /// <summary>
        /// Maximum number of selected objects before bulk-selection culling is applied
        /// to prevent severe GPU overdraw, matrix calculation stalls, and visual clutter from rendering thousands of overlapping blueprints.
        /// </summary>
        private const int max_bulk_selection_blueprints = 64;

        protected override bool AlwaysShowWhenSelected =>
            (editorBeatmap?.SelectedHitObjects.Count ?? 0) <= max_bulk_selection_blueprints
            && double.IsFinite(editorClock.CurrentTime)
            && double.IsFinite(Item.StartTime)
            && System.Math.Abs(editorClock.CurrentTime - Item.StartTime) < 5000;

        protected override bool ShouldBeAlive => base.ShouldBeAlive
                                                 || (DrawableObject is not DrawableSpinner && ShowHitMarkers.Value
                                                     && double.IsFinite(editorClock.CurrentTime)
                                                     && double.IsFinite(Item.StartTime)
                                                     && double.IsFinite(Item.GetEndTime())
                                                     && editorClock.CurrentTime >= Item.StartTime
                                                     && editorClock.CurrentTime - Item.GetEndTime() < HitCircleOverlapMarker.FADE_OUT_EXTENSION);

        public override bool IsSelectable =>
            // Bypass fade out extension from hit markers for selection purposes.
            // This is to match stable, where even when the afterimage hit markers are still visible, objects are not selectable.
            base.ShouldBeAlive
            && (IsSelected
                || ShowHitMarkers.Value
                || editorClock == null
                || !double.IsFinite(editorClock.CurrentTime)
                || !double.IsFinite(Item.GetEndTime())
                || editorClock.CurrentTime <= Item.GetEndTime());

        protected OsuSelectionBlueprint(T hitObject)
            : base(hitObject)
        {
        }
    }
}
