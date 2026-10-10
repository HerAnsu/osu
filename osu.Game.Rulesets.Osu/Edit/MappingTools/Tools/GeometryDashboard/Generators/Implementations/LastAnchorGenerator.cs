// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class LastAnchorGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Points on Last Anchors";
        public override string Tooltip => "Generates virtual points on the last anchors of sliders.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Custom;

        public LastAnchorGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 1.0, generatesInheritable: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint? GetRelevantObjects(RelevantHitObject ho)
        {
            if (!ho.IsSlider) return null;

            var controlPoints = ho.ControlPoints;
            if (controlPoints.Count < 2) return null;

            var lastAnchor = controlPoints[^1];
            if (!GeometryMathExtensions.IsFinite(lastAnchor))
                return null;

            return new(lastAnchor) { CustomTime = ho.EndTime };
        }
    }
}
