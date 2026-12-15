// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osuTK;

namespace osu.Game.Rulesets.Osu.Skinning
{
    /// <summary>
    /// A <see cref="SliderBody"/> which changes its curve depending on the snaking progress.
    /// </summary>
    public abstract partial class SnakingSliderBody : SliderBody, ISliderProgress
    {
        public readonly List<Vector2> CurrentCurve = new List<Vector2>();

        public readonly Bindable<bool> SnakingIn = new Bindable<bool>();
        public readonly Bindable<bool> SnakingOut = new Bindable<bool>();

        public double? SnakedStart { get; private set; }
        public double? SnakedEnd { get; private set; }

        public override float PathRadius
        {
            get => base.PathRadius;
            set
            {
                if (base.PathRadius == value)
                    return;

                base.PathRadius = value;

                if (drawableSlider != null)
                    Refresh();
            }
        }

        public override Vector2 PathOffset => snakedPathOffset;

        public override Vector2 PathEndOffset => snakedPathEndOffset;

        /// <summary>
        /// The top-left position of the path when fully snaked.
        /// </summary>
        private Vector2 snakedPosition;

        /// <summary>
        /// The offset of the path from <see cref="snakedPosition"/> when fully snaked.
        /// </summary>
        private Vector2 snakedPathOffset;

        /// <summary>
        /// The offset of the end of path from <see cref="snakedPosition"/> when fully snaked.
        /// </summary>
        private Vector2 snakedPathEndOffset;

        private DrawableSlider drawableSlider = null!;
        private bool hasRefreshed;

        [BackgroundDependencyLoader]
        private void load(DrawableHitObject drawableObject)
        {
            drawableSlider = (DrawableSlider)drawableObject;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (!hasRefreshed)
                Refresh();
        }

        public void UpdateProgress(double completionProgress)
        {
            if (drawableSlider.HitObject == null)
                return;

            Slider slider = drawableSlider.HitObject;

            double start = 0;
            double end = SnakingIn.Value ? Math.Clamp((Time.Current - (slider.StartTime - slider.TimePreempt)) / (slider.TimePreempt / 3), 0, 1) : 1;

            if (!SnakingOut.Value && end == 1)
            {
                setRange(0, 1);
                return;
            }

            int spanCount = slider.SpanCount();
            int span = slider.SpanAt(completionProgress);
            double spanProgress = slider.ProgressAt(completionProgress);

            if (span >= spanCount - 1)
            {
                if (Math.Min(span, spanCount - 1) % 2 == 1)
                {
                    start = 0;
                    end = SnakingOut.Value ? spanProgress : 1;
                }
                else
                {
                    start = SnakingOut.Value ? spanProgress : 0;
                }
            }

            setRange(start, end);
        }

        public void Refresh()
        {
            if (drawableSlider.HitObject == null)
                return;

            hasRefreshed = true;

            var calculatedPath = drawableSlider.HitObject.Path.CalculatedPath;
            int count = calculatedPath.Count;

            if (count > 0)
            {
                float radius = PathRadius;
                Vector2 first = calculatedPath[0];
                float minX = first.X;
                float minY = first.Y;
                float maxX = minX;
                float maxY = minY;

                if (calculatedPath is Vector2[] array)
                {
                    for (int i = 1; i < array.Length; i++)
                    {
                        Vector2 v = array[i];
                        if (v.X < minX) minX = v.X;
                        if (v.X > maxX) maxX = v.X;
                        if (v.Y < minY) minY = v.Y;
                        if (v.Y > maxY) maxY = v.Y;
                    }
                }
                else
                {
                    for (int i = 1; i < count; i++)
                    {
                        Vector2 v = calculatedPath[i];
                        if (v.X < minX) minX = v.X;
                        if (v.X > maxX) maxX = v.X;
                        if (v.Y < minY) minY = v.Y;
                        if (v.Y > maxY) maxY = v.Y;
                    }
                }

                // Matches Path.vertexBounds exactly without mutating Path.Vertices or toggling Path.AutoSizeAxes twice.
                minX = Math.Min(0, minX - radius);
                minY = Math.Min(0, minY - radius);
                maxX = Math.Max(0, maxX + radius);
                maxY = Math.Max(0, maxY + radius);

                Vector2 topLeft = new Vector2(minX, minY);
                Size = new Vector2(maxX - minX, maxY - minY);
                updatePathSize();

                snakedPosition = -topLeft;
                snakedPathOffset = first - topLeft;
                snakedPathEndOffset = calculatedPath[count - 1] - topLeft;
            }
            else
            {
                Size = Vector2.Zero;
                updatePathSize();

                snakedPosition = Vector2.Zero;
                snakedPathOffset = Vector2.Zero;
                snakedPathEndOffset = Vector2.Zero;
            }

            double lastSnakedStart = SnakedStart ?? 0;
            double lastSnakedEnd = SnakedEnd ?? 0;

            SnakedStart = null;
            SnakedEnd = null;

            setRange(lastSnakedStart, lastSnakedEnd);
        }

        public override void RecyclePath()
        {
            base.RecyclePath();
            updatePathSize();
        }

        public override void ReleasePathForPool()
        {
            SnakedStart = null;
            SnakedEnd = null;
            base.ReleasePathForPool();
            updatePathSize();
        }

        private void updatePathSize()
        {
            // Force the path to its final size to avoid excessive framebuffer resizes
            Path.AutoSizeAxes = Axes.None;
            Path.Size = Size;
        }

        private void setRange(double p0, double p1)
        {
            if (p0 > p1)
                (p0, p1) = (p1, p0);

            if (SnakedStart == p0 && SnakedEnd == p1) return;

            SnakedStart = p0;
            SnakedEnd = p1;

            if (p0 == 0 && p1 == 1)
            {
                var calculatedPath = drawableSlider.HitObject.Path.CalculatedPath;
                CurrentCurve.Clear();
                CurrentCurve.EnsureCapacity(calculatedPath.Count);
                CurrentCurve.AddRange(calculatedPath);

                SetVertices(CurrentCurve);
                Path.Position = Vector2.Zero;
                return;
            }

            drawableSlider.HitObject.Path.GetPathToProgress(CurrentCurve, p0, p1);

            SetVertices(CurrentCurve);

            // The bounding box of the path expands as it snakes, which in turn shifts the position of the path.
            // Depending on the direction of expansion, it may appear as if the path is expanding towards the position of the slider
            // rather than expanding out from the position of the slider.
            // To remove this effect, the path's position is shifted towards its final snaked position

            Path.Position = snakedPosition - Path.PositionInBoundingBox(Vector2.Zero);
        }
    }
}
