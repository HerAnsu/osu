// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuSelectionScaleHandler : SelectionScaleHandler
    {
        /// <summary>
        /// Whether scaling anchored by the center of the playfield can currently be performed.
        /// </summary>
        public Bindable<bool> CanScaleFromPlayfieldOrigin { get; private set; } = new BindableBool();

        /// <summary>
        /// Whether a single slider is currently selected, which results in a different scaling behaviour.
        /// </summary>
        public Bindable<bool> IsScalingSlider { get; private set; } = new BindableBool();

        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private IDistanceSnapProvider? snapProvider { get; set; }

        private BindableList<HitObject> selectedItems { get; } = new BindableList<HitObject>();

        [BackgroundDependencyLoader]
        private void load()
        {
            selectedItems.BindTo(editorBeatmap.SelectedHitObjects);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedItems.CollectionChanged += (_, _) => updateState();
            editorBeatmap.HitObjectUpdated += hitObjectUpdated;
            updateState();
        }

        private void hitObjectUpdated(HitObject hitObject)
        {
            if (hitObject is OsuHitObject and not Spinner && selectedItems.Contains(hitObject))
                updateState();
        }

        private void updateState()
        {
            var movable = getSelectedMovableObjects();
            var quad = GeometryUtils.GetSurroundingQuad(movable);

            CanScaleX.Value = Precision.DefinitelyBigger(quad.Width, 0);
            CanScaleY.Value = Precision.DefinitelyBigger(quad.Height, 0);
            CanScaleDiagonally.Value = CanScaleX.Value && CanScaleY.Value;
            CanScaleFromPlayfieldOrigin.Value = movable.Count > 0;
            IsScalingSlider.Value = movable.Count == 1 && movable[0] is Slider;
        }

        private Dictionary<OsuHitObject, OriginalHitObjectState>? objectsInScale;
        private Vector2? defaultOrigin;
        private List<Vector2>? originalConvexHull;

        public override void Begin()
        {
            if (OperationInProgress.Value)
                throw new InvalidOperationException($"Cannot {nameof(Begin)} a scale operation while another is in progress!");

            base.Begin();

            changeHandler?.BeginChange();

            var movable = getSelectedMovableObjects();
            objectsInScale = new Dictionary<OsuHitObject, OriginalHitObjectState>(movable.Count);
            for (int i = 0; i < movable.Count; i++)
                objectsInScale[movable[i]] = new OriginalHitObjectState(movable[i]);

            OriginalSurroundingQuad = GeometryUtils.GetSurroundingQuad(objectsInScale.Keys, true);
            originalConvexHull = GeometryUtils.GetConvexHull(objectsInScale.Keys);
            defaultOrigin = GeometryUtils.MinimumEnclosingCircle(originalConvexHull).Item1;
        }

        public override void Update(Vector2 scale, Vector2? origin = null, Axes adjustAxis = Axes.Both, float axisRotation = 0)
        {
            if (!OperationInProgress.Value)
                throw new InvalidOperationException($"Cannot {nameof(Update)} a scale operation without calling {nameof(Begin)} first!");

            if (!float.IsFinite(scale.X) || !float.IsFinite(scale.Y) || !float.IsFinite(axisRotation) || (origin.HasValue && (!float.IsFinite(origin.Value.X) || !float.IsFinite(origin.Value.Y))))
                return;

            Debug.Assert(objectsInScale != null && defaultOrigin != null && OriginalSurroundingQuad != null);

            Vector2 actualOrigin = origin ?? defaultOrigin.Value;
            scale = clampScaleToAdjustAxis(scale, adjustAxis);

            // for the time being, allow resizing of slider paths only if the slider is
            // the only hit object selected. with a group selection, it's likely the user
            // is not looking to change the duration of the slider but expand the whole pattern.
            if (objectsInScale.Count == 1 && objectsInScale.First().Key is Slider slider)
            {
                scaleSlider(slider, scale, actualOrigin, objectsInScale[slider], axisRotation);
            }
            else
            {
                scale = ClampScaleToPlayfieldBounds(scale, actualOrigin, adjustAxis, axisRotation);

                foreach (var (ho, originalState) in objectsInScale)
                {
                    ho.Position = GeometryUtils.GetScaledPosition(scale, actualOrigin, originalState.Position, axisRotation);
                }
            }

            moveSelectionInBounds();
        }

        public override void Commit()
        {
            if (!OperationInProgress.Value)
                return;

            try
            {
                if (objectsInScale != null)
                {
                    foreach (var ho in objectsInScale.Keys)
                        editorBeatmap.Update(ho);

                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
                }
            }
            finally
            {
                changeHandler?.EndChange();

                base.Commit();

                objectsInScale = null;
                OriginalSurroundingQuad = null;
                defaultOrigin = null;
            }
        }

        private List<OsuHitObject> getSelectedMovableObjects()
        {
            var result = new List<OsuHitObject>(selectedItems.Count);
            for (int i = 0; i < selectedItems.Count; i++)
            {
                if (selectedItems[i] is OsuHitObject obj && obj is not Spinner)
                    result.Add(obj);
            }

            return result;
        }

        private Vector2 clampScaleToAdjustAxis(Vector2 scale, Axes adjustAxis)
        {
            switch (adjustAxis)
            {
                case Axes.Y:
                    scale.X = 1;
                    break;

                case Axes.X:
                    scale.Y = 1;
                    break;

                case Axes.None:
                    scale = Vector2.One;
                    break;
            }

            return scale;
        }

        private void scaleSlider(Slider slider, Vector2 scale, Vector2 origin, OriginalHitObjectState originalInfo, float axisRotation = 0)
        {
            Debug.Assert(originalInfo.PathControlPointPositions != null && originalInfo.PathControlPointTypes != null);

            float minScaleFactor = originalInfo.CalculatedDistance > 0 ? (float)(1.01 / originalInfo.CalculatedDistance) : Precision.FLOAT_EPSILON;
            scale = Vector2.ComponentMax(scale, new Vector2(minScaleFactor));

            int count = Math.Min(slider.Path.ControlPoints.Count, originalInfo.PathControlPointPositions.Length);

            // Maintain the path types in case they were defaulted to bezier at some point during scaling
            for (int i = 0; i < count; i++)
            {
                slider.Path.ControlPoints[i].Position = GeometryUtils.GetScaledPosition(scale, Vector2.Zero, originalInfo.PathControlPointPositions[i], axisRotation);
                slider.Path.ControlPoints[i].Type = originalInfo.PathControlPointTypes[i];
            }

            // Snap the slider's length to the current beat divisor
            // to calculate the final resulting duration / bounding box before the final checks.
            updateSliderLength(slider, originalInfo);

            slider.Position = GeometryUtils.GetScaledPosition(scale, origin, originalInfo.Position, axisRotation);

            // If sliderhead and sliderend can fit within playfield bounds, allow scaling
            // and let moveSelectionInBounds() nudge the slider into bounds if it touched an edge.
            Quad scaledQuad = GeometryUtils.GetSurroundingQuad(new OsuHitObject[] { slider }, true);

            if (scaledQuad.Width <= OsuPlayfield.BASE_SIZE.X &&
                scaledQuad.Height <= OsuPlayfield.BASE_SIZE.Y &&
                slider.Path.HasValidLengthForPlacement)
            {
                return;
            }

            for (int i = 0; i < count; i++)
                slider.Path.ControlPoints[i].Position = originalInfo.PathControlPointPositions[i];

            slider.Position = originalInfo.Position;
            slider.Path.ExpectedDistance.Value = originalInfo.ExpectedDistance;
        }

        private void updateSliderLength(Slider slider, OriginalHitObjectState originalInfo)
        {
            if (originalInfo.ExpectedDistance is double origExpected &&
                !Precision.AlmostEquals(origExpected, originalInfo.CalculatedDistance, 0.5))
            {
                double lengthRatio = originalInfo.CalculatedDistance > 0
                    ? slider.Path.CalculatedDistance / originalInfo.CalculatedDistance
                    : 1.0;

                double targetDistance = origExpected * lengthRatio;

                if (snapProvider != null)
                {
                    float snappedDistance = snapProvider.FindSnappedDistance((float)targetDistance, slider.StartTime, slider);

                    if (snappedDistance > 0)
                        targetDistance = snappedDistance;
                }

                if (origExpected <= originalInfo.CalculatedDistance)
                    slider.Path.ExpectedDistance.Value = Math.Min(targetDistance, slider.Path.CalculatedDistance);
                else
                    slider.Path.ExpectedDistance.Value = targetDistance;
            }
            else
            {
                slider.SnapTo(snapProvider);
            }
        }

        private (bool X, bool Y) isQuadInBounds(Quad quad)
        {
            bool xInBounds = (quad.TopLeft.X >= 0) && (quad.BottomRight.X <= OsuPlayfield.BASE_SIZE.X);
            bool yInBounds = (quad.TopLeft.Y >= 0) && (quad.BottomRight.Y <= OsuPlayfield.BASE_SIZE.Y);

            return (xInBounds, yInBounds);
        }

        /// <summary>
        /// Clamp scale for multi-object-scaling where selection does not exceed playfield bounds or flip.
        /// </summary>
        /// <param name="origin">The origin from which the scale operation is performed</param>
        /// <param name="scale">The scale to be clamped</param>
        /// <param name="adjustAxis">The axes to adjust the scale in.</param>
        /// <param name="axisRotation">The rotation of the axes in degrees</param>
        /// <returns>The clamped scale vector</returns>
        public Vector2 ClampScaleToPlayfieldBounds(Vector2 scale, Vector2? origin = null, Axes adjustAxis = Axes.Both, float axisRotation = 0)
        {
            //todo: this is not always correct for selections involving sliders. This approximation assumes each point is scaled independently, but sliderends move with the sliderhead.
            if (objectsInScale == null || adjustAxis == Axes.None)
                return scale;

            Debug.Assert(defaultOrigin != null && OriginalSurroundingQuad != null);

            if (objectsInScale.Count == 1 && objectsInScale.First().Key is Slider)
            {
                var quad = OriginalSurroundingQuad.Value;
                float cosAngle = MathF.Abs(MathF.Cos(float.DegreesToRadians(-axisRotation)));
                float sinAngle = MathF.Abs(MathF.Sin(float.DegreesToRadians(-axisRotation)));
                float maxWidth = Math.Max(quad.Width * cosAngle + quad.Height * sinAngle, 1);
                float maxHeight = Math.Max(quad.Width * sinAngle + quad.Height * cosAngle, 1);

                float maxScaleX = OsuPlayfield.BASE_SIZE.X / maxWidth;
                float maxScaleY = OsuPlayfield.BASE_SIZE.Y / maxHeight;

                scale = clampScaleToAdjustAxis(scale, adjustAxis);

                switch (adjustAxis)
                {
                    case Axes.X:
                        scale.X = Math.Clamp(scale.X, Precision.FLOAT_EPSILON, maxScaleX);
                        break;

                    case Axes.Y:
                        scale.Y = Math.Clamp(scale.Y, Precision.FLOAT_EPSILON, maxScaleY);
                        break;

                    case Axes.Both:
                        float maxScale = Math.Min(maxScaleX, maxScaleY);
                        scale.X = Math.Clamp(scale.X, Precision.FLOAT_EPSILON, maxScale);
                        scale.Y = Math.Clamp(scale.Y, Precision.FLOAT_EPSILON, maxScale);
                        break;
                }

                return scale;
            }

            float cos = MathF.Cos(float.DegreesToRadians(-axisRotation));
            float sin = MathF.Sin(float.DegreesToRadians(-axisRotation));
            scale = clampScaleToAdjustAxis(scale, adjustAxis);
            Vector2 actualOrigin = origin ?? defaultOrigin.Value;
            IEnumerable<Vector2> points;

            if (axisRotation == 0)
            {
                var selectionQuad = OriginalSurroundingQuad.Value;
                points = new[]
                {
                    selectionQuad.TopLeft,
                    selectionQuad.TopRight,
                    selectionQuad.BottomLeft,
                    selectionQuad.BottomRight
                };
            }
            else
                points = originalConvexHull!;

            foreach (var point in points)
                scale = clampToBounds(scale, point, Vector2.Zero, OsuPlayfield.BASE_SIZE);

            return scale;

            // Clamps the scale vector s such that the point p scaled by s is within the rectangle defined by lowerBounds and upperBounds
            Vector2 clampToBounds(Vector2 s, Vector2 p, Vector2 lowerBounds, Vector2 upperBounds)
            {
                p -= actualOrigin;
                lowerBounds -= actualOrigin;
                upperBounds -= actualOrigin;
                // a.X is the rotated X component of p with respect to the X bounds
                // a.Y is the rotated X component of p with respect to the Y bounds
                // b.X is the rotated Y component of p with respect to the X bounds
                // b.Y is the rotated Y component of p with respect to the Y bounds
                var a = new Vector2(cos * cos * p.X - sin * cos * p.Y, -sin * cos * p.X + sin * sin * p.Y);
                var b = new Vector2(sin * sin * p.X + sin * cos * p.Y, sin * cos * p.X + cos * cos * p.Y);

                float sLowerBound, sUpperBound;

                switch (adjustAxis)
                {
                    case Axes.X:
                        (sLowerBound, sUpperBound) = computeBounds(lowerBounds - b, upperBounds - b, a);
                        s.X = Math.Clamp(s.X, sLowerBound, sUpperBound);
                        break;

                    case Axes.Y:
                        (sLowerBound, sUpperBound) = computeBounds(lowerBounds - a, upperBounds - a, b);
                        s.Y = Math.Clamp(s.Y, sLowerBound, sUpperBound);
                        break;

                    case Axes.Both:
                        // Here we compute the bounds for the magnitude multiplier of the scale vector
                        // Therefore the ratio s.X / s.Y will be maintained
                        (sLowerBound, sUpperBound) = computeBounds(lowerBounds, upperBounds, a * s.X + b * s.Y);
                        s.X = s.X < 0
                            ? Math.Clamp(s.X, s.X * sUpperBound, s.X * sLowerBound)
                            : Math.Clamp(s.X, s.X * sLowerBound, s.X * sUpperBound);
                        s.Y = s.Y < 0
                            ? Math.Clamp(s.Y, s.Y * sUpperBound, s.Y * sLowerBound)
                            : Math.Clamp(s.Y, s.Y * sLowerBound, s.Y * sUpperBound);
                        break;
                }

                return s;
            }

            // Computes the bounds for the magnitude of the scaled point p with respect to the bounds lowerBounds and upperBounds
            (float, float) computeBounds(Vector2 lowerBounds, Vector2 upperBounds, Vector2 p)
            {
                // These divisions can be interpreted as calculating the scale factors that need to be applied to p
                // to hit all four edges of the axis-aligned rectangle defined by lowerBounds and upperBounds.
                var sLowerBounds = Vector2.Divide(lowerBounds, p);
                var sUpperBounds = Vector2.Divide(upperBounds, p);

                // If the point is negative, then the bounds are flipped
                if (p.X < 0)
                    (sLowerBounds.X, sUpperBounds.X) = (sUpperBounds.X, sLowerBounds.X);
                if (p.Y < 0)
                    (sLowerBounds.Y, sUpperBounds.Y) = (sUpperBounds.Y, sLowerBounds.Y);

                // If the point is at zero, then any scale will have no effect on the point so the bounds are infinite
                // The float division would already give us infinity for the bounds, but the sign is not consistent so we have to manually set it
                if (Precision.AlmostEquals(p.X, 0))
                    (sLowerBounds.X, sUpperBounds.X) = (float.NegativeInfinity, float.PositiveInfinity);
                if (Precision.AlmostEquals(p.Y, 0))
                    (sLowerBounds.Y, sUpperBounds.Y) = (float.NegativeInfinity, float.PositiveInfinity);

                float min = MathF.Max(sLowerBounds.X, sLowerBounds.Y);
                float max = MathF.Min(sUpperBounds.X, sUpperBounds.Y);

                if (float.IsNaN(min))
                    min = float.NegativeInfinity;
                if (float.IsNaN(max))
                    max = float.PositiveInfinity;

                if (min > max)
                {
                    // This condition can occur if no scaling factor exists that will bring p
                    // inside the axis-aligned rectangle defined by lowerBounds and upperBounds.
                    // Geometrically, this can be interpreted via a ray which starts at the origin of the coordinate space and passes through p.
                    // If such ray never enters the aforementioned axis-aligned rectangle, this condition occurs.
                    // In such a case there is nothing to be done other than prevent scaling altogether.
                    return (1, 1);
                }

                return (min, max);
            }
        }

        private void moveSelectionInBounds()
        {
            Quad quad = GeometryUtils.GetSurroundingQuad(objectsInScale!.Keys, true);

            Vector2 delta = Vector2.Zero;

            if (quad.TopLeft.X < 0)
                delta.X -= quad.TopLeft.X;
            if (quad.TopLeft.Y < 0)
                delta.Y -= quad.TopLeft.Y;

            if (quad.BottomRight.X > OsuPlayfield.BASE_SIZE.X)
                delta.X -= quad.BottomRight.X - OsuPlayfield.BASE_SIZE.X;
            if (quad.BottomRight.Y > OsuPlayfield.BASE_SIZE.Y)
                delta.Y -= quad.BottomRight.Y - OsuPlayfield.BASE_SIZE.Y;

            if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y) || Precision.AlmostEquals(delta, Vector2.Zero))
                return;

            foreach (var (h, _) in objectsInScale!)
                h.Position += delta;
        }

        private struct OriginalHitObjectState
        {
            public Vector2 Position { get; }
            public Vector2[]? PathControlPointPositions { get; }
            public PathType?[]? PathControlPointTypes { get; }
            public double? ExpectedDistance { get; }
            public double CalculatedDistance { get; }

            public OriginalHitObjectState(OsuHitObject hitObject)
            {
                Position = hitObject.Position;

                if (hitObject is IHasPath hasPath)
                {
                    var controlPoints = hasPath.Path.ControlPoints;
                    int count = controlPoints.Count;
                    var positions = new Vector2[count];
                    var types = new PathType?[count];

                    for (int i = 0; i < count; i++)
                    {
                        var cp = controlPoints[i];
                        positions[i] = cp.Position;
                        types[i] = cp.Type;
                    }

                    PathControlPointPositions = positions;
                    PathControlPointTypes = types;
                    ExpectedDistance = hasPath.Path.ExpectedDistance.Value;
                    CalculatedDistance = hasPath.Path.CalculatedDistance;
                }
                else
                {
                    PathControlPointPositions = null;
                    PathControlPointTypes = null;
                    ExpectedDistance = null;
                    CalculatedDistance = 0;
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (OperationInProgress.Value)
            {
                changeHandler?.EndChange();
                OperationInProgress.Value = false;
            }

            selectedItems.UnbindAll();
            CanScaleFromPlayfieldOrigin.UnbindAll();
            IsScalingSlider.UnbindAll();

            if (editorBeatmap.IsNotNull())
                editorBeatmap.HitObjectUpdated -= hitObjectUpdated;
        }
    }
}
