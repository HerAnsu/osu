// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class CircumcircleGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Circumcircle of Three Points";
        public override string Tooltip => "Окружность, проходящая через три заданные точки (описанная окружность для дуг и одеял).";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public CircumcircleGenerator()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2, RelevantPoint point3)
        {
            if (Circle.FromPoints(point1.Child, point2.Child, point3.Child, out var circle) && circle.Radius is >= 10 and <= 4000)
                return new(circle);

            return null;
        }
    }
}
