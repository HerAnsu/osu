// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class PerfectCircleGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Circles on 3-Point Sliders";
        public override string Tooltip => "Takes a circular arc slider and generates a virtual circle completing the arc.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        public PerfectCircleGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 1.0, generatesInheritable: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantHitObject ho)
        {
            return ho.HitObject.TryGetPerfectCurveCircle(out Circle circle)
                ? new(circle) { CustomTime = ho.EndTime }
                : null;
        }
    }
}
