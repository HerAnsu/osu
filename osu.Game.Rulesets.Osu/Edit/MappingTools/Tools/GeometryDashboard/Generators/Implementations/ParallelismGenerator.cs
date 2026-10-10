// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class ParallelismGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Parallel Lines";
        public override string Tooltip => "Takes a line and point and generates a virtual line across the point that is parallel to the line.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public ParallelismGenerator()
        {
            ConfigureSettings(isDeep: true, generatesInheritable: false, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine? GetRelevantObjects(RelevantLine line, RelevantPoint point)
        {
            if (!GeometryMathExtensions.IsFinite(point.Child, line.Child.DirectionVector) ||
                line.Child.DirectionVector.LengthSquared < 1e-6f)
            {
                return null;
            }

            if (line.Child.DistanceTo(point.Child) < 1.0)
                return null;

            return new(new(point.Child, line.Child.DirectionVector));
        }
    }
}
