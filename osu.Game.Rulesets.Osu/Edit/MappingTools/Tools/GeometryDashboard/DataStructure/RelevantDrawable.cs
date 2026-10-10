// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public abstract class RelevantDrawable : RelevantObject, IRelevantDrawable
    {
        public abstract string PreferencesName { get; }
        public abstract double DistanceTo(Vector2 point);
        public abstract Vector2 NearestPoint(Vector2 point);
        public abstract bool Intersection(IRelevantObject other, out Vector2[] intersections);
    }
}
