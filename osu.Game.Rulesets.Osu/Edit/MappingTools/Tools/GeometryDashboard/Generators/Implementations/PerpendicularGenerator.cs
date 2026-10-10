// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class PerpendicularGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Perpendicular Lines";
        public override string Tooltip => "Takes a line and point and generates a virtual line across the point that is perpendicular to the line.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public PerpendicularGenerator()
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

            return new(new(point.Child, line.Child.DirectionVector.PerpendicularLeft()));
        }
    }
}
