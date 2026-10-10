// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class AnchorPointGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Slider Anchors";
        public override string Tooltip => "Generates virtual points on all anchor control points of sliders.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        public AnchorPointGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 0.8, generatesInheritable: true);
        }

        [RelevantObjectsGeneratorMethod]
        public IEnumerable<RelevantPoint>? GetRelevantObjects(RelevantHitObject ho)
        {
            if (!ho.IsSlider) return null;

            var controlPoints = ho.ControlPoints;
            int count = controlPoints.Count;
            if (count < 2) return null;

            var list = new List<RelevantPoint>(count);
            double duration = ho.EndTime - ho.Time;

            for (int i = 0; i < count; i++)
            {
                var pt = controlPoints[i];
                if (!GeometryMathExtensions.IsFinite(pt)) continue;

                double t = (double)i / (count - 1);
                list.Add(new(pt)
                {
                    CustomTime = t * duration + ho.Time
                });
            }

            return list.Count > 0 ? list : null;
        }
    }
}
