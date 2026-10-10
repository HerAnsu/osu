// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SliderEndGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Slider Ends";
        public override string Tooltip => "Generates virtual points on the actual ends of sliders.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        public SliderEndGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 0.8);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantHitObject ho)
        {
            if (!ho.IsSlider)
                return null;

            var tailPos = ho.HitObject.GetEndPosition();
            if (!GeometryMathExtensions.IsFinite(tailPos))
                return null;

            return new(tailPos) { CustomTime = ho.EndTime };
        }
    }
}
