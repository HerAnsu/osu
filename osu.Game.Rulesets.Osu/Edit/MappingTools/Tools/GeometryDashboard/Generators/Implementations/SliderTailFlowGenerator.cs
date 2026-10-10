// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SliderTailFlowGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Slider Exit Flow Line";
        public override string Tooltip => "Касательная направляющая линия выхода из хвоста слайдера для идеального потока.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;

        public SliderTailFlowGenerator()
        {
            ConfigureSettings(isActive: false, relevancyRatio: 1.0, generatesInheritable: false);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine? GetRelevantObjects(RelevantHitObject ho)
        {
            var dir = ho.HitObject.GetExitFlowDirection();
            if (!dir.HasValue)
                return null;

            return new(new(ho.HitObject.GetEndPosition(), dir.Value));
        }
    }
}
