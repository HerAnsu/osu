// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantLine : RelevantDrawable
    {
        public override string PreferencesName => "Virtual Line";

        public Line2 Child { get; set; }

        public RelevantLine()
        {
        }

        public RelevantLine(Line2 line)
        {
            Child = line;
        }

        public override double DistanceTo(Vector2 point) => Line2.Distance(Child, point);

        public override Vector2 NearestPoint(Vector2 point) => Line2.NearestPoint(Child, point);

        public override bool Intersection(IRelevantObject other, out Vector2[] intersections)
        {
            switch (other)
            {
                case RelevantPoint point:
                {
                    bool match = Precision.AlmostEquals(Line2.Distance(Child, point.Child), 0);
                    intersections = match ? [point.Child] : [];
                    return match;
                }

                case RelevantLine line:
                {
                    bool isIntersecting = Line2.Intersection(Child, line.Child, out var intersection);
                    intersections = isIntersecting ? [intersection] : [];
                    return isIntersecting;
                }

                case RelevantCircle circle:
                    return Circle.Intersection(circle.Child, Child, out intersections);

                default:
                    intersections = [];
                    return false;
            }
        }

        public override double DistanceTo(IRelevantObject relevantObject)
        {
            if (relevantObject is not RelevantLine relevantLine)
                return double.PositiveInfinity;

            double len1 = Child.DirectionVector.Length;
            double len2 = relevantLine.Child.DirectionVector.Length;
            if (Precision.AlmostEquals(len1, 0) || Precision.AlmostEquals(len2, 0))
                return double.PositiveInfinity;

            double cosAlpha = Vector2.Dot(Child.DirectionVector, relevantLine.Child.DirectionVector) / (len1 * len2);
            double cosAlphaSq = cosAlpha * cosAlpha;

            double angleDiff = cosAlphaSq > Precision.DOUBLE_EPSILON
                ? System.Math.Sqrt(System.Math.Max(0, 10000.0 / cosAlphaSq - 10000.0))
                : 1000.0;

            return Line2.Distance(Child, relevantLine.Child.PositionVector) + angleDiff;
        }

        public override string ToString() => $"Line({Child.PositionVector}, {Child.DirectionVector})";
    }
}
