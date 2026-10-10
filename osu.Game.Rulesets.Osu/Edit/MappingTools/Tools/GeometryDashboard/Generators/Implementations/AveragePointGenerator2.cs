// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class AveragePointGenerator2 : RelevantObjectsGenerator
    {
        public override string Name => "Average of Two Points";
        public override string Tooltip => "Takes a pair of virtual points and calculates the midpoint average.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public AveragePointGenerator2()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child))
                return null;

            var avg = (point1.Child + point2.Child) / 2;
            return GeometryMathExtensions.IsFinite(avg) ? new(avg) : null;
        }
    }
}
