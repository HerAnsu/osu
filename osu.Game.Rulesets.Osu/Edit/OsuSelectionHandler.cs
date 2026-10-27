// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Utils;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuSelectionHandler : EditorSelectionHandler
    {
        [Resolved]
        private OsuGridToolboxGroup gridToolbox { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private GeometryDashboardOverlay? geometryOverlay { get; set; }

        [Resolved(CanBeNull = true)]
        private MappingToolsRegistry? mappingToolsRegistry { get; set; }

        [Resolved(CanBeNull = true)]
        private IToolContext? toolContext { get; set; }

        [Resolved(CanBeNull = true)]
        private EditorClock? editorClock { get; set; }

        private SelectionBoxButton? freezeButton;
        private SelectionBoxButton? pinButton;

        private IBindable<bool>? isGeometryFrozen;
        private IBindable<bool>? isSelectionPinned;
        private IBindable<int>? pinnedSelectionCount;
        private IBindable<bool>? isGeometryOverlayEnabled;
        private IBindable<Language>? activeLanguage;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (geometryOverlay != null)
            {
                SelectionBox.ExtraButtonsRequested += addGeometryButtons;

                isGeometryFrozen = geometryOverlay.IsGeometryFrozen.GetBoundCopy();
                isGeometryFrozen.BindValueChanged(_ => updateGeometryButtons(), true);

                isSelectionPinned = geometryOverlay.IsSelectionPinned.GetBoundCopy();
                isSelectionPinned.BindValueChanged(_ => updateGeometryButtons(), true);

                pinnedSelectionCount = geometryOverlay.PinnedSelectionCount.GetBoundCopy();
                pinnedSelectionCount.BindValueChanged(_ => updateGeometryButtons(), true);

                isGeometryOverlayEnabled = geometryOverlay.IsEnabled.GetBoundCopy();
                isGeometryOverlayEnabled.BindValueChanged(_ => SelectionBox.RecreateButtons());

                activeLanguage = GeometryDashboardStrings.ActiveLanguage.GetBoundCopy();
                activeLanguage.BindValueChanged(_ => updateGeometryButtons());

                SelectionBox.RecreateButtons();
            }
        }

        private void addGeometryButtons(SelectionBox selectionBox)
        {
            if (geometryOverlay == null || !geometryOverlay.IsEnabled.Value)
                return;

            bool isFrozen = geometryOverlay.IsGeometryFrozen.Value;
            freezeButton = selectionBox.AddButton(
                isFrozen ? FontAwesome.Solid.Lock : FontAwesome.Solid.LockOpen,
                isFrozen ? GeometryDashboardStrings.UnfreezeGeometryTooltip : GeometryDashboardStrings.FreezeGeometryTooltip,
                () => geometryOverlay.ToggleFreezeGeometry()
            );

            bool isPinned = geometryOverlay.IsSelectionPinnedFor(EditorBeatmap?.SelectedHitObjects);
            pinButton = selectionBox.AddButton(
                FontAwesome.Solid.Thumbtack,
                isPinned ? GeometryDashboardStrings.UnpinSelectionTooltip : GeometryDashboardStrings.PinSelectionTooltip,
                () => geometryOverlay.TogglePinSelection()
            );

            updateGeometryButtons();
        }

        private void updateGeometryButtons()
        {
            if (geometryOverlay == null) return;

            bool isFrozen = geometryOverlay.IsGeometryFrozen.Value;
            if (freezeButton != null)
            {
                freezeButton.Icon = isFrozen ? FontAwesome.Solid.Lock : FontAwesome.Solid.LockOpen;
                freezeButton.TooltipText = isFrozen ? GeometryDashboardStrings.UnfreezeGeometryTooltip : GeometryDashboardStrings.FreezeGeometryTooltip;
                freezeButton.CustomBackgroundColour = isFrozen ? Colour4.FromHex("f59e0b") : null;
                freezeButton.RefreshState();
            }

            bool isPinned = geometryOverlay.IsSelectionPinnedFor(EditorBeatmap?.SelectedHitObjects);
            if (pinButton != null)
            {
                pinButton.TooltipText = isPinned ? GeometryDashboardStrings.UnpinSelectionTooltip : GeometryDashboardStrings.PinSelectionTooltip;
                pinButton.CustomBackgroundColour = isPinned ? Colour4.FromHex("38bdf8") : null;
                pinButton.RefreshState();
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (nudgeMovementActive)
                endNudgeMovement();

            if (SelectionBox != null)
                SelectionBox.ExtraButtonsRequested -= addGeometryButtons;

            isGeometryFrozen?.UnbindAll();
            isSelectionPinned?.UnbindAll();
            pinnedSelectionCount?.UnbindAll();
            isGeometryOverlayEnabled?.UnbindAll();
            activeLanguage?.UnbindAll();
        }

        private OsuHitObject[] cachedMovableObjects = System.Array.Empty<OsuHitObject>();

        protected override void OnSelectionChanged()
        {
            if (nudgeMovementActive)
                endNudgeMovement();

            base.OnSelectionChanged();

            cachedMovableObjects = getMovableObjects();

            Quad quad = cachedMovableObjects.Length > 0 ? GeometryUtils.GetSurroundingQuad(cachedMovableObjects) : new Quad();

            SelectionBox.CanFlipX = quad.Width > 0;
            SelectionBox.CanFlipY = quad.Height > 0;

            int selectedCount = EditorBeatmap.SelectedHitObjects.Count;
            SelectionBox.CanReverse = selectedCount > 1 || (selectedCount == 1 && EditorBeatmap.SelectedHitObjects[0] is Slider);

            updateGeometryButtons();
        }

        private bool nudgeMovementActive;

        private void endNudgeMovement()
        {
            if (!nudgeMovementActive)
                return;

            nudgeMovementActive = false;

            for (int i = 0; i < cachedMovableObjects.Length; i++)
                EditorBeatmap?.Update(cachedMovableObjects[i]);

            if (EditorBeatmap != null)
                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, EditorBeatmap);

            EditorBeatmap?.EndChange();
        }

        public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.EditorMergeSelection:
                    if (nudgeMovementActive)
                        endNudgeMovement();

                    if (!canMerge(selectedMergeableObjects))
                        return false;

                    mergeSelection();
                    return true;
            }

            return base.OnPressed(e);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.M && e.ControlPressed && e.ShiftPressed)
            {
                if (canMerge(selectedMergeableObjects))
                {
                    mergeSelection();
                    return true;
                }
            }

            // Until the keys below are global actions, this will prevent conflicts with "seek between sample points"
            // which has a default of ctrl+shift+arrows.
            if (e.ShiftPressed)
            {
                if (nudgeMovementActive)
                    endNudgeMovement();

                return false;
            }

            if (e.ControlPressed)
            {
                switch (e.Key)
                {
                    case Key.Left:
                        return nudgeSelection(new Vector2(-1, 0));

                    case Key.Right:
                        return nudgeSelection(new Vector2(1, 0));

                    case Key.Up:
                        return nudgeSelection(new Vector2(0, -1));

                    case Key.Down:
                        return nudgeSelection(new Vector2(0, 1));

                    default:
                        if (nudgeMovementActive)
                            endNudgeMovement();
                        break;
                }
            }
            else if (nudgeMovementActive)
            {
                endNudgeMovement();
            }

            return false;
        }

        protected override void OnKeyUp(KeyUpEvent e)
        {
            base.OnKeyUp(e);

            if (nudgeMovementActive && !e.ControlPressed)
                endNudgeMovement();
        }

        protected override void OnFocusLost(FocusLostEvent e)
        {
            base.OnFocusLost(e);

            if (nudgeMovementActive)
                endNudgeMovement();
        }

        public override bool HandleMovement(MoveSelectionEvent<HitObject> moveEvent)
        {
            var hitObjects = cachedMovableObjects;
            if (hitObjects.Length == 0)
                return false;

            var localDelta = this.ScreenSpaceDeltaToParentSpace(moveEvent.ScreenSpaceDelta);
            if (!float.IsFinite(localDelta.X) || !float.IsFinite(localDelta.Y))
                return false;

            // this conditional is a rather ugly special case for stacks.
            // as it turns out, adding the `EditorBeatmap.Update()` call at the end of this would cause stacked objects to jitter when moved around
            // (they would stack and then unstack every frame).
            // the reason for that is that the selection handling abstractions are not aware of the distinction between "displayed" and "actual" position
            // which is unique to osu! due to stacking being applied as a post-processing step.
            // therefore, the following loop would occur:
            // - on frame 1 the blueprint is snapped to the stack's baseline position. `EditorBeatmap.Update()` applies stacking successfully,
            //   the blueprint moves up the stack from its original drag position.
            // - on frame 2 the blueprint's position is now the *stacked* position, which is interpreted higher up as *manually performing an unstack*
            //   to the blueprint's unstacked position (as the machinery higher up only cares about differences in screen space position).
            for (int i = 0; i < hitObjects.Length; i++)
            {
                if (Precision.AlmostEquals(localDelta, -hitObjects[i].StackOffset))
                    return true;
            }

            moveObjects(hitObjects, localDelta);

            return true;
        }

        private void moveObjects(OsuHitObject[] hitObjects, Vector2 localDelta)
        {
            // this will potentially move the selection out of bounds...
            for (int i = 0; i < hitObjects.Length; i++)
                hitObjects[i].Position += localDelta;

            // but this will be corrected.
            moveSelectionInBounds(hitObjects);

            // manually update stacking.
            // this intentionally bypasses the editor `UpdateState()` / beatmap processor flow for performance reasons,
            // as the entire flow is too expensive to run on every movement.
            Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, EditorBeatmap);
        }

        /// <summary>
        /// Move the current selection spatially by the specified delta, in gamefield coordinates (ie. the same coordinates as the blueprints).
        /// </summary>
        /// <param name="delta"></param>
        private bool nudgeSelection(Vector2 delta)
        {
            if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y))
                return false;

            var firstBlueprint = SelectedBlueprints.Count > 0 ? SelectedBlueprints[0] : null;

            if (firstBlueprint == null || cachedMovableObjects.Length == 0)
                return false;

            if (!nudgeMovementActive)
            {
                nudgeMovementActive = true;
                EditorBeatmap.BeginChange();
            }

            moveObjects(cachedMovableObjects, delta);
            return true;
        }

        private static void reverseNodeSamples(IList<IList<HitSampleInfo>> samples)
        {
            int i = 0, j = samples.Count - 1;
            while (i < j)
            {
                (samples[i], samples[j]) = (samples[j], samples[i]);
                i++;
                j--;
            }
        }

        public override bool HandleReverse()
        {
            var selected = EditorBeatmap.SelectedHitObjects;
            int count = selected.Count;

            var hitObjects = new List<OsuHitObject>(count);
            for (int i = 0; i < count; i++)
            {
                if (selected[i] is OsuHitObject osuObj)
                    hitObjects.Add(osuObj);
            }

            if (hitObjects.Count == 0)
                return false;

            hitObjects.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));

            double startTime = hitObjects[0].StartTime;
            double endTime = double.MinValue;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                double end = hitObjects[i].GetEndTime();
                if (end > endTime)
                    endTime = end;
            }

            if (!double.IsFinite(endTime) || !double.IsFinite(startTime))
                return false;

            bool moreThanOneObject = hitObjects.Count > 1;

            EditorBeatmap.BeginChange();
            try
            {
                // the expectation is that even if the objects themselves are reversed temporally,
                // the position of new combos and combo offsets in the selection should remain the same.
                // preserve it for later before doing the reversal.
                var comboStateOrder = new List<(bool NewCombo, int ComboOffset)>(hitObjects.Count);
                for (int i = 0; i < hitObjects.Count; i++)
                    comboStateOrder.Add((hitObjects[i].NewCombo, hitObjects[i].ComboOffset));

                foreach (var h in hitObjects)
                {
                    if (moreThanOneObject)
                        h.StartTime = endTime - (h.GetEndTime() - startTime);

                    if (h is Slider slider)
                    {
                        slider.Path.Reverse(out Vector2 offset);
                        slider.Position += offset;

                        if (slider.NodeSamples.Count > 1)
                            reverseNodeSamples(slider.NodeSamples);
                    }
                }

                // re-order objects by start time again after reversing, and restore new combo flag and combo offset positioning
                hitObjects.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));

                for (int i = 0; i < hitObjects.Count; ++i)
                {
                    hitObjects[i].NewCombo = comboStateOrder[i].NewCombo;
                    hitObjects[i].ComboOffset = comboStateOrder[i].ComboOffset;
                }

                moveSelectionInBounds(hitObjects);

                foreach (var h in hitObjects)
                    EditorBeatmap.Update(h);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, EditorBeatmap);

                return true;
            }
            finally
            {
                EditorBeatmap.EndChange();
            }
        }

        public override bool HandleFlip(Direction direction, bool flipOverOrigin)
        {
            var hitObjects = selectedMovableObjects;
            if (hitObjects.Length == 0)
                return false;

            EditorBeatmap.BeginChange();
            try
            {
                // If we're flipping over the origin, we take the grid origin position from the grid toolbox.
                var flipQuad = flipOverOrigin ? new Quad(gridToolbox.StartPositionX.Value, gridToolbox.StartPositionY.Value, 0, 0) : GeometryUtils.GetSurroundingQuad(hitObjects);
                Vector2 flipAxis = direction == Direction.Vertical ? Vector2.UnitY : Vector2.UnitX;

                if (flipOverOrigin)
                {
                    // If we're flipping over the origin, we take one of the axes of the grid.
                    // Take the axis closest to the direction we want to flip over.
                    switch (gridToolbox.GridType.Value)
                    {
                        case PositionSnapGridType.Square:
                        {
                            float squareRot = (((gridToolbox.GridLinesRotation.Value + 45) % 90 + 90) % 90) - 45;
                            flipAxis = GeometryUtils.RotateVector(Vector2.UnitX, -squareRot);
                            flipAxis = direction == Direction.Vertical ? flipAxis.PerpendicularLeft : flipAxis;
                            break;
                        }

                        case PositionSnapGridType.Triangle:
                        {
                            // Hex grid has 3 axes, so you can not directly flip over one of the axes,
                            // however it's still possible to achieve that flip by combining multiple flips over the other axes.
                            // Angle degree range for vertical = (-120, -60]
                            // Angle degree range for horizontal = [-30, 30)
                            float triRotV = (((gridToolbox.GridLinesRotation.Value + 30) % 60 + 60) % 60) + 60;
                            float triRotH = (((gridToolbox.GridLinesRotation.Value) % 60 + 60) % 60) - 30;
                            flipAxis = direction == Direction.Vertical
                                ? GeometryUtils.RotateVector(Vector2.UnitX, -triRotV)
                                : GeometryUtils.RotateVector(Vector2.UnitX, -triRotH);
                            break;
                        }
                    }
                }

                var controlPointFlipQuad = new Quad();

                bool didFlip = false;

                foreach (var h in hitObjects)
                {
                    var flippedPosition = GeometryUtils.GetFlippedPosition(flipAxis, flipQuad, h.Position);

                    if (!float.IsFinite(flippedPosition.X) || !float.IsFinite(flippedPosition.Y))
                        continue;

                    // Clamp the flipped position inside the playfield bounds, because the flipped position might be outside the playfield bounds if the origin is not centered.
                    flippedPosition = Vector2.Clamp(flippedPosition, Vector2.Zero, OsuPlayfield.BASE_SIZE);

                    if (!Precision.AlmostEquals(flippedPosition, h.Position))
                    {
                        h.Position = flippedPosition;
                        didFlip = true;
                    }

                    if (h is Slider slider)
                    {
                        didFlip = true;

                        foreach (var cp in slider.Path.ControlPoints)
                        {
                            var flippedCp = GeometryUtils.GetFlippedPosition(flipAxis, controlPointFlipQuad, cp.Position);
                            if (float.IsFinite(flippedCp.X) && float.IsFinite(flippedCp.Y))
                                cp.Position = flippedCp;
                        }
                    }
                }

                if (didFlip)
                {
                    moveSelectionInBounds(hitObjects);

                    foreach (var h in hitObjects)
                        EditorBeatmap.Update(h);

                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, EditorBeatmap);
                }

                return didFlip;
            }
            finally
            {
                EditorBeatmap.EndChange();
            }
        }

        public override SelectionRotationHandler CreateRotationHandler() => new OsuSelectionRotationHandler();

        public override SelectionScaleHandler CreateScaleHandler() => new OsuSelectionScaleHandler();

        private void moveSelectionInBounds(IList<OsuHitObject> hitObjects)
        {
            int count = hitObjects.Count;
            if (count == 0)
                return;

            Quad quad = GeometryUtils.GetSurroundingQuad(hitObjects, true);

            float boundsWidth = DrawWidth > 0 ? DrawWidth : OsuPlayfield.BASE_SIZE.X;
            float boundsHeight = DrawHeight > 0 ? DrawHeight : OsuPlayfield.BASE_SIZE.Y;

            Vector2 delta = Vector2.Zero;

            if (quad.TopLeft.X < 0)
                delta.X -= quad.TopLeft.X;
            if (quad.TopLeft.Y < 0)
                delta.Y -= quad.TopLeft.Y;

            if (quad.BottomRight.X > boundsWidth)
                delta.X -= quad.BottomRight.X - boundsWidth;
            if (quad.BottomRight.Y > boundsHeight)
                delta.Y -= quad.BottomRight.Y - boundsHeight;

            if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y) || Precision.AlmostEquals(delta, Vector2.Zero))
                return;

            for (int i = 0; i < count; i++)
                hitObjects[i].Position += delta;
        }

        private OsuHitObject[] getMovableObjects()
        {
            if (SelectedItems.Count == 0)
                return System.Array.Empty<OsuHitObject>();

            var list = new List<OsuHitObject>(SelectedItems.Count);
            for (int i = 0; i < SelectedItems.Count; i++)
            {
                if (SelectedItems[i] is OsuHitObject h && h is not Spinner)
                    list.Add(h);
            }

            return list.ToArray();
        }

        /// <summary>
        /// All osu! hitobjects which can be moved/rotated/scaled.
        /// </summary>
        private OsuHitObject[] selectedMovableObjects => cachedMovableObjects;

        /// <summary>
        /// All osu! hitobjects which can be merged.
        /// </summary>
        private OsuHitObject[] selectedMergeableObjects
        {
            get
            {
                if (SelectedItems.Count == 0)
                    return System.Array.Empty<OsuHitObject>();

                var list = new List<OsuHitObject>(SelectedItems.Count);
                for (int i = 0; i < SelectedItems.Count; i++)
                {
                    if (SelectedItems[i] is HitCircle or Slider)
                        list.Add((OsuHitObject)SelectedItems[i]);
                }

                list.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));
                return list.ToArray();
            }
        }

        private void mergeSelection()
        {
            var mergeableObjects = selectedMergeableObjects;

            if (!canMerge(mergeableObjects))
                return;

            EditorBeatmap.BeginChange();
            try
            {
                // Have an initial slider object.
                var firstHitObject = mergeableObjects[0];
                var lastHitObject = mergeableObjects[^1];
                var tailSamples = lastHitObject is Slider lastSlider
                    ? (lastSlider.NodeSamples.LastOrDefault() ?? lastSlider.Samples)
                    : lastHitObject.Samples;

                var mergedHitObject = firstHitObject as Slider ?? new Slider
                {
                    StartTime = firstHitObject.StartTime,
                    Position = firstHitObject.Position,
                    NewCombo = firstHitObject.NewCombo,
                    ComboOffset = firstHitObject.ComboOffset,
                    Samples = firstHitObject.Samples,
                };

                if (firstHitObject is not Slider)
                {
                    mergedHitObject.NodeSamples = new List<IList<HitSampleInfo>>
                    {
                        firstHitObject.Samples.Select(s => s.With()).ToList(),
                        tailSamples.Select(s => s.With()).ToList()
                    };
                }
                else
                {
                    mergedHitObject.RepeatCount = 0;
                    var headSamples = mergedHitObject.NodeSamples.FirstOrDefault() ?? mergedHitObject.Samples;
                    mergedHitObject.NodeSamples = new List<IList<HitSampleInfo>>
                    {
                        headSamples.Select(s => s.With()).ToList(),
                        tailSamples.Select(s => s.With()).ToList()
                    };
                }

                if (mergedHitObject.Path.ControlPoints.Count == 0)
                {
                    mergedHitObject.Path.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.LINEAR));
                }

                // Merge all the selected hit objects into one slider path.
                bool lastCircle = firstHitObject is HitCircle;

                foreach (var selectedMergeableObject in mergeableObjects.Skip(1))
                {
                    if (selectedMergeableObject is IHasPath hasPath)
                    {
                        var offset = lastCircle ? selectedMergeableObject.Position - mergedHitObject.Position : mergedHitObject.Path.ControlPoints[^1].Position;
                        float distanceToLastControlPoint = Vector2.Distance(mergedHitObject.Path.ControlPoints[^1].Position, offset);

                        // Calculate the distance required to travel to the expected distance of the merging slider.
                        mergedHitObject.Path.ExpectedDistance.Value = mergedHitObject.Path.CalculatedDistance + distanceToLastControlPoint + hasPath.Path.Distance;

                        // Remove the last control point if it sits exactly on the start of the next control point.
                        if (Precision.AlmostEquals(distanceToLastControlPoint, 0))
                        {
                            mergedHitObject.Path.ControlPoints.RemoveAt(mergedHitObject.Path.ControlPoints.Count - 1);
                        }

                        var cpsToAdd = hasPath.Path.ControlPoints.Select(o => new PathControlPoint(o.Position + offset, o.Type)).ToList();
                        if (mergedHitObject.Path.ControlPoints.Count == 0 && cpsToAdd.Count > 0 && cpsToAdd[0].Type == null)
                            cpsToAdd[0].Type = PathType.LINEAR;

                        mergedHitObject.Path.ControlPoints.AddRange(cpsToAdd);
                        lastCircle = false;
                    }
                    else
                    {
                        // Turn the last control point into a linear type if this is the first merging circle in a sequence, so the subsequent control points can be inherited path type.
                        if (!lastCircle)
                        {
                            mergedHitObject.Path.ControlPoints.Last().Type = PathType.LINEAR;
                        }

                        mergedHitObject.Path.ControlPoints.Add(new PathControlPoint(selectedMergeableObject.Position - mergedHitObject.Position));
                        mergedHitObject.Path.ExpectedDistance.Value = null;
                        lastCircle = true;
                    }
                }

                // Make sure only the merged hit object is in the beatmap.
                if (firstHitObject is Slider)
                {
                    foreach (var selectedMergeableObject in mergeableObjects.Skip(1))
                    {
                        EditorBeatmap.Remove(selectedMergeableObject);
                    }

                    EditorBeatmap.Update(mergedHitObject);
                }
                else
                {
                    foreach (var selectedMergeableObject in mergeableObjects)
                    {
                        EditorBeatmap.Remove(selectedMergeableObject);
                    }

                    EditorBeatmap.Add(mergedHitObject);
                }

                // Make sure the merged hitobject is selected.
                SelectedItems.Clear();
                SelectedItems.Add(mergedHitObject);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, EditorBeatmap);
            }
            finally
            {
                EditorBeatmap.EndChange();
            }
        }

        protected override IEnumerable<MenuItem> GetContextMenuItemsForSelection(IEnumerable<SelectionBlueprint<HitObject>> selection)
        {
            foreach (var item in base.GetContextMenuItemsForSelection(selection))
                yield return item;

            if (canMerge(selectedMergeableObjects))
                yield return new OsuMenuItem("Merge selection", MenuItemType.Destructive, mergeSelection);

            if (mappingToolsRegistry != null && EditorBeatmap != null)
            {
                var context = toolContext ?? new ToolContext(EditorBeatmap, ChangeHandler, editorClock ?? new EditorClock(EditorBeatmap));
                var toolItems = new List<MenuItem>();

                foreach (var tool in mappingToolsRegistry.Tools)
                {
                    if (tool.CanExecute(context))
                        toolItems.AddRange(tool.CreateContextMenuItems(context));
                }

                if (toolItems.Count > 0)
                {
                    yield return new OsuMenuItemSpacer();

                    foreach (var menuItem in toolItems)
                        yield return menuItem;
                }
            }
        }

        private bool canMerge(IReadOnlyList<OsuHitObject> objects)
        {
            if (objects.Count <= 1)
                return false;

            for (int i = 0; i < objects.Count; i++)
            {
                if (!float.IsFinite(objects[i].Position.X) || !float.IsFinite(objects[i].Position.Y))
                    return false;
            }

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is Slider)
                    return true;
            }

            for (int i = 0; i < objects.Count - 1; i++)
            {
                if (Precision.DefinitelyBigger(Vector2.DistanceSquared(objects[i].Position, objects[i + 1].Position), 1))
                    return true;
            }

            return false;
        }
    }
}
