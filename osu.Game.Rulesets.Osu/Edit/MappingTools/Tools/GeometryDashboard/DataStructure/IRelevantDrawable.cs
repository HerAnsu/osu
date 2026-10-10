// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public interface IRelevantDrawable : IRelevantObject
    {
        string PreferencesName { get; }
        double DistanceTo(Vector2 point);
        Vector2 NearestPoint(Vector2 point);
        bool Intersection(IRelevantObject other, out Vector2[] intersections);
    }
}
