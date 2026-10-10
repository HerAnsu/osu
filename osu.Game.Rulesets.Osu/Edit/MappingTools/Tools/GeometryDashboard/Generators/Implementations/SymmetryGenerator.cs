// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SymmetryGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Reflection across a Line";
        public override string Tooltip => "Mirrors virtual points, lines, or circles across a virtual line axis.";
        public override GeneratorType GeneratorType => GeneratorType.Advanced;

        private SymmetryGeneratorSettings mySettings => (SymmetryGeneratorSettings)Settings;

        public SymmetryGenerator()
            : base(new SymmetryGeneratorSettings())
        {
            ConfigureSettings(isActive: false, isDeep: true, relevancyRatio: 0.8, generatesInheritable: false);
            mySettings.AxisInputPredicate.Predicates.Add(new() { NeedSelected = true, NeedLocked = true, NeedGeneratedNotByThis = true });
            Settings.SyncFromPredicates();
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantLine axis, RelevantPoint point)
        {
            if (!mySettings.AxisInputPredicate.Check(axis, this) || !mySettings.OtherInputPredicate.Check(point, this))
                return null;

            if (!GeometryMathExtensions.IsFinite(point.Child, axis.Child.PositionVector, axis.Child.DirectionVector) ||
                axis.Child.DirectionVector.LengthSquared < 1e-6f)
            {
                return null;
            }

            var mirrored = point.Child.Mirror(axis.Child);
            return GeometryMathExtensions.IsFinite(mirrored) ? new(mirrored) : null;
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine[] GetRelevantObjects(RelevantLine line1, RelevantLine line2)
        {
            List<RelevantLine> results = new(2);

            void tryReflect(RelevantLine axis, RelevantLine target)
            {
                if (mySettings.AxisInputPredicate.Check(axis, this) && mySettings.OtherInputPredicate.Check(target, this))
                {
                    var reflected = reflectLine(axis, target);
                    if (reflected is not null)
                        results.Add(reflected);
                }
            }

            tryReflect(line1, line2);
            tryReflect(line2, line1);

            return [.. results];
        }

        private static RelevantLine? reflectLine(RelevantLine axis, RelevantLine target)
        {
            if (!GeometryMathExtensions.IsFinite(axis.Child.PositionVector, axis.Child.DirectionVector) ||
                axis.Child.DirectionVector.LengthSquared < 1e-6f ||
                !GeometryMathExtensions.IsFinite(target.Child.PositionVector, target.Child.DirectionVector) ||
                target.Child.DirectionVector.LengthSquared < 1e-6f)
            {
                return null;
            }

            var p1 = target.Child.PositionVector.Mirror(axis.Child);
            var p2 = (target.Child.PositionVector + target.Child.DirectionVector).Mirror(axis.Child);

            if (!GeometryMathExtensions.IsFinite(p1, p2) || Vector2.DistanceSquared(p1, p2) < 1e-6f)
                return null;

            return new(Line2.FromPoints(p1, p2));
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantLine axis, RelevantCircle circle)
        {
            if (!mySettings.AxisInputPredicate.Check(axis, this) || !mySettings.OtherInputPredicate.Check(circle, this))
                return null;

            if (!GeometryMathExtensions.IsFinite(axis.Child.PositionVector, axis.Child.DirectionVector, circle.Child.Centre) ||
                axis.Child.DirectionVector.LengthSquared < 1e-6f ||
                !double.IsFinite(circle.Child.Radius) || circle.Child.Radius is <= 0 or > 50000)
            {
                return null;
            }

            var mirroredCentre = circle.Child.Centre.Mirror(axis.Child);
            return GeometryMathExtensions.IsFinite(mirroredCentre)
                ? new(new(mirroredCentre, circle.Child.Radius))
                : null;
        }
    }
}
