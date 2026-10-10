// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;
using Matrix2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Matrix2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class ScaleRotateGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Scale & Rotate around a Point";
        public override string Tooltip => "Spins and scales virtual objects around a fixed point by a specified angle and scalar.";
        public override GeneratorType GeneratorType => GeneratorType.Advanced;

        private ScaleRotateGeneratorSettings MySettings => (ScaleRotateGeneratorSettings)Settings;

        public ScaleRotateGenerator()
            : base(new ScaleRotateGeneratorSettings())
        {
            ConfigureSettings(isActive: false, isDeep: true, relevancyRatio: 0.8, generatesInheritable: false);
            MySettings.Angle.Value = 180;
            MySettings.Scalar.Value = 1.0;
            MySettings.OriginInputPredicate.Predicates.Add(new() { NeedSelected = true, NeedLocked = true, NeedGeneratedNotByThis = true });
            Settings.SyncFromPredicates();
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint[] GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child))
                return [];

            double rad = MySettings.Angle.Value * System.Math.PI / 180.0;
            var rot = Matrix2.CreateRotation(rad);
            float scale = (float)MySettings.Scalar.Value;
            if (!float.IsFinite(scale)) return [];

            List<RelevantPoint> points = new(2);

            void tryAddPoint(RelevantPoint origin, RelevantPoint other)
            {
                if (MySettings.OriginInputPredicate.Check(origin, this) && MySettings.OtherInputPredicate.Check(other, this))
                {
                    var res = Matrix2.Mult(rot, other.Child - origin.Child) * scale + origin.Child;
                    if (GeometryMathExtensions.IsFinite(res))
                        points.Add(new(res));
                }
            }

            tryAddPoint(point1, point2);
            tryAddPoint(point2, point1);

            return [..points];
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine? GetRelevantObjects(RelevantPoint origin, RelevantLine line)
        {
            if (!MySettings.OriginInputPredicate.Check(origin, this) || !MySettings.OtherInputPredicate.Check(line, this))
                return null;

            if (!GeometryMathExtensions.IsFinite(origin.Child, line.Child.PositionVector, line.Child.DirectionVector) ||
                line.Child.DirectionVector.LengthSquared < 1e-6f)
            {
                return null;
            }

            double rad = MySettings.Angle.Value * System.Math.PI / 180.0;
            var rot = Matrix2.CreateRotation(rad);
            float scale = (float)MySettings.Scalar.Value;
            if (!float.IsFinite(scale) || System.Math.Abs(scale) < 1e-4f) return null;

            var p1 = Matrix2.Mult(rot, line.Child.PositionVector - origin.Child) * scale + origin.Child;
            var p2 = Matrix2.Mult(rot, line.Child.PositionVector + line.Child.DirectionVector - origin.Child) * scale + origin.Child;

            if (!GeometryMathExtensions.IsFinite(p1, p2) || Vector2.DistanceSquared(p1, p2) < 1e-6f)
                return null;

            return new(Line2.FromPoints(p1, p2));
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantPoint origin, RelevantCircle circle)
        {
            if (!MySettings.OriginInputPredicate.Check(origin, this) || !MySettings.OtherInputPredicate.Check(circle, this))
                return null;

            if (!GeometryMathExtensions.IsFinite(origin.Child, circle.Child.Centre) ||
                !double.IsFinite(circle.Child.Radius) || circle.Child.Radius <= 0)
            {
                return null;
            }

            double rad = MySettings.Angle.Value * System.Math.PI / 180.0;
            var rot = Matrix2.CreateRotation(rad);
            float scale = (float)MySettings.Scalar.Value;
            if (!float.IsFinite(scale) || scale <= 0) return null;

            var newCentre = Matrix2.Mult(rot, circle.Child.Centre - origin.Child) * scale + origin.Child;
            double newRadius = circle.Child.Radius * scale;

            if (!GeometryMathExtensions.IsFinite(newCentre) || !double.IsFinite(newRadius) || newRadius is <= 0 or > 50000)
                return null;

            return new(new(newCentre, newRadius));
        }
    }
}
