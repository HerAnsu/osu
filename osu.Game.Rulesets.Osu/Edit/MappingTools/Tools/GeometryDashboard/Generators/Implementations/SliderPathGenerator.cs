// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SliderPathGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Slider Paths";
        public override string Tooltip => "Generates virtual points along the curve of sliders with configurable density.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        private SliderPathGeneratorSettings MySettings => (SliderPathGeneratorSettings)Settings;

        public SliderPathGenerator()
            : base(new SliderPathGeneratorSettings())
        {
            ConfigureSettings(isActive: false, relevancyRatio: 0.6, generatesInheritable: false);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint[]? GetRelevantObjects(RelevantHitObject ho)
        {
            if (ho.Slider is null) return null;

            var samples = ho.Slider.SamplePathWithTime(MySettings.PointDensity.Value, maxPoints: 200);
            if (samples.Count == 0) return null;

            var points = new RelevantPoint[samples.Count];
            for (int i = 0; i < samples.Count; i++)
                points[i] = new(samples[i].Position) { CustomTime = samples[i].Time };

            return points;
        }
    }
}
