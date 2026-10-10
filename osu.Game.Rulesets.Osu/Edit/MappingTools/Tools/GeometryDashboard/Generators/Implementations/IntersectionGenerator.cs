// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class IntersectionGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Intersection Points";
        public override string Tooltip => "Takes a pair of virtual lines or circles and generates a virtual point on each of their intersections.";
        public override GeneratorType GeneratorType => GeneratorType.Advanced;

        public IntersectionGenerator()
        {
            ConfigureSettings(isActive: true, isDeep: true, generatesInheritable: true, relevancyRatio: 0.4, minRelevancy: 0.2);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetLineLineIntersection(RelevantLine line1, RelevantLine line2) =>
            Line2.Intersection(line1.Child, line2.Child, out var intersection) && GeometryMathExtensions.IsFinite(intersection)
                ? new(intersection)
                : null;

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint[] GetLineCircleIntersection(RelevantLine line, RelevantCircle circle) =>
            Circle.Intersection(circle.Child, line.Child, out var intersections)
                ? toRelevantPoints(intersections)
                : [];

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint[] GetCircleCircleIntersection(RelevantCircle circle1, RelevantCircle circle2) =>
            Circle.Intersection(circle1.Child, circle2.Child, out var intersections)
                ? toRelevantPoints(intersections)
                : [];

        private static RelevantPoint[] toRelevantPoints(Vector2[] points)
        {
            List<RelevantPoint> list = new(points.Length);
            foreach (var p in points)
            {
                if (GeometryMathExtensions.IsFinite(p))
                    list.Add(new(p));
            }
            return [.. list];
        }
    }
}
