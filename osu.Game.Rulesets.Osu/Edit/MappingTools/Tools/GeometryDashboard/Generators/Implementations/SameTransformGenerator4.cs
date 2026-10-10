// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SameTransformGenerator4 : SameTransformGenerator
    {
        public override string Name => "Successor of 4 Points";
        public override string Tooltip => "Takes 4 virtual points and calculates the next point continuing the higher-order rate of change.";

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2, RelevantPoint point3, RelevantPoint point4)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child, point3.Child, point4.Child))
                return null;

            var a = point2.Child - point1.Child;
            var b = point3.Child - point2.Child;
            var c = point4.Child - point3.Child;

            if (!GeometryMathExtensions.IsNonZeroAndFinite(a) ||
                !GeometryMathExtensions.IsNonZeroAndFinite(b) ||
                !GeometryMathExtensions.IsNonZeroAndFinite(c))
            {
                return null;
            }

            var d1 = GeometryMathExtensions.ComplexQuotient(b, a);
            var d2 = GeometryMathExtensions.ComplexQuotient(c, b);

            if (!GeometryMathExtensions.IsNonZeroAndFinite(d1, 1e-4f) ||
                !GeometryMathExtensions.IsNonZeroAndFinite(d2, 1e-4f))
            {
                return null;
            }

            var dd = GeometryMathExtensions.ComplexQuotient(d2, d1);
            Vector2 nextDelta = GeometryMathExtensions.ComplexProduct(c, GeometryMathExtensions.ComplexProduct(d2, dd));
            if (!GeometryMathExtensions.IsNonZeroAndFinite(nextDelta, 1e-4f))
                return null;

            var nextPos = point4.Child + nextDelta;
            return GeometryMathExtensions.IsFinite(nextPos) ? new(nextPos) : null;
        }
    }
}
