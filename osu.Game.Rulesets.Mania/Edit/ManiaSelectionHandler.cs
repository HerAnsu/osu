// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Rulesets.Mania.Edit
{
    public partial class ManiaSelectionHandler : EditorSelectionHandler
    {
        [Resolved]
        private HitObjectComposer composer { get; set; } = null!;

        protected override void OnSelectionChanged()
        {
            base.OnSelectionChanged();

            var selectedObjects = SelectedItems.OfType<ManiaHitObject>().ToArray();

            SelectionBox.CanFlipX = canFlipX(selectedObjects);
            SelectionBox.CanFlipY = canFlipY(selectedObjects);
        }

        public override bool HandleMovement(MoveSelectionEvent<HitObject> moveEvent)
        {
            if (moveEvent.Blueprint is not HitObjectSelectionBlueprint hitObjectBlueprint || hitObjectBlueprint.Item is not ManiaHitObject maniaHitObject)
                return false;

            int lastColumn = maniaHitObject.Column;

            performColumnMovement(lastColumn, moveEvent);

            return true;
        }

        public override bool HandleFlip(Direction direction, bool flipOverOrigin)
        {
            var selectedObjects = SelectedItems.OfType<ManiaHitObject>().ToArray();
            var maniaPlayfield = ((ManiaHitObjectComposer)composer).Playfield;

            if (selectedObjects.Length == 0)
                return false;

            switch (direction)
            {
                case Direction.Horizontal:
                    if (!canFlipX(selectedObjects))
                        return false;

                    int totalColumns = maniaPlayfield.TotalColumns > 0 ? maniaPlayfield.TotalColumns : Math.Max(1, (int)EditorBeatmap.BeatmapInfo.Difficulty.CircleSize);
                    int firstColumn = 0;
                    int lastColumn = totalColumns - 1;

                    if (!flipOverOrigin)
                    {
                        int minCol = int.MaxValue;
                        int maxCol = int.MinValue;
                        for (int i = 0; i < selectedObjects.Length; i++)
                        {
                            int col = selectedObjects[i].Column;
                            if (col < minCol) minCol = col;
                            if (col > maxCol) maxCol = col;
                        }
                        firstColumn = minCol;
                        lastColumn = maxCol;
                    }

                    int maxPlayfieldColumn = Math.Max(0, maniaPlayfield.TotalColumns - 1);

                    performOnSelection(selectedObjects, maniaObject =>
                    {
                        maniaPlayfield.Remove(maniaObject);
                        maniaObject.Column = Math.Clamp(firstColumn + (lastColumn - maniaObject.Column), 0, maxPlayfieldColumn);
                        maniaPlayfield.Add(maniaObject);
                    });

                    return true;

                case Direction.Vertical:
                    if (!canFlipY(selectedObjects))
                        return false;

                    double selectionStartTime = double.PositiveInfinity;
                    double selectionEndTime = double.NegativeInfinity;
                    for (int i = 0; i < selectedObjects.Length; i++)
                    {
                        var ho = selectedObjects[i];
                        if (ho.StartTime < selectionStartTime) selectionStartTime = ho.StartTime;
                        double end = ho.GetEndTime();
                        if (end > selectionEndTime) selectionEndTime = end;
                    }

                    if (!double.IsFinite(selectionStartTime) || !double.IsFinite(selectionEndTime))
                        return false;

                    performOnSelection(selectedObjects, hitObject =>
                    {
                        double flippedTime = selectionStartTime + (selectionEndTime - hitObject.GetEndTime());
                        if (double.IsFinite(flippedTime))
                            hitObject.StartTime = flippedTime;
                    });

                    return true;

                default:
                    throw new ArgumentOutOfRangeException(nameof(direction), direction, "Cannot flip over the supplied direction.");
            }
        }

        private static bool canFlipX(ManiaHitObject[] selectedObjects)
        {
            if (selectedObjects.Length < 2)
                return false;

            int firstColumn = selectedObjects[0].Column;
            for (int i = 1; i < selectedObjects.Length; i++)
            {
                if (selectedObjects[i].Column != firstColumn)
                    return true;
            }

            return false;
        }

        private static bool canFlipY(ManiaHitObject[] selectedObjects)
        {
            if (selectedObjects.Length < 2)
                return false;

            double minStart = double.PositiveInfinity;
            double maxEnd = double.NegativeInfinity;

            for (int i = 0; i < selectedObjects.Length; i++)
            {
                var ho = selectedObjects[i];
                if (ho.StartTime < minStart) minStart = ho.StartTime;
                double end = ho.GetEndTime();
                if (end > maxEnd) maxEnd = end;
            }

            return minStart < maxEnd;
        }

        private void performColumnMovement(int lastColumn, MoveSelectionEvent<HitObject> moveEvent)
        {
            if (!float.IsFinite(moveEvent.ScreenSpaceDelta.X) || !float.IsFinite(moveEvent.ScreenSpaceDelta.Y))
                return;

            var maniaPlayfield = ((ManiaHitObjectComposer)composer).Playfield;

            var currentColumn = maniaPlayfield.GetColumnByPosition(moveEvent.Blueprint.ScreenSpaceSelectionPoint + moveEvent.ScreenSpaceDelta);
            if (currentColumn == null)
                return;

            int columnDelta = currentColumn.Index - lastColumn;
            if (columnDelta == 0)
                return;

            var selectedObjects = EditorBeatmap.SelectedHitObjects.OfType<ManiaHitObject>().ToArray();
            if (selectedObjects.Length == 0)
                return;

            int minColumn = int.MaxValue;
            int maxColumn = int.MinValue;

            // find min/max in an initial pass before actually performing the movement.
            for (int i = 0; i < selectedObjects.Length; i++)
            {
                var obj = selectedObjects[i];
                if (obj.Column < minColumn)
                    minColumn = obj.Column;
                if (obj.Column > maxColumn)
                    maxColumn = obj.Column;
            }

            columnDelta = Math.Clamp(columnDelta, -minColumn, maniaPlayfield.TotalColumns - 1 - maxColumn);

            performOnSelection(selectedObjects, h =>
            {
                maniaPlayfield.Remove(h);
                h.Column += columnDelta;
                maniaPlayfield.Add(h);
            });
        }

        private void performOnSelection(Action<ManiaHitObject> action) => performOnSelection(null, action);

        private void performOnSelection(ManiaHitObject[]? preselectedObjects, Action<ManiaHitObject> action)
        {
            var selectedObjects = preselectedObjects ?? EditorBeatmap.SelectedHitObjects.OfType<ManiaHitObject>().ToArray();

            EditorBeatmap.PerformOnSelection(h =>
            {
                if (h is ManiaHitObject maniaHitObject)
                    action.Invoke(maniaHitObject);
            });

            // `HitObjectUsageEventBuffer`'s usage transferal flows and the playfield's `SetKeepAlive()` functionality do not combine well with mania's usage patterns,
            // leading to selections being sometimes partially dropped if some of the objects being moved are off screen
            // (check blame for detailed explanation).
            // thus, ensure that selection is preserved manually.
            EditorBeatmap.SelectedHitObjects.Clear();
            EditorBeatmap.SelectedHitObjects.AddRange(selectedObjects);
        }
    }
}
