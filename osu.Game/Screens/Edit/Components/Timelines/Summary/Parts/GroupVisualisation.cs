// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    public partial class GroupVisualisation : CompositeDrawable
    {
        public readonly ControlPointGroup Group;

        private readonly IBindableList<ControlPoint> controlPoints = new BindableList<ControlPoint>();

        private bool? showScrollSpeed;

        public GroupVisualisation(ControlPointGroup group, bool? showScrollSpeed = null)
        {
            RelativePositionAxes = Axes.X;

            RelativeSizeAxes = Axes.Both;
            Origin = Anchor.TopLeft;

            Group = group;
            X = (float)group.Time;

            this.showScrollSpeed = showScrollSpeed;
        }

        [BackgroundDependencyLoader]
        private void load(EditorBeatmap beatmap)
        {
            showScrollSpeed ??= beatmap.BeatmapInfo.Ruleset.CreateInstance().EditorShowScrollSpeed;

            controlPoints.BindTo(Group.ControlPoints);
            controlPoints.BindCollectionChanged((_, _) =>
            {
                ClearInternal();

                if (controlPoints.Count == 0)
                    return;

                var points = Group.ControlPoints;
                for (int i = 0; i < points.Count; i++)
                {
                    var point = points[i];
                    switch (point)
                    {
                        case TimingControlPoint:
                            AddInternal(new ControlPointVisualisation(point)
                            {
                                // importantly, override the x position being set since we do that above.
                                X = 0,
                                Y = -0.4f,
                            });
                            break;

                        case EffectControlPoint:
                            if (showScrollSpeed != true)
                                continue;

                            AddInternal(new ControlPointVisualisation(point)
                            {
                                // importantly, override the x position being set since we do that above.
                                X = 0,
                            });
                            break;
                    }
                }
            }, true);
        }

        /// <summary>
        /// For display purposes, check whether the proposed group is made redundant by this visualisation group.
        /// </summary>
        public bool IsVisuallyRedundant(ControlPointGroup other)
        {
            var otherPoints = other.ControlPoints;
            for (int i = 0; i < otherPoints.Count; i++)
            {
                var c = otherPoints[i];
                bool found = false;

                var children = InternalChildren;
                for (int j = 0; j < children.Count; j++)
                {
                    if (children[j] is IControlPointVisualisation viz && viz.IsVisuallyRedundant(c))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return false;
            }

            return true;
        }
    }
}
