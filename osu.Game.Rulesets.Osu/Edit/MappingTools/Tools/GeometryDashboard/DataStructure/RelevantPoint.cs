// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantPoint : RelevantDrawable
    {
        public override string PreferencesName => "Virtual Point";

        public Vector2 Child { get; set; }

        private Vector2? originalPosition;

        public RelevantPoint()
        {
        }

        public RelevantPoint(Vector2 vec)
        {
            Child = vec;
            originalPosition = vec;
        }

        public override double DistanceTo(Vector2 point) => Vector2.Distance(Child, point);

        public override Vector2 NearestPoint(Vector2 point) => Child;

        public override bool Intersection(IRelevantObject other, out Vector2[] intersections)
        {
            bool match = other switch
            {
                RelevantPoint point => Precision.AlmostEquals(point.Child.X, Child.X) && Precision.AlmostEquals(point.Child.Y, Child.Y),
                RelevantLine line => Precision.AlmostEquals(Line2.Distance(line.Child, Child), 0),
                RelevantCircle circle => Precision.AlmostEquals(Vector2.Distance(circle.Child.Centre, Child), circle.Child.Radius),
                _ => false
            };

            intersections = match ? [Child] : [];
            return match;
        }

        public Vector2? OriginalPosition => originalPosition;

        public override double DistanceTo(IRelevantObject relevantObject)
        {
            if (relevantObject is not RelevantPoint relevantPoint)
                return double.PositiveInfinity;

            double d1 = Vector2.Distance(Child, relevantPoint.Child);
            if (originalPosition.HasValue && relevantPoint.originalPosition.HasValue)
            {
                double d2 = Vector2.Distance(originalPosition.Value, relevantPoint.originalPosition.Value);
                return System.Math.Max(d1, d2);
            }

            return d1;
        }

        public override void Consume(IRelevantObject other)
        {
            if (IsLocked)
            {
                base.Consume(other);
                return;
            }

            originalPosition ??= Child;

            if (other is RelevantPoint otherPoint && (Relevancy > 0 || otherPoint.Relevancy > 0))
            {
                double totalRelevancy = Relevancy + otherPoint.Relevancy;
                if (totalRelevancy > 1e-6)
                {
                    float w1 = (float)(Relevancy / totalRelevancy);
                    float w2 = (float)(otherPoint.Relevancy / totalRelevancy);
                    var blended = Child * w1 + otherPoint.Child * w2;
                    if (GeometryMathExtensions.IsFinite(blended))
                        Child = blended;
                }
            }

            base.Consume(other);
        }

        public override string ToString() => $"Point({Child.X:F1}, {Child.Y:F1})";
    }
}
