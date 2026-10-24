// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using JetBrains.Annotations;
using osu.Framework.Input.Events;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    internal partial class TimelineSelectionHandler : EditorSelectionHandler
    {
        // for now we always allow movement. snapping is provided by the Timeline's "distance" snap implementation
        public override bool HandleMovement(MoveSelectionEvent<HitObject> moveEvent) => true;

        public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.EditorNudgeLeft:
                    nudgeSelection(-1);
                    return true;

                case GlobalAction.EditorNudgeRight:
                    nudgeSelection(1);
                    return true;
            }

            return base.OnPressed(e);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            EditorBeatmap.HitObjectRemoved += onHitObjectRemoved;
        }

        private void onHitObjectRemoved(HitObject hitObject)
        {
            if (ReferenceEquals(pivot, hitObject))
                pivot = null;
        }

        /// <summary>
        /// Nudge the current selection by the specified multiple of beat divisor lengths,
        /// based on the timing at each object in the selection.
        /// </summary>
        /// <param name="amount">The direction and count of beat divisor lengths to adjust.</param>
        private void nudgeSelection(int amount)
        {
            var selected = EditorBeatmap.SelectedHitObjects;
            int count = selected.Count;

            if (count == 0)
                return;

            int divisor = Math.Max(1, EditorBeatmap.BeatDivisor);

            // Prevent nudging into negative time
            if (amount < 0)
            {
                for (int i = 0; i < count; i++)
                {
                    var h = selected[i];
                    var tp = EditorBeatmap.ControlPointInfo.TimingPointAt(h.StartTime);
                    double adj = tp.BeatLength / divisor * amount;
                    if (h.StartTime + adj < 0)
                        return;
                }
            }

            EditorBeatmap.PerformOnSelection(h =>
            {
                var tp = EditorBeatmap.ControlPointInfo.TimingPointAt(h.StartTime);
                if (tp.BeatLength <= 0 || !double.IsFinite(tp.BeatLength))
                    return;

                double adjustment = tp.BeatLength / divisor * amount;
                if (!double.IsFinite(adjustment))
                    return;

                h.StartTime = Math.Max(0, h.StartTime + adjustment);
                EditorBeatmap.Update(h);
            });
        }

        /// <summary>
        /// The "pivot" object, used in range selection mode.
        /// When in range selection, the range to select is determined by the pivot object
        /// (last existing object interacted with prior to holding down Shift)
        /// and by the object clicked last when Shift was pressed.
        /// </summary>
        [CanBeNull]
        private HitObject pivot;

        internal override bool MouseDownSelectionRequested(SelectionBlueprint<HitObject> blueprint, MouseButtonEvent e)
        {
            if (pivot != null && EditorBeatmap.FindIndex(pivot) < 0)
                pivot = null;

            if (e.ShiftPressed && e.Button == MouseButton.Left && pivot != null)
            {
                handleRangeSelection(blueprint, e.ControlPressed);
                return true;
            }

            bool result = base.MouseDownSelectionRequested(blueprint, e);
            // ensure that the object wasn't removed by the base implementation before making it the new pivot.
            if (EditorBeatmap.FindIndex(blueprint.Item) >= 0)
                pivot = blueprint.Item;
            return result;
        }

        /// <summary>
        /// Handles a request for range selection (triggered when Shift is held down).
        /// </summary>
        /// <param name="blueprint">The blueprint which was clicked in range selection mode.</param>
        /// <param name="cumulative">
        /// Whether the selection should be cumulative.
        /// In cumulative mode, consecutive range selections will shift the pivot (which usually stays fixed for the duration of a range selection)
        /// and will never deselect an object that was previously selected.
        /// </param>
        private void handleRangeSelection(SelectionBlueprint<HitObject> blueprint, bool cumulative)
        {
            var clickedObject = blueprint.Item;

            Debug.Assert(pivot != null);

            if (!double.IsFinite(clickedObject.StartTime) || !double.IsFinite(clickedObject.GetEndTime())
                || !double.IsFinite(pivot.StartTime) || !double.IsFinite(pivot.GetEndTime()))
                return;

            double rangeStart = Math.Min(clickedObject.StartTime, pivot.StartTime);
            double rangeEnd = Math.Max(clickedObject.GetEndTime(), pivot.GetEndTime());
            double maxStartTime = Math.Max(clickedObject.StartTime, pivot.StartTime);

            var allObjects = EditorBeatmap.HitObjects;
            int total = allObjects.Count;
            var newSelection = new HashSet<HitObject>();

            if (total > 0)
            {
                int low = 0;
                int high = total - 1;
                int startIndex = 0;

                while (low <= high)
                {
                    int mid = low + ((high - low) >> 1);
                    if (allObjects[mid].StartTime >= rangeStart)
                    {
                        startIndex = mid;
                        high = mid - 1;
                    }
                    else
                    {
                        low = mid + 1;
                    }
                }

                for (int i = startIndex; i < total; i++)
                {
                    var obj = allObjects[i];
                    if (obj.StartTime > maxStartTime && obj.StartTime > rangeEnd)
                        break;

                    if (obj.StartTime >= rangeStart && (obj.StartTime <= maxStartTime || obj.GetEndTime() <= rangeEnd))
                        newSelection.Add(obj);
                }
            }

            if (cumulative)
            {
                pivot = clickedObject;
                newSelection.UnionWith(EditorBeatmap.SelectedHitObjects);
            }

            EditorBeatmap.SelectedHitObjects.Clear();
            EditorBeatmap.SelectedHitObjects.AddRange(newSelection);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (EditorBeatmap != null)
                EditorBeatmap.HitObjectRemoved -= onHitObjectRemoved;
        }
    }
}
