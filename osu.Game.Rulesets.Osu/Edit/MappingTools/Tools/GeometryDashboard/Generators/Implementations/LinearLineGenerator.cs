// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class LinearLineGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Lines on Linear Sliders";
        public override string Tooltip => "Takes a linear slider and generates an infinite virtual line along its direction.";
        public override GeneratorType GeneratorType => GeneratorType.Basic;

        public LinearLineGenerator()
        {
            ConfigureSettings(isActive: true, relevancyRatio: 1.0, generatesInheritable: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantLine[] GetRelevantObjects(RelevantHitObject ho)
        {
            if (!ho.IsLinearSlider) return [];

            var pts = ho.ControlPoints;
            if (pts.Count < 2) return [];

            List<RelevantLine> list = [];

            void tryAddSegment(Vector2 p1, Vector2 p2)
            {
                if (GeometryMathExtensions.IsFinite(p1, p2) && Vector2.DistanceSquared(p1, p2) >= 1e-4f)
                    list.Add(new(Line2.FromPoints(p1, p2)));
            }

            if (pts.Count == 2)
            {
                var tailPos = ho.Slider != null ? ho.Position + (Vector2)ho.Slider.Path.PositionAt(1.0) : pts[1];
                tryAddSegment(ho.Position, tailPos);
            }
            else
            {
                for (int i = 0; i < pts.Count - 1; i++)
                    tryAddSegment(pts[i], pts[i + 1]);
            }

            return [..list];
        }
    }
}
