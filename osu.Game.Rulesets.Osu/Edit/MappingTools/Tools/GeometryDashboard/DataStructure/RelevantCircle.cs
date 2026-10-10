// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantCircle : RelevantDrawable
    {
        public override string PreferencesName => "Virtual Circle";

        public Circle Child { get; set; }

        public RelevantCircle()
        {
        }

        public RelevantCircle(Circle circle)
        {
            Child = circle;
        }

        public override double DistanceTo(Vector2 point) => Child.Distance(point);

        public override Vector2 NearestPoint(Vector2 point) => Child.NearestPoint(point);

        public override bool Intersection(IRelevantObject other, out Vector2[] intersections)
        {
            switch (other)
            {
                case RelevantPoint point:
                {
                    bool match = Precision.AlmostEquals(Vector2.Distance(Child.Centre, point.Child), Child.Radius);
                    intersections = match ? [point.Child] : [];
                    return match;
                }

                case RelevantLine line:
                    return Circle.Intersection(Child, line.Child, out intersections);

                case RelevantCircle circle:
                    return Circle.Intersection(Child, circle.Child, out intersections);

                default:
                    intersections = [];
                    return false;
            }
        }

        public override double DistanceTo(IRelevantObject relevantObject) =>
            relevantObject is RelevantCircle relevantCircle
                ? Vector2.Distance(Child.Centre, relevantCircle.Child.Centre) + System.Math.Abs(Child.Radius - relevantCircle.Child.Radius)
                : double.PositiveInfinity;

        public override void Consume(IRelevantObject other)
        {
            if (IsLocked)
            {
                base.Consume(other);
                return;
            }

            if (other is RelevantCircle otherCircle && (Relevancy > 0 || otherCircle.Relevancy > 0))
            {
                double totalRelevancy = Relevancy + otherCircle.Relevancy;
                if (totalRelevancy > 1e-6)
                {
                    float w1 = (float)(Relevancy / totalRelevancy);
                    float w2 = (float)(otherCircle.Relevancy / totalRelevancy);
                    var blendedCentre = Child.Centre * w1 + otherCircle.Child.Centre * w2;
                    double blendedRadius = Child.Radius * w1 + otherCircle.Child.Radius * w2;
                    if (GeometryMathExtensions.IsFinite(blendedCentre) && double.IsFinite(blendedRadius) && blendedRadius >= 0.5)
                        Child = new(blendedCentre, blendedRadius);
                }
            }

            base.Consume(other);
        }

        public override string ToString() => $"Circle({Child.Centre}, R={Child.Radius:F1})";
    }
}
