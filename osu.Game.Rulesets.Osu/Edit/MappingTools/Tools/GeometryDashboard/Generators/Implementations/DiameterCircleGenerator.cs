// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class DiameterCircleGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Diameter Circle Between Two Points";
        public override string Tooltip => "Окружность, для которой отрезок между двумя точками является диаметром (прямой угол 90° по теореме Фалеса).";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public DiameterCircleGenerator()
        {
            ConfigureSettings(isSequential: true, isDeep: true, generatesInheritable: true, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            float dist = Vector2.Distance(point1.Child, point2.Child);
            if (!float.IsFinite(dist) || dist is < 15 or > 2000)
                return null;

            var centre = (point1.Child + point2.Child) / 2;
            if (!GeometryMathExtensions.IsFinite(centre))
                return null;

            return new(new(centre, dist / 2));
        }
    }
}
