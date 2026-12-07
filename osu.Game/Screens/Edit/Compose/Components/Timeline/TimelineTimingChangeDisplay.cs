// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Screens.Edit.Components.Timelines.Summary.Parts;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// The part of the timeline that displays the control points.
    /// </summary>
    public partial class TimelineTimingChangeDisplay : TimelinePart<TimelineTimingChangeDisplay.TimingPointPiece>
    {
        [Resolved]
        private Timeline timeline { get; set; } = null!;

        /// <summary>
        /// The visible time/position range of the timeline.
        /// </summary>
        private (float min, float max) visibleRange = (float.MinValue, float.MaxValue);

        private readonly Cached groupCache = new Cached();

        private ControlPointInfo controlPointInfo = null!;

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            base.LoadBeatmap(beatmap);

            if (controlPointInfo != null)
                controlPointInfo.ControlPointsChanged -= onControlPointsChanged;

            controlPointInfo = beatmap.ControlPointInfo;
            controlPointInfo.ControlPointsChanged += onControlPointsChanged;
        }

        private void onControlPointsChanged() => groupCache.Invalidate();

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (controlPointInfo != null)
                controlPointInfo.ControlPointsChanged -= onControlPointsChanged;
        }

        protected override void Update()
        {
            base.Update();

            if (timeline == null || DrawWidth <= 0 || !float.IsFinite(DrawWidth)) return;

            (float, float) newRange = (
                (ToLocalSpace(timeline.ScreenSpaceDrawQuad.TopLeft).X - TimingPointPiece.WIDTH) / DrawWidth * Content.RelativeChildSize.X,
                (ToLocalSpace(timeline.ScreenSpaceDrawQuad.TopRight).X + TimingPointPiece.WIDTH) / DrawWidth * Content.RelativeChildSize.X);

            if (!float.IsFinite(newRange.Item1) || !float.IsFinite(newRange.Item2))
                return;

            if (visibleRange != newRange)
            {
                visibleRange = newRange;
                groupCache.Invalidate();
            }

            if (!groupCache.IsValid)
            {
                recreateDrawableGroups();
                groupCache.Validate();
            }
        }

        private void recreateDrawableGroups()
        {
            var timingPoints = controlPointInfo.TimingPoints;

            // Remove groups outside the visible range (or timing points which have since been removed from the beatmap).
            var children = Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var drawableGroup = children[i];
                if (!shouldBeVisible(drawableGroup.Point) || !containsTimingPoint(timingPoints, drawableGroup.Point))
                    drawableGroup.Expire();
            }

            int count = timingPoints.Count;
            if (count == 0)
                return;

            int low = 0;
            int high = count - 1;
            int startIndex = 0;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (timingPoints[mid].Time >= visibleRange.min)
                {
                    startIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            // Add remaining / new ones in visible range.
            for (int i = startIndex; i < count; i++)
            {
                var t = timingPoints[i];
                if (t.Time > visibleRange.max)
                    break;

                attemptAddTimingPoint(t);
            }
        }

        private void attemptAddTimingPoint(TimingControlPoint point)
        {
            if (!shouldBeVisible(point))
                return;

            var children = Children;
            for (int i = 0; i < children.Count; i++)
            {
                if (ReferenceEquals(children[i].Point, point))
                    return;
            }

            Add(new TimingPointPiece(point));
        }

        private bool shouldBeVisible(TimingControlPoint point) => point.Time >= visibleRange.min && point.Time <= visibleRange.max;

        private static bool containsTimingPoint(IReadOnlyList<TimingControlPoint> timingPoints, TimingControlPoint point)
        {
            int low = 0;
            int high = timingPoints.Count - 1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                var cur = timingPoints[mid];

                if (ReferenceEquals(cur, point))
                    return true;

                if (cur.Time < point.Time)
                    low = mid + 1;
                else if (cur.Time > point.Time)
                    high = mid - 1;
                else
                {
                    for (int i = mid - 1; i >= 0 && timingPoints[i].Time == point.Time; i--)
                    {
                        if (ReferenceEquals(timingPoints[i], point))
                            return true;
                    }

                    for (int i = mid + 1; i < timingPoints.Count && timingPoints[i].Time == point.Time; i++)
                    {
                        if (ReferenceEquals(timingPoints[i], point))
                            return true;
                    }

                    return false;
                }
            }

            return false;
        }

        public partial class TimingPointPiece : CompositeDrawable
        {
            public const float WIDTH = 16;

            public readonly TimingControlPoint Point;

            private readonly BindableNumber<double> beatLength;

            protected OsuSpriteText Label { get; private set; } = null!;

            public TimingPointPiece(TimingControlPoint timingPoint)
            {
                RelativePositionAxes = Axes.X;

                RelativeSizeAxes = Axes.Y;
                Width = WIDTH;
                Height = 0.5f;

                Anchor = Anchor.BottomLeft;
                Origin = Anchor.BottomLeft;

                Point = timingPoint;

                if (double.IsFinite(Point.Time))
                    X = (float)Point.Time;

                beatLength = timingPoint.BeatLengthBindable.GetBoundCopy();
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                InternalChildren = new Drawable[]
                {
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Point.GetRepresentingColour(colours),
                        Masking = true,
                        CornerRadius = 3,
                        Child = new Box
                        {
                            Colour = Color4.White,
                            RelativeSizeAxes = Axes.Both,
                        },
                    },
                    Label = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Rotation = 90,
                        Padding = new MarginPadding { Horizontal = 2 },
                        Font = OsuFont.Default.With(size: 9, weight: FontWeight.Bold),
                    }
                };

                beatLength.BindValueChanged(beatLength =>
                {
                    double bpm = beatLength.NewValue > 0 && double.IsFinite(beatLength.NewValue)
                        ? 60000 / beatLength.NewValue
                        : 0;
                    Label.Text = $"{bpm:0.#} BPM";
                }, true);
            }

            protected override void Update()
            {
                base.Update();

                if (double.IsFinite(Point.Time))
                {
                    float targetX = (float)Point.Time;
                    if (X != targetX)
                        X = targetX;
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                beatLength.UnbindAll();
            }
        }
    }
}
