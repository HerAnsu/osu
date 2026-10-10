// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class LineGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Lines by Two Points";
        public override string Tooltip => "Takes a pair of virtual points and generates a virtual line that connects the two.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public LineGenerator()
        {
            ConfigureSettings(isActive: true, isSequential: true, isDeep: true, relevancyRatio: 0.4, needSelected: true, minRelevancy: 0.5);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.AreDistinctAndFinite(point1.Child, point2.Child))
                return null;

            return new(Line2.FromPoints(point1.Child, point2.Child));
        }
    }
}
