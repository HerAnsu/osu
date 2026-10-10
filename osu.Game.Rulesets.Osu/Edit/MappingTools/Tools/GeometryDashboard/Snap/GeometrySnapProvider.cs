// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Snap;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Snap
{
    public class GeometrySnapProvider : ISnapProvider
    {
        private const double relevancy_bias = 4.0;
        private const double points_bias = 3.0;

        public BindableBool SnappingEnabled { get; } = new BindableBool(true);
        public BindableDouble SnapDistance { get; } = new BindableDouble(18.0) { MinValue = 4.0, MaxValue = 60.0 };

        private readonly LayerCollection layerCollection;

        public GeometrySnapProvider(LayerCollection layerCollection)
        {
            this.layerCollection = layerCollection;
        }

        public IRelevantDrawable? GetNearestDrawable(Vector2 playfieldCoord, double range = double.PositiveInfinity, double? currentTime = null, double maxLifespanMs = double.PositiveInfinity, Func<IRelevantDrawable, bool>? filter = null)
        {
            if (layerCollection is null || !GeometryMathExtensions.IsFinite(playfieldCoord))
                return null;

            IRelevantDrawable? nearest = null;
            double smallestDistance = double.PositiveInfinity;
            bool checkLifespan = currentTime.HasValue && double.IsFinite(maxLifespanMs) && maxLifespanMs > 0;
            double curTimeVal = currentTime.GetValueOrDefault();

            var layers = layerCollection.ObjectLayers;
            for (int l = 0; l < layers.Count; l++)
            {
                var layer = layers[l];
                foreach (var list in layer.Objects.Values)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var o = list[i];
                        if (o.Disposed) continue;
                        if (l == 0 && !o.IsLocked) continue;
                        if (o is not IRelevantDrawable drawable) continue;

                        if (filter is not null && !filter(drawable))
                            continue;

                        if (checkLifespan && o is RelevantObject ro)
                        {
                            if (!ro.IsLocked && !ro.IsSelected && System.Math.Abs(curTimeVal - ro.Time) > maxLifespanMs)
                                continue;
                        }

                        // Early pruning: the maximum total bonus is relevancy_bias + points_bias (7.0).
                        // If raw geometric distance cannot beat smallestDistance even with maximal bias, skip it.
                        double maxPossibleDist = double.IsPositiveInfinity(smallestDistance)
                            ? range
                            : System.Math.Min(range, smallestDistance + (relevancy_bias + points_bias));

                        if (drawable is RelevantPoint pt)
                        {
                            if (System.Math.Abs(pt.Child.X - playfieldCoord.X) > maxPossibleDist ||
                                System.Math.Abs(pt.Child.Y - playfieldCoord.Y) > maxPossibleDist)
                            {
                                continue;
                            }
                        }

                        double dist = drawable.DistanceTo(playfieldCoord);
                        if (!double.IsFinite(dist) || dist > range || dist > maxPossibleDist) continue;

                        dist -= relevancy_bias * System.Math.Clamp(drawable.Relevancy, 0, 1);

                        if (drawable is RelevantPoint)
                            dist -= points_bias;

                        if (dist < smallestDistance)
                        {
                            smallestDistance = dist;
                            nearest = drawable;
                        }
                    }
                }
            }

            return nearest;
        }

        public bool TrySnap(Vector2 gamefieldCoord, out Vector2 snappedCoord, out IRelevantDrawable? snappedDrawable, double? currentTime = null, double maxLifespanMs = double.PositiveInfinity, Func<IRelevantDrawable, bool>? filter = null)
        {
            snappedCoord = gamefieldCoord;
            snappedDrawable = null;

            if (!SnappingEnabled.Value || !GeometryMathExtensions.IsFinite(gamefieldCoord))
                return false;

            var nearest = GetNearestDrawable(gamefieldCoord, SnapDistance.Value, currentTime, maxLifespanMs, filter);
            if (nearest is null)
                return false;

            var snapped = nearest.NearestPoint(gamefieldCoord);
            if (!GeometryMathExtensions.IsFinite(snapped))
                return false;

            snappedCoord = snapped;
            snappedDrawable = nearest;
            return true;
        }

        public bool TrySnap(Vector2 gamefieldCoord, out Vector2 snappedCoord) =>
            TrySnap(gamefieldCoord, out snappedCoord, out _);
    }
}
