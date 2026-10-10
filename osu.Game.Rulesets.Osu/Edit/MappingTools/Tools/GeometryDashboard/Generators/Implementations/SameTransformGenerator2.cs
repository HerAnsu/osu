// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SameTransformGenerator2 : SameTransformGenerator
    {
        public override string Name => "Successor of 2 Points";
        public override string Tooltip => "Takes 2 virtual points and calculates the next point continuing with the same displacement delta.";

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.AreDistinctAndFinite(point1.Child, point2.Child))
                return null;

            var a = point2.Child - point1.Child;
            var res = point2.Child + a;
            return GeometryMathExtensions.IsFinite(res) ? new(res) : null;
        }
    }
}
