// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class AveragePointGenerator3 : RelevantObjectsGenerator
    {
        public override string Name => "Average of Three Points";
        public override string Tooltip => "Takes three virtual points and calculates the centroid average of the points.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public AveragePointGenerator3()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.8, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2, RelevantPoint point3)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child, point3.Child))
                return null;

            var avg = (point1.Child + point2.Child + point3.Child) / 3;
            return GeometryMathExtensions.IsFinite(avg) ? new(avg) : null;
        }
    }
}
