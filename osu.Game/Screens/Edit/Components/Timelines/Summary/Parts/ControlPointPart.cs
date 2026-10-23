// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    /// <summary>
    /// The part of the timeline that displays the control points.
    /// </summary>
    public partial class ControlPointPart : TimelinePart<GroupVisualisation>
    {
        private readonly IBindableList<ControlPointGroup> controlPointGroups = new BindableList<ControlPointGroup>();

        private bool? showScrollSpeed;

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            base.LoadBeatmap(beatmap);

            showScrollSpeed = beatmap.BeatmapInfo.Ruleset.CreateInstance().EditorShowScrollSpeed;

            controlPointGroups.UnbindAll();
            controlPointGroups.BindTo(beatmap.ControlPointInfo.Groups);
            controlPointGroups.BindCollectionChanged((_, args) =>
            {
                switch (args.Action)
                {
                    case NotifyCollectionChangedAction.Reset:
                        Clear();
                        break;

                    case NotifyCollectionChangedAction.Add:
                        Debug.Assert(args.NewItems != null);

                        for (int idx = 0; idx < args.NewItems.Count; idx++)
                        {
                            if (args.NewItems[idx] is not ControlPointGroup group)
                                continue;

                            // as an optimisation, don't add a visualisation if there are already groups with the same types in close proximity.
                            // for newly added control points (ie. lazer editor first where group is added empty) we always skip for simplicity.
                            // that is fine, because cases where this is causing a performance issue are mostly where external tools were used to create an insane number of points.
                            bool redundant = false;
                            var children = Children;
                            for (int i = children.Count - 1; i >= 0; i--)
                            {
                                var g = children[i];
                                double diff = Math.Abs(g.Group.Time - group.Time);
                                if (diff < 500 && g.IsVisuallyRedundant(group))
                                {
                                    redundant = true;
                                    break;
                                }

                                if (group.Time - g.Group.Time >= 500)
                                    break;
                            }

                            if (redundant)
                                continue;

                            Add(new GroupVisualisation(group, showScrollSpeed));
                        }

                        break;

                    case NotifyCollectionChangedAction.Remove:
                        Debug.Assert(args.OldItems != null);

                        for (int idx = 0; idx < args.OldItems.Count; idx++)
                        {
                            if (args.OldItems[idx] is not ControlPointGroup group)
                                continue;

                            GroupVisualisation? matching = null;
                            var removeChildren = Children;
                            for (int i = 0; i < removeChildren.Count; i++)
                            {
                                if (ReferenceEquals(removeChildren[i].Group, group))
                                {
                                    matching = removeChildren[i];
                                    break;
                                }
                            }

                            if (matching != null)
                                matching.Expire();
                            else
                            {
                                // due to the add optimisation above, if a point is deleted which wasn't being displayed we need to recreate all points
                                // to guarantee an accurate representation.
                                //
                                // note that the case where control point (type) is added or removed from a non-displayed group is not handled correctly.
                                // this is an edge case which shouldn't affect the user too badly. we may flatten control point groups in the future
                                // which would allow this to be handled better.
                                Clear();
                                for (int i = 0; i < controlPointGroups.Count; i++)
                                    Add(new GroupVisualisation(controlPointGroups[i], showScrollSpeed));
                            }
                        }

                        break;
                }
            }, true);
        }

        private void addGroup(ControlPointGroup group)
        {
            // as an optimisation, don't add a visualisation if there are already groups with the same types in close proximity.
            // for newly added control points (ie. lazer editor first where group is added empty) we always skip for simplicity.
            // that is fine, because cases where this is causing a performance issue are mostly where external tools were used to create an insane number of points.
            var children = Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var g = children[i];
                double diff = Math.Abs(g.Group.Time - group.Time);
                if (diff < 500 && g.IsVisuallyRedundant(group))
                    return;

                if (group.Time - g.Group.Time >= 500)
                    break;
            }

            Add(new GroupVisualisation(group, showScrollSpeed));
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            controlPointGroups.UnbindAll();
        }
    }
}
