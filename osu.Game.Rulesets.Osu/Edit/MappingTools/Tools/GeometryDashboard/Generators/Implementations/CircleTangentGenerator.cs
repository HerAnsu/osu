// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class CircleTangentGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Tangent Lines on Circle";
        public override string Tooltip => "Takes a virtual circle and point and generates virtual lines tangent to the circle passing through the point.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public CircleTangentGenerator()
        {
            ConfigureSettings(generatesInheritable: false, minRelevancy: 0.8, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine[] GetRelevantObjects(RelevantPoint point, RelevantCircle circle)
        {
            if (!GeometryMathExtensions.IsFinite(point.Child, circle.Child.Centre) ||
                !double.IsFinite(circle.Child.Radius) || circle.Child.Radius < 0.5)
            {
                return [];
            }

            var c = circle.Child.Centre;
            double dSq = Vector2.DistanceSquared(point.Child, c);
            double r = circle.Child.Radius;
            double rSq = r * r;

            if (dSq < rSq - 1e-4)
                return [];

            if (dSq <= rSq + 1e-4)
            {
                var dir = (point.Child - c).PerpendicularLeft();
                if (dir.LengthSquared < 1e-6f || !GeometryMathExtensions.IsFinite(dir))
                    return [];

                return [new(new(point.Child, dir))];
            }

            double diff = dSq - rSq;
            double sqrtDiff = System.Math.Sqrt(diff);
            var vBase = point.Child - c;
            var vPerp = vBase.PerpendicularLeft();

            // Tangent direction vectors: -sqrt(d^2 - r^2) * (P - C) +/- r * (P - C)^perp
            var dir1 = -(float)sqrtDiff * vBase + (float)r * vPerp;
            var dir2 = -(float)sqrtDiff * vBase - (float)r * vPerp;

            List<RelevantLine> list = new(2);
            if (dir1.LengthSquared > 1e-6f && GeometryMathExtensions.IsFinite(dir1))
                list.Add(new(new(point.Child, dir1)));
            if (dir2.LengthSquared > 1e-6f && GeometryMathExtensions.IsFinite(dir2))
                list.Add(new(new(point.Child, dir2)));

            return [.. list];
        }
    }
}
