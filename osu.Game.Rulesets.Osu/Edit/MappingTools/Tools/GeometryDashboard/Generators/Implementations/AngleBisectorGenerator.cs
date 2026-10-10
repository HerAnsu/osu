// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class AngleBisectorGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Bisectors of Angles";
        public override string Tooltip => "Takes a pair of virtual lines and generates the bisectors of the angle between them at their intersection.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public AngleBisectorGenerator()
        {
            ConfigureSettings(generatesInheritable: false, minRelevancy: 0.8, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine[] GetRelevantObjects(RelevantLine line1, RelevantLine line2)
        {
            if (!Line2.Intersection(line1.Child, line2.Child, out var intersection) || !GeometryMathExtensions.IsFinite(intersection))
                return [];

            if (!GeometryMathExtensions.IsFinite(line1.Child.DirectionVector, line2.Child.DirectionVector) ||
                line1.Child.DirectionVector.LengthSquared < 1e-6 || line2.Child.DirectionVector.LengthSquared < 1e-6)
            {
                return [];
            }

            var dir1Norm = line1.Child.DirectionVector.Normalized();
            var dir2Norm = line2.Child.DirectionVector.Normalized();

            List<RelevantLine> list = new(2);
            var bis1 = dir1Norm + dir2Norm;
            if (bis1.LengthSquared > 1e-4 && GeometryMathExtensions.IsFinite(bis1))
                list.Add(new(new(intersection, bis1)));

            var bis2 = dir1Norm - dir2Norm;
            if (bis2.LengthSquared > 1e-4 && GeometryMathExtensions.IsFinite(bis2))
                list.Add(new(new(intersection, bis2)));

            return [..list];
        }
    }
}
