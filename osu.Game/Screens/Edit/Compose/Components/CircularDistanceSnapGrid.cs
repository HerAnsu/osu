// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Utils;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects.Types;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public abstract partial class CircularDistanceSnapGrid : DistanceSnapGrid
    {
        protected CircularDistanceSnapGrid(Vector2 startPosition, double startTime, double? endTime = null, IHasSliderVelocity? sliderVelocitySource = null)
            : base(startPosition, startTime, endTime, sliderVelocitySource)
        {
        }

        protected override void CreateContent()
        {
            const float crosshair_thickness = 1;
            const float crosshair_max_size = 10;

            AddRangeInternal(new[]
            {
                new Box
                {
                    Origin = Anchor.Centre,
                    Position = StartPosition,
                    Width = crosshair_thickness,
                    EdgeSmoothness = new Vector2(1),
                    Height = Math.Min(crosshair_max_size, DistanceBetweenTicks * 2),
                },
                new Box
                {
                    Origin = Anchor.Centre,
                    Position = StartPosition,
                    EdgeSmoothness = new Vector2(1),
                    Width = Math.Min(crosshair_max_size, DistanceBetweenTicks * 2),
                    Height = crosshair_thickness,
                }
            });

            if (DistanceBetweenTicks <= 0 || !float.IsFinite(DistanceBetweenTicks))
                return;

            float dx = Math.Max(StartPosition.X, DrawWidth - StartPosition.X);
            float dy = Math.Max(StartPosition.Y, DrawHeight - StartPosition.Y);
            float maxDistance = new Vector2(dx, dy).Length;
            int requiredCircles = Math.Clamp(Math.Min(MaxIntervals, (int)(maxDistance / DistanceBetweenTicks)), 0, 1000);

            // We need to offset the drawn lines to the next valid snap for the currently selected divisor.
            //
            // Picture the scenario where the user has just placed an object on a 1/2 snap, then changes to
            // 1/3 snap and expects to be able to place the next object on a valid 1/3 snap, regardless of the
            // fact that the 1/2 snap reference object is not valid for 1/3 snapping.
            float offset = (float)(SnapProvider.FindSnappedDistance(0, StartTime, SliderVelocitySource) * DistanceSpacingMultiplier.Value);

            for (int i = 0; i < requiredCircles; i++)
            {
                const float thickness = 4;
                float diameter = (offset + (i + 1) * DistanceBetweenTicks + thickness / 2) * 2;
                if (diameter <= 0 || !float.IsFinite(diameter))
                    continue;

                AddInternal(new Ring(StartTime, GetColourForIndexFromPlacement(i), SliderVelocitySource)
                {
                    Position = StartPosition,
                    Origin = Anchor.Centre,
                    Size = new Vector2(diameter),
                    InnerRadius = Math.Clamp(thickness * 1f / diameter, 0f, 1f),
                });
            }
        }

        public override (Vector2 position, double time) GetSnappedPosition(Vector2 position, double? fixedTime = null)
        {
            if (MaxIntervals <= 0 || DistanceBetweenTicks <= 0 || !float.IsFinite(DistanceBetweenTicks) || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
                return (StartPosition, StartTime);

            // This grid implementation factors in the user's distance spacing specification,
            // which is usually not considered by an `IDistanceSnapProvider`.
            float distanceSpacingMultiplier = Math.Max(0.01f, (float)DistanceSpacingMultiplier.Value);
            if (!float.IsFinite(distanceSpacingMultiplier))
                distanceSpacingMultiplier = 1;

            Vector2 travelVector = position - StartPosition;

            // We need a non-zero travel vector in order to find a valid direction.
            if (travelVector.LengthSquared < Precision.FLOAT_EPSILON || !float.IsFinite(travelVector.X) || !float.IsFinite(travelVector.Y))
                travelVector = new Vector2(0, -1);

            float travelLength = travelVector.Length;

            // FindSnappedDistance will always round down, but we want to potentially round upwards.
            travelLength += DistanceBetweenTicks / 2;

            // We never want to snap towards zero.
            if (travelLength < DistanceBetweenTicks)
                travelLength = DistanceBetweenTicks;

            float snappedDistance = fixedTime != null
                ? SnapProvider.DurationToDistance(fixedTime.Value - StartTime, StartTime, SliderVelocitySource)
                // When interacting with the resolved snap provider, the distance spacing multiplier should first be removed
                // to allow for snapping at a non-multiplied ratio.
                : SnapProvider.FindSnappedDistance(travelLength / distanceSpacingMultiplier, StartTime, SliderVelocitySource);

            if (!float.IsFinite(snappedDistance) || snappedDistance < 0)
                snappedDistance = DistanceBetweenTicks;

            double snappedTime = StartTime + SnapProvider.DistanceToDuration(snappedDistance, StartTime, SliderVelocitySource);

            if (LatestEndTime != null && (snappedTime > LatestEndTime || !double.IsFinite(snappedTime)))
            {
                double tickLength = Beatmap.GetBeatLengthAtTime(StartTime);
                if (tickLength <= 0 || !double.IsFinite(tickLength))
                    tickLength = 500;

                snappedDistance = SnapProvider.DurationToDistance(MaxIntervals * tickLength, StartTime, SliderVelocitySource);
                if (!float.IsFinite(snappedDistance) || snappedDistance < 0)
                    snappedDistance = DistanceBetweenTicks;

                snappedTime = StartTime + SnapProvider.DistanceToDuration(snappedDistance, StartTime, SliderVelocitySource);
            }

            if (!double.IsFinite(snappedTime))
                snappedTime = StartTime;

            // The multiplier can then be reapplied to the final position.
            var dir = travelVector.LengthSquared > Precision.FLOAT_EPSILON ? travelVector.Normalized() : new Vector2(0, -1);
            Vector2 snappedPosition = StartPosition + dir * snappedDistance * distanceSpacingMultiplier;

            if (!float.IsFinite(snappedPosition.X) || !float.IsFinite(snappedPosition.Y))
                snappedPosition = StartPosition;

            return (snappedPosition, snappedTime);
        }

        private partial class Ring : CircularProgress
        {
            [Resolved]
            private IDistanceSnapProvider snapProvider { get; set; } = null!;

            [Resolved]
            private EditorClock? editorClock { get; set; }

            private readonly double startTime;
            private readonly IHasSliderVelocity? sliderVelocitySource;

            private readonly Color4 baseColour;

            public Ring(double startTime, Color4 baseColour, IHasSliderVelocity? sliderVelocitySource)
            {
                this.startTime = startTime;
                this.sliderVelocitySource = sliderVelocitySource;

                Colour = this.baseColour = baseColour;

                Progress = 1;
            }

            protected override void Update()
            {
                base.Update();

                if (editorClock == null)
                    return;

                float distanceSpacingMultiplier = (float)snapProvider.DistanceSpacingMultiplier.Value;
                double timeFromReferencePoint = editorClock.CurrentTime - startTime;

                if (!double.IsFinite(timeFromReferencePoint) || !float.IsFinite(distanceSpacingMultiplier))
                    return;

                float distanceForCurrentTime = snapProvider.DurationToDistance(timeFromReferencePoint, startTime, sliderVelocitySource)
                                               * distanceSpacingMultiplier;

                if (!float.IsFinite(distanceForCurrentTime))
                    return;

                float diff = Math.Abs(distanceForCurrentTime - Size.X / 2);
                float timeBasedAlpha = float.IsFinite(diff) ? 1 - Math.Clamp(diff / 30, 0, 1) : 0;

                Colour = baseColour.Opacity(Math.Max(baseColour.A, timeBasedAlpha));
            }
        }
    }
}
