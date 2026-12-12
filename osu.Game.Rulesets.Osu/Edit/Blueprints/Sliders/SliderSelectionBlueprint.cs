// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders
{
    public partial class SliderSelectionBlueprint : OsuSelectionBlueprint<Slider>
    {
        protected new DrawableSlider? DrawableObject => base.DrawableObject as DrawableSlider;

        protected SliderBodyPiece BodyPiece { get; private set; } = null!;
        protected SliderCircleOverlay HeadOverlay { get; private set; } = null!;
        protected SliderCircleOverlay TailOverlay { get; private set; } = null!;

        protected PathControlPointVisualiser<Slider>? ControlPointVisualiser { get; private set; }

        [Resolved]
        private IDistanceSnapProvider? distanceSnapProvider { get; set; }

        [Resolved]
        private IPlacementHandler? placementHandler { get; set; }

        [Resolved]
        private EditorBeatmap? editorBeatmap { get; set; }

        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved]
        private BindableBeatDivisor? beatDivisor { get; set; }

        private PathControlPoint? placementControlPoint;

        public override Quad SelectionQuad
        {
            get
            {
                var result = BodyPiece.ScreenSpaceDrawQuad.AABBFloat;

                result = RectangleF.Union(result, HeadOverlay.VisibleQuad);
                result = RectangleF.Union(result, TailOverlay.VisibleQuad);

                if (ControlPointVisualiser != null)
                {
                    var pieces = ControlPointVisualiser.Pieces;
                    for (int i = 0; i < pieces.Count; i++)
                        result = RectangleF.Union(result, pieces[i].ScreenSpaceDrawQuad.AABBFloat);
                }

                return result;
            }
        }

        private readonly BindableList<PathControlPoint> controlPoints = new BindableList<PathControlPoint>();
        private readonly IBindable<int> pathVersion = new Bindable<int>();
        private readonly BindableList<HitObject> selectedObjects = new BindableList<HitObject>();
        private readonly Bindable<bool> showHitMarkers = new Bindable<bool>();

        // Cached slider path which ignored the expected distance value.
        private readonly Cached<SliderPath> fullPathCache = new Cached<SliderPath>();

        private Vector2 lastRightClickPosition;

        public SliderSelectionBlueprint(Slider slider)
            : base(slider)
        {
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            InternalChildren = new Drawable[]
            {
                BodyPiece = new SliderBodyPiece(),
                HeadOverlay = CreateCircleOverlay(HitObject, SliderPosition.Start),
                TailOverlay = CreateCircleOverlay(HitObject, SliderPosition.End),
            };

            // tail will always have a non-null end drag marker.
            Debug.Assert(TailOverlay.EndDragMarker != null);

            TailOverlay.EndDragMarker.StartDrag += startAdjustingLength;
            TailOverlay.EndDragMarker.Drag += adjustLength;
            TailOverlay.EndDragMarker.EndDrag += endAdjustLength;

            config.BindWith(OsuSetting.EditorShowHitMarkers, showHitMarkers);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            controlPoints.BindTo(HitObject.Path.ControlPoints);
            controlPoints.CollectionChanged += (_, _) => fullPathCache.Invalidate();

            pathVersion.BindTo(HitObject.Path.Version);
            pathVersion.BindValueChanged(_ => editorBeatmap?.Update(HitObject));

            BodyPiece.UpdateFrom(HitObject);

            if (editorBeatmap != null)
                selectedObjects.BindTo(editorBeatmap.SelectedHitObjects);
            selectedObjects.BindCollectionChanged((_, _) => updateVisualDefinition(), true);
            showHitMarkers.BindValueChanged(markers =>
            {
                if (!markers.NewValue)
                    DrawableObject?.RestoreHitAnimations();
            }, true);
        }

        public override bool HandleQuickDeletion()
        {
            PathControlPointPiece<Slider>? hoveredControlPoint = null;

            if (ControlPointVisualiser != null)
            {
                var pieces = ControlPointVisualiser.Pieces;
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (pieces[i].IsHovered)
                    {
                        hoveredControlPoint = pieces[i];
                        break;
                    }
                }
            }

            if (hoveredControlPoint == null)
                return false;

            if (hoveredControlPoint.IsSelected.Value)
                ControlPointVisualiser?.DeleteSelected();
            else
                ControlPointVisualiser?.Delete([hoveredControlPoint.ControlPoint]);

            return true;
        }

        protected override void Update()
        {
            base.Update();

            if (IsSelected)
                BodyPiece.UpdateFrom(HitObject);

            if (showHitMarkers.Value)
                DrawableObject?.SuppressHitAnimations();
            else if (Time.Current >= HitObject.GetEndTime() && DrawableObject?.State.Value == ArmedState.Idle)
                DrawableObject?.RestoreHitAnimations();
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateVisualDefinition();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateVisualDefinition();
            base.OnHoverLost(e);
        }

        private bool hasBeenSelected;

        protected override void OnSelected()
        {
            hasBeenSelected = true;
            updateVisualDefinition();
            base.OnSelected();
        }

        protected override void OnDeselected()
        {
            base.OnDeselected();

            if (isAdjustingLength)
                endAdjustLength();

            if (placementControlPoint != null)
                endControlPointPlacement();

            updateVisualDefinition();

            // `base.OnDeselected()` already hides `BodyPiece`; only recycle oversized framebuffers after selection.
            if (hasBeenSelected)
            {
                hasBeenSelected = false;
                if (BodyPiece.DrawSize.X * BodyPiece.DrawSize.Y > 256 * 256)
                    BodyPiece.RecyclePath();
            }
        }

        private void updateVisualDefinition()
        {
            // To reduce overhead of drawing these blueprints, only add extra detail when only this slider is selected.
            if (IsSelected && selectedObjects.Count < 2)
            {
                if (ControlPointVisualiser == null)
                {
                    AddInternal(ControlPointVisualiser = new PathControlPointVisualiser<Slider>(HitObject, true)
                    {
                        RemoveControlPointsRequested = removeControlPoints,
                        SplitControlPointsRequested = splitControlPoints
                    });
                }
            }
            else
            {
                ControlPointVisualiser?.Expire();
                ControlPointVisualiser = null;
            }
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            switch (e.Button)
            {
                case MouseButton.Right:
                    lastRightClickPosition = e.MouseDownPosition;
                    return false; // Allow right click to be handled by context menu

                case MouseButton.Left:

                    // If there's more than two objects selected, ctrl+click should deselect
                    if (e.ControlPressed && IsSelected && selectedObjects.Count < 2)
                    {
                        changeHandler?.BeginChange();
                        try
                        {
                            placementControlPoint = addControlPoint(e.MousePosition);
                            ControlPointVisualiser?.SetSelectionTo(placementControlPoint);
                            return true; // Stop input from being handled and modifying the selection
                        }
                        catch
                        {
                            placementControlPoint = null;
                            changeHandler?.EndChange();
                            throw;
                        }
                    }

                    break;
            }

            return false;
        }

        #region Length Adjustment (independent of path nodes)

        private Vector2 lengthAdjustMouseOffset;
        private double oldDuration;
        private double oldVelocityMultiplier;
        private double desiredDistance;
        private bool isAdjustingLength;
        private bool adjustVelocityMomentary;

        private void startAdjustingLength(DragStartEvent e)
        {
            isAdjustingLength = true;
            adjustVelocityMomentary = e.ShiftPressed;
            lengthAdjustMouseOffset = ToLocalSpace(e.ScreenSpaceMouseDownPosition) - HitObject.Position - HitObject.Path.PositionAt(1);
            if (!float.IsFinite(lengthAdjustMouseOffset.X) || !float.IsFinite(lengthAdjustMouseOffset.Y))
                lengthAdjustMouseOffset = Vector2.Zero;

            double velocityMultiplier = HitObject.SliderVelocityMultiplier > 0 && double.IsFinite(HitObject.SliderVelocityMultiplier)
                ? HitObject.SliderVelocityMultiplier
                : 1;
            oldDuration = HitObject.Path.Distance / velocityMultiplier;
            if (!double.IsFinite(oldDuration) || oldDuration <= 0)
                oldDuration = 100;
            oldVelocityMultiplier = velocityMultiplier;
            changeHandler?.BeginChange();
        }

        private void endAdjustLength()
        {
            if (isAdjustingLength)
            {
                int countBefore = HitObject.Path.ControlPoints.Count;
                trimExcessControlPoints(HitObject.Path);
                if (HitObject.Path.ControlPoints.Count != countBefore)
                    editorBeatmap?.Update(HitObject);

                if (editorBeatmap != null)
                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);

                changeHandler?.EndChange();
                isAdjustingLength = false;
            }
        }

        private void adjustLength(MouseEvent e) => adjustLength(findClosestPathDistance(e), e.ShiftPressed);

        private void adjustLength(double proposedDistance, bool adjustVelocity)
        {
            if (!double.IsFinite(proposedDistance) || proposedDistance < 0)
                return;

            desiredDistance = proposedDistance;
            double proposedVelocity = oldVelocityMultiplier;

            if (adjustVelocity)
            {
                if (oldDuration <= 0 || !double.IsFinite(oldDuration))
                    return;

                proposedDistance = Math.Clamp(proposedDistance, 0.1 * oldDuration, 10 * oldDuration);
                proposedVelocity = proposedDistance / oldDuration;
            }
            else
            {
                double minDistance = distanceSnapProvider?.GetBeatSnapDistance() * oldVelocityMultiplier ?? 1;
                if (!double.IsFinite(minDistance) || minDistance <= 0)
                    minDistance = 1;
                // do not allow the slider to extend beyond the path's calculated distance.
                // this can happen in two specific circumstances:
                // - floating point issues (`minDistance` is just ever so slightly larger than the calculated distance)
                // - the slider was placed with a higher beat snap active than the current one,
                //   therefore snapping it to the current beat snap distance would mean extrapolating it beyond its actual shape as defined by its control points
                minDistance = Math.Min(minDistance, HitObject.Path.CalculatedDistance);

                // Add a small amount to the proposed distance to make it easier to snap to the full length of the slider.
                proposedDistance = distanceSnapProvider?.FindSnappedDistance((float)proposedDistance + 1, HitObject.StartTime, HitObject) ?? proposedDistance;
                if (!double.IsFinite(proposedDistance))
                    proposedDistance = minDistance;
                proposedDistance = Math.Clamp(proposedDistance, minDistance, Math.Max(minDistance, HitObject.Path.CalculatedDistance));
            }

            if (!double.IsFinite(proposedVelocity) || proposedVelocity <= 0)
                proposedVelocity = oldVelocityMultiplier;

            if (Precision.AlmostEquals(proposedDistance, HitObject.Path.Distance) && Precision.AlmostEquals(proposedVelocity, HitObject.SliderVelocityMultiplier))
                return;

            HitObject.SliderVelocityMultiplier = proposedVelocity;
            HitObject.Path.ExpectedDistance.Value = proposedDistance;
            editorBeatmap?.Update(HitObject);
        }

        /// <summary>
        /// Trims control points from the end of the slider path which are not required to reach the expected end of the slider.
        /// </summary>
        /// <param name="sliderPath">The slider path to trim control points of.</param>
        private void trimExcessControlPoints(SliderPath sliderPath)
        {
            if (!sliderPath.ExpectedDistance.Value.HasValue)
                return;

            using var enumerator = sliderPath.GetSegmentEnds().GetEnumerator();

            for (int i = 1; i < sliderPath.ControlPoints.Count - 1; i++)
            {
                if (!sliderPath.ControlPoints[i].Type.HasValue) continue;

                if (enumerator.MoveNext() && Precision.AlmostBigger(enumerator.Current, 1, 1E-3))
                {
                    sliderPath.ControlPoints.RemoveRange(i + 1, sliderPath.ControlPoints.Count - i - 1);
                    sliderPath.ControlPoints[^1].Type = null;
                    break;
                }
            }
        }

        /// <summary>
        /// Finds the expected distance value for which the slider end is closest to the mouse position.
        /// </summary>
        private double findClosestPathDistance(MouseEvent e)
        {
            const double step1 = 10;
            const double step2 = 0.1;
            const double longer_distance_bias = 0.01;

            var desiredPosition = ToLocalSpace(e.ScreenSpaceMousePosition) - HitObject.Position - lengthAdjustMouseOffset;
            if (!float.IsFinite(desiredPosition.X) || !float.IsFinite(desiredPosition.Y))
                return 0;

            if (!fullPathCache.IsValid)
                fullPathCache.Value = new SliderPath(HitObject.Path.ControlPoints);

            if (fullPathCache.Value.CalculatedDistance <= Precision.DOUBLE_EPSILON || !double.IsFinite(fullPathCache.Value.CalculatedDistance))
                return 0;

            // Do a linear search to find the closest point on the path to the mouse position.
            double bestValue = 0;
            double minDistance = double.MaxValue;

            for (double d = 0; d <= fullPathCache.Value.CalculatedDistance; d += step1)
            {
                double t = d / fullPathCache.Value.CalculatedDistance;
                double dist = Vector2.Distance(fullPathCache.Value.PositionAt(t), desiredPosition) - d * longer_distance_bias;

                if (dist >= minDistance) continue;

                minDistance = dist;
                bestValue = d;
            }

            // Do another linear search to fine-tune the result.
            double maxValue = Math.Min(bestValue + step1, fullPathCache.Value.CalculatedDistance);

            for (double d = bestValue - step1; d <= maxValue; d += step2)
            {
                double t = d / fullPathCache.Value.CalculatedDistance;
                double dist = Vector2.Distance(fullPathCache.Value.PositionAt(t), desiredPosition) - d * longer_distance_bias;

                if (dist >= minDistance) continue;

                minDistance = dist;
                bestValue = d;
            }

            return bestValue;
        }

        #endregion

        protected override bool OnDragStart(DragStartEvent e)
        {
            if (placementControlPoint == null)
                return base.OnDragStart(e);

            ControlPointVisualiser?.DragStarted(placementControlPoint);
            return true;
        }

        protected override void OnDrag(DragEvent e)
        {
            base.OnDrag(e);

            if (placementControlPoint != null)
                ControlPointVisualiser?.DragInProgress(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (placementControlPoint != null)
                endControlPointPlacement();
        }

        private void endControlPointPlacement()
        {
            if (IsDragged)
                ControlPointVisualiser?.DragEnded();

            if (placementControlPoint != null)
            {
                editorBeatmap?.Update(HitObject);
                if (editorBeatmap != null)
                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }

            placementControlPoint = null;
            changeHandler?.EndChange();
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!IsSelected)
                return false;

            if (e.Key == Key.F && e.ControlPressed && e.ShiftPressed)
            {
                convertToStream();
                return true;
            }

            if (isAdjustingLength && e.ShiftPressed != adjustVelocityMomentary)
            {
                adjustVelocityMomentary = e.ShiftPressed;
                adjustLength(desiredDistance, adjustVelocityMomentary);
                return true;
            }

            return false;
        }

        protected override void OnKeyUp(KeyUpEvent e)
        {
            if (!IsSelected || !isAdjustingLength || e.ShiftPressed == adjustVelocityMomentary) return;

            adjustVelocityMomentary = e.ShiftPressed;
            adjustLength(desiredDistance, adjustVelocityMomentary);
        }

        private PathControlPoint addControlPoint(Vector2 position)
        {
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
                position = HitObject.Position;

            position -= HitObject.Position;

            int insertionIndex = controlPoints.Count <= 1 ? controlPoints.Count : 1;
            float minDistance = float.MaxValue;

            for (int i = 0; i < controlPoints.Count - 1; i++)
            {
                float dist = new Line(controlPoints[i].Position, controlPoints[i + 1].Position).DistanceToPoint(position);

                if (dist < minDistance)
                {
                    insertionIndex = i + 1;
                    minDistance = dist;
                }
            }

            var pathControlPoint = new PathControlPoint { Position = position };

            // Move the control points from the insertion index onwards to make room for the insertion
            controlPoints.Insert(insertionIndex, pathControlPoint);

            ControlPointVisualiser?.EnsureValidPathTypes();

            HitObject.SnapTo(distanceSnapProvider);

            if (!HitObject.Path.HasValidLengthForPlacement)
                HitObject.Path.ExpectedDistance.Value = null;

            return pathControlPoint;
        }

        private void removeControlPoints(List<PathControlPoint> toRemove)
        {
            // Ensure that there are any points to be deleted
            if (toRemove.Count == 0)
                return;

            PathType initialType = controlPoints[0].Type ?? PathType.BEZIER;

            foreach (var c in toRemove)
            {
                // The first control point in the slider must have a type, so take it from the previous "first" one
                // Todo: Should be handled within SliderPath itself
                if (c == controlPoints[0] && controlPoints.Count > 1 && controlPoints[1].Type == null)
                    controlPoints[1].Type = controlPoints[0].Type;

                controlPoints.Remove(c);
            }

            // If there are 0 or 1 remaining control points, it is in a degenerate form and should be deleted
            if (controlPoints.Count <= 1)
            {
                placementHandler?.Delete(HitObject);
                return;
            }

            if (controlPoints[0].Type == null)
                controlPoints[0].Type = initialType;

            // The path will have a non-zero offset if the head is removed, but sliders don't support this behaviour since the head is positioned at the slider's position
            // So the slider needs to be offset by this amount instead, and all control points offset backwards such that the path is re-positioned at (0, 0)
            Vector2 first = controlPoints[0].Position;
            if (float.IsFinite(first.X) && float.IsFinite(first.Y) && !Precision.AlmostEquals(first, Vector2.Zero))
            {
                int cpCount = controlPoints.Count;
                for (int i = 0; i < cpCount; i++)
                    controlPoints[i].Position -= first;

                HitObject.Position += first;
            }

            ControlPointVisualiser?.EnsureValidPathTypes();

            // Snap the slider to the current beat divisor before checking length validity.
            HitObject.SnapTo(distanceSnapProvider);

            // If snapping resulted in an invalid length (e.g. the slider is shorter than a single beat snap divisor tick),
            // fall back to the unsnapped calculated distance instead of deleting the slider.
            if (!HitObject.Path.HasValidLengthForPlacement)
                HitObject.Path.ExpectedDistance.Value = null;

            if (!HitObject.Path.HasValidLengthForPlacement)
            {
                placementHandler?.Delete(HitObject);
                return;
            }

            editorBeatmap?.Update(HitObject);
            if (editorBeatmap != null)
                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
        }

        private void splitControlPoints(List<PathControlPoint> controlPointsToSplitAt)
        {
            if (editorBeatmap == null)
                return;

            // Arbitrary gap in milliseconds to put between split slider pieces
            const double split_gap = 100;

            // Ensure that there are any points to be split
            if (controlPointsToSplitAt.Count == 0)
                return;

            changeHandler?.BeginChange();
            try
            {
                editorBeatmap.SelectedHitObjects.Clear();

                var orderedSplitPoints = new List<PathControlPoint>();
                for (int i = 1; i < controlPoints.Count - 1; i++)
                {
                    var p = controlPoints[i];
                    if (p.Type != null && controlPointsToSplitAt.Contains(p))
                        orderedSplitPoints.Add(p);
                }

                foreach (var splitPoint in orderedSplitPoints)
                {
                    // Split off the section of slider before this control point so the remaining control points to split are in the latter part of the slider.
                    int index = controlPoints.IndexOf(splitPoint);

                    if (index <= 0)
                        continue;

                    // Extract the split portion and remove from the original slider.
                    var splitControlPoints = new List<PathControlPoint>(index + 1);
                    for (int i = 0; i <= index; i++)
                        splitControlPoints.Add(controlPoints[i]);

                    controlPoints.RemoveRange(0, index);

                    var originPosition = splitControlPoints[0].Position;
                    int splitCount = splitControlPoints.Count;
                    var pathControlPoints = new PathControlPoint[splitCount];

                    for (int i = 0; i < splitCount; i++)
                    {
                        var o = splitControlPoints[i];
                        pathControlPoints[i] = new PathControlPoint(o.Position - originPosition, i == splitCount - 1 ? null : o.Type);
                    }

                    var newSlider = new Slider
                    {
                        StartTime = HitObject.StartTime,
                        Position = HitObject.Position + originPosition,
                        NewCombo = HitObject.NewCombo,
                        Samples = HitObject.Samples.Select(s => s.With()).ToList(),
                        RepeatCount = HitObject.RepeatCount,
                        NodeSamples = HitObject.NodeSamples.Select(n => (IList<HitSampleInfo>)n.Select(s => s.With()).ToList()).ToList(),
                        Path = new SliderPath(pathControlPoints)
                    };

                    // Increase the start time of the slider before adding the new slider so the new slider is immediately inserted at the correct index and internal state remains valid.
                    HitObject.StartTime += split_gap;

                    editorBeatmap.Add(newSlider);

                    HitObject.NewCombo = false;
                    HitObject.Path.ExpectedDistance.Value -= newSlider.Path.CalculatedDistance;
                    HitObject.StartTime += newSlider.SpanDuration;

                    // In case the remainder of the slider has no length left over, give it length anyways so we don't get a 0 length slider.
                    if (HitObject.Path.ExpectedDistance.Value <= Precision.DOUBLE_EPSILON)
                    {
                        HitObject.Path.ExpectedDistance.Value = null;
                    }
                }

                // Once all required pieces have been split off, the original slider has the final split.
                // As a final step, we must reset its control points to have an origin of (0,0).
                Vector2 first = controlPoints[0].Position;
                if (float.IsFinite(first.X) && float.IsFinite(first.Y))
                {
                    foreach (var c in controlPoints)
                        c.Position -= first;
                    HitObject.Position += first;
                }
                editorBeatmap.Update(HitObject);
                editorBeatmap.SelectedHitObjects.Add(HitObject);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }
            finally
            {
                changeHandler?.EndChange();
            }
        }

        // duplicated in `JuiceStreamSelectionBlueprint.convertToStream()`
        // consider extracting common helper when applying changes here
        private void convertToStream()
        {
            if (editorBeatmap == null || beatDivisor == null || beatDivisor.Value <= 0)
                return;

            var timingPoint = editorBeatmap.ControlPointInfo.TimingPointAt(HitObject.StartTime);
            if (timingPoint.BeatLength <= 0 || HitObject.Duration <= 0)
                return;

            if (!double.IsFinite(HitObject.StartTime) || !double.IsFinite(HitObject.Duration))
                return;

            double streamSpacing = timingPoint.BeatLength / beatDivisor.Value;
            if (streamSpacing < 1 || !double.IsFinite(streamSpacing))
                return;

            double endTime = HitObject.GetEndTime();
            if (!double.IsFinite(endTime))
                return;

            changeHandler?.BeginChange();
            try
            {
                var newCircles = new List<HitCircle>();
                int i = 0;
                double time = HitObject.StartTime;

                while (!Precision.DefinitelyBigger(time, endTime, 1))
                {
                    // positionWithRepeats is a fractional number in the range of [0, HitObject.SpanCount()]
                    // and indicates how many fractional spans of a slider have passed up to time.
                    double positionWithRepeats = (time - HitObject.StartTime) / HitObject.Duration * HitObject.SpanCount();
                    double pathPosition = positionWithRepeats - (int)positionWithRepeats;
                    // every second span is in the reverse direction - need to reverse the path position.
                    if (positionWithRepeats % 2 >= 1)
                        pathPosition = 1 - pathPosition;

                    Vector2 position = HitObject.Position + HitObject.Path.PositionAt(pathPosition);
                    if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
                        position = HitObject.Position;

                    var circle = new HitCircle
                    {
                        StartTime = time,
                        Position = position,
                        NewCombo = i == 0 && HitObject.NewCombo,
                        ComboOffset = i == 0 ? HitObject.ComboOffset : 0,
                        Samples = HitObject.HeadCircle.Samples.Select(s => s.With()).ToList()
                    };

                    editorBeatmap.Add(circle);
                    newCircles.Add(circle);

                    i += 1;
                    time = HitObject.StartTime + i * streamSpacing;
                }

                editorBeatmap.Remove(HitObject);

                editorBeatmap.SelectedHitObjects.Clear();
                editorBeatmap.SelectedHitObjects.AddRange(newCircles);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }
            finally
            {
                changeHandler?.EndChange();
            }
        }

        public override MenuItem[] ContextMenuItems => new MenuItem[]
        {
            new OsuMenuItem("Add control point", MenuItemType.Standard, () =>
            {
                changeHandler?.BeginChange();
                try
                {
                    addControlPoint(lastRightClickPosition);
                    editorBeatmap?.Update(HitObject);
                    if (editorBeatmap != null)
                        Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
                }
                finally
                {
                    changeHandler?.EndChange();
                }
            })
            {
                Hotkey = new Hotkey(new KeyCombination(InputKey.Control, InputKey.MouseLeft))
            },
            new OsuMenuItem("Convert to stream", MenuItemType.Destructive, convertToStream)
            {
                Hotkey = new Hotkey(new KeyCombination(InputKey.Control, InputKey.Shift, InputKey.F))
            },
        };

        // Always refer to the drawable object's slider body so subsequent movement deltas are calculated with updated positions.
        public override Vector2 ScreenSpaceSelectionPoint => DrawableObject?.SliderBody is { } startBody
            ? startBody.ToScreenSpace(startBody.PathOffset)
            : BodyPiece.ToScreenSpace(BodyPiece.PathStartLocation);

        public override void GetSnapPoints(List<Vector2> points)
        {
            points.Add(ScreenSpaceSelectionPoint);

            var body = DrawableObject?.SliderBody;
            points.Add(body != null ? body.ToScreenSpace(body.PathEndOffset) : BodyPiece.ToScreenSpace(BodyPiece.PathEndLocation));

            if (body == null)
                return;

            var controlPoints = HitObject.Path.ControlPoints;
            PathType? currentPathType = null;

            // Skip the last control point because its always either not on the slider path or exactly on the slider end
            for (int i = 0; i < controlPoints.Count - 1; i++)
            {
                var controlPoint = controlPoints[i];

                if (controlPoint.Type is not null)
                    currentPathType = controlPoint.Type;

                // Skip the first control point because it is already covered by the slider head
                if (i == 0)
                    continue;

                if (controlPoint.Type is null && currentPathType != PathType.LINEAR)
                    continue;

                points.Add(body.ToScreenSpace(body.PathOffset + controlPoint.Position));
            }
        }

        protected override Vector2[] ScreenSpaceAdditionalNodes
        {
            get
            {
                var list = new List<Vector2>();
                GetSnapPoints(list);
                if (list.Count <= 1)
                    return Array.Empty<Vector2>();

                var nodes = new Vector2[list.Count - 1];
                for (int i = 1; i < list.Count; i++)
                    nodes[i - 1] = list[i];
                return nodes;
            }
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            if (!float.IsFinite(screenSpacePos.X) || !float.IsFinite(screenSpacePos.Y))
                return false;

            if (BodyPiece.ReceivePositionalInputAt(screenSpacePos) && (IsSelected || (DrawableObject?.Body?.Alpha > 0) || (DrawableObject?.HeadCircle?.Alpha > 0)))
                return true;

            if (ControlPointVisualiser == null)
                return false;

            var pieces = ControlPointVisualiser.Pieces;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (pieces[i].ReceivePositionalInputAt(screenSpacePos))
                    return true;
            }

            return false;
        }

        protected virtual SliderCircleOverlay CreateCircleOverlay(Slider slider, SliderPosition position) => new SliderCircleOverlay(slider, position);

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (isAdjustingLength)
            {
                changeHandler?.EndChange();
                isAdjustingLength = false;
            }

            if (placementControlPoint != null)
                endControlPointPlacement();

            if (TailOverlay?.EndDragMarker != null)
            {
                TailOverlay.EndDragMarker.StartDrag -= startAdjustingLength;
                TailOverlay.EndDragMarker.Drag -= adjustLength;
                TailOverlay.EndDragMarker.EndDrag -= endAdjustLength;
            }

            ControlPointVisualiser?.Expire();
            ControlPointVisualiser = null;

            controlPoints.UnbindAll();
            pathVersion.UnbindAll();
            selectedObjects.UnbindAll();
            showHitMarkers.UnbindAll();
        }
    }
}
