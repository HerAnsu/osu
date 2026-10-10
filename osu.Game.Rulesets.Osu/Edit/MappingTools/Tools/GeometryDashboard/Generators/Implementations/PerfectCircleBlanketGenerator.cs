// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class PerfectCircleBlanketGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Blanket Centers";
        public override string Tooltip => "Takes a circular arc slider and generates a virtual point on its blanket center.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        public PerfectCircleBlanketGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 0.8, generatesInheritable: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantHitObject ho)
        {
            return ho.HitObject.TryGetPerfectCurveCircle(out Circle circle)
                ? new(circle.Centre) { CustomTime = ho.EndTime }
                : null;
        }
    }
}
