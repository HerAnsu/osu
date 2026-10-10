// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;
using Matrix2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Matrix2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class TangentCircleGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Tangent Circles on Circle";
        public override string Tooltip => "Takes a virtual circle and two points and generates virtual circles tangent to the circle passing through both points.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public TangentCircleGenerator()
        {
            ConfigureSettings(isSequential: true, generatesInheritable: false, minRelevancy: 0.8, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle[] GetRelevantObjects(RelevantCircle circle, RelevantPoint point1, RelevantPoint point2)
        {
            var p1 = point1.Child;
            var p2 = point2.Child;
            var c = circle.Child.Centre;
            double r = circle.Child.Radius;

            if (!GeometryMathExtensions.IsFinite(p1, p2, c) || !double.IsFinite(r) || r <= 0)
                return [];

            if (Precision.AlmostEquals(Vector2.DistanceSquared(p1, p2), 0))
                return [];

            double d1 = Vector2.Distance(c, p1);
            double d2 = Vector2.Distance(c, p2);

            if (d1 < 1e-3 || d2 < 1e-3)
                return [];

            if (d1 > d2)
            {
                (p1, p2) = (p2, p1);
                (d1, d2) = (d2, d1);
            }

            if (r > d1 && d2 > r)
                return [];

            if (Precision.AlmostEquals(r, d1, 0.5) || Precision.AlmostEquals(r, d2, 0.5))
            {
                if (Precision.AlmostEquals(r, d2, 0.5))
                    (p1, p2) = (p2, p1);

                var bisector = new Line2((p1 + p2) / 2, (p2 - p1).PerpendicularLeft());
                var connectingLine = Line2.FromPoints(c, p1);
                if (Line2.Intersection(bisector, connectingLine, out var centre) && GeometryMathExtensions.IsFinite(centre))
                    return [new(new(centre, p1))];

                return [];
            }

            var diff = p1 - c;
            if (diff.LengthSquared < 1e-4)
                return [];

            var middle = (c + p1) / 2;
            var xAxis = diff.Normalized();
            var yAxis = xAxis.PerpendicularLeft();
            Matrix2 transform = new(xAxis, yAxis);

            var p1t = Matrix2.Mult(transform, p1 - middle);
            var p2t = Matrix2.Mult(transform, p2 - middle);
            var bisDir = (p2t - p1t).PerpendicularLeft();
            if (bisDir.LengthSquared < 1e-6f)
                return [];
            Line2 bisector2 = new((p1t + p2t) / 2, bisDir.Normalized());

            double d3 = d1 / 2;
            double a = r / 2;
            double bSq = System.Math.Abs(a * a - d3 * d3);
            if (bSq < 1e-6)
                return [];

            double b = System.Math.Sqrt(bSq);

            if (!conicIntersection(bisector2, a, b, isHyperbola: r <= d1, out var c1, out var c2))
                return [];

            transform.Transpose();
            c1 = Matrix2.Mult(transform, c1) + middle;
            c2 = Matrix2.Mult(transform, c2) + middle;

            List<RelevantCircle> results = new(2);
            void tryAddCircle(Vector2 centre)
            {
                if (GeometryMathExtensions.IsFinite(centre))
                {
                    double dist = Vector2.Distance(centre, p1);
                    if (double.IsFinite(dist) && dist is > 0 and <= 10000)
                        results.Add(new(new(centre, dist)));
                }
            }

            tryAddCircle(c1);
            tryAddCircle(c2);
            return [..results];
        }

        private static bool conicIntersection(Line2 line, double a, double b, bool isHyperbola, out Vector2 p1, out Vector2 p2)
        {
            double x1 = line.PositionVector.X;
            double y1 = line.PositionVector.Y;
            double dx = line.DirectionVector.X;
            double dy = line.DirectionVector.Y;
            double sign = isHyperbola ? -1.0 : 1.0;

            double c1 = b * b * dx * dx + sign * a * a * dy * dy;
            double c2 = 2 * (b * b * x1 * dx + sign * a * a * y1 * dy);
            double c3 = b * b * x1 * x1 + sign * a * a * y1 * y1 - a * a * b * b;

            if (!GeometryMathExtensions.SolveQuadratic(c1, c2, c3, out var t1, out var t2))
            {
                p1 = p2 = new Vector2(float.NaN);
                return false;
            }

            p1 = line.PositionVector + (float)t1 * line.DirectionVector;
            p2 = line.PositionVector + (float)t2 * line.DirectionVector;

            if (!double.IsFinite(t2) || System.Math.Abs(t2) > 3000) p2 = new Vector2(float.NaN);
            if (!double.IsFinite(t1) || System.Math.Abs(t1) > 3000) { p1 = p2; p2 = new Vector2(float.NaN); }

            return true;
        }
    }
}
