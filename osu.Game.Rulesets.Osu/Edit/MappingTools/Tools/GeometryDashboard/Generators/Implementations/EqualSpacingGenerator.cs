// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class EqualSpacingGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Circles by Two Points";
        public override string Tooltip => "Takes a pair of virtual points and generates a pair of virtual circles with radius equal to the spacing between them.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public EqualSpacingGenerator()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle[] GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.IsFinite(point1.Child, point2.Child))
                return [];

            float radius = Vector2.Distance(point1.Child, point2.Child);
            if (!float.IsFinite(radius) || radius < 1)
                return [];

            return
            [
                new(new(point1.Child, radius)),
                new(new(point2.Child, radius))
            ];
        }
    }
}
