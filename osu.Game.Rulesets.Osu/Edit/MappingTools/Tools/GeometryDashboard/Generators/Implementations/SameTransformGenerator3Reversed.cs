// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SameTransformGenerator3Reversed : SameTransformGenerator
    {
        public override string Name => "Successor of 3 Points Reversed";
        public override string Tooltip => "Takes 3 virtual points and calculates the next point using the same velocity change and opposite angle.";

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2, RelevantPoint point3)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child, point3.Child))
                return null;

            var a = point2.Child - point1.Child;
            var b = point3.Child - point2.Child;

            if (!GeometryMathExtensions.IsNonZeroAndFinite(a) || !GeometryMathExtensions.IsNonZeroAndFinite(b))
                return null;

            var diff = GeometryMathExtensions.ComplexQuotient(b, a);
            diff = new(diff.X, -diff.Y);
            Vector2 nextDelta = GeometryMathExtensions.ComplexProduct(b, diff);
            if (!GeometryMathExtensions.IsNonZeroAndFinite(nextDelta, 1e-4f))
                return null;

            var nextPos = point3.Child + nextDelta;
            return GeometryMathExtensions.IsFinite(nextPos) ? new(nextPos) : null;
        }
    }
}
