// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class PointBisectorGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Bisector of Two Points";
        public override string Tooltip => "Takes a pair of virtual points and generates the perpendicular bisector line of those points.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public PointBisectorGenerator()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.AreDistinctAndFinite(point1.Child, point2.Child))
                return null;

            var mid = (point1.Child + point2.Child) / 2;
            var dir = (point2.Child - point1.Child).PerpendicularLeft();
            return new(new(mid, dir));
        }
    }
}
