// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class StartPointGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Circles & Slider Heads";
        public override string Tooltip => "Generates virtual points on hit circles and slider heads.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;

        public StartPointGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 1.0);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantHitObject ho)
        {
            if (!GeometryMathExtensions.IsFinite(ho.Position))
                return null;

            return new(ho.Position);
        }
    }
}
