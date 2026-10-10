// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public static class GeometryDashboardGenerators
    {
        public static RelevantObjectsGeneratorCollection CreateDefaultGenerators()
        {
            var collection = new RelevantObjectsGeneratorCollection(
            [
                // Basic
                new StartPointGenerator(),
                new SliderEndGenerator(),
                new AnchorPointGenerator(),
                new LastAnchorGenerator(),
                new PerfectCircleBlanketGenerator(),
                new PerfectCircleGenerator(),
                new LinearLineGenerator(),
                new SliderTailFlowGenerator(),
                new SliderPathGenerator(),

                // Intermediate
                new LineGenerator(),
                new PointBisectorGenerator(),
                new AveragePointGenerator2(),
                new AveragePointGenerator3(),
                new PerpendicularGenerator(),
                new ParallelismGenerator(),
                new EqualSpacingGenerator(),
                new SinglePointCircleGenerator(),
                new CircumcircleGenerator(),
                new DiameterCircleGenerator(),
                new CircleTangentGenerator(),
                new AngleBisectorGenerator(),
                new TriangleGenerator(),
                new TriangleGenerator2(),
                new SquareGenerator(),
                new SquareGenerator2(),
                new TangentCircleGenerator(),

                // Advanced
                new IntersectionGenerator(),
                new SymmetryGenerator(),
                new ScaleRotateGenerator(),
                new SameTransformGenerator2(),
                new SameTransformGenerator3(),
                new SameTransformGenerator3Reversed(),
                new SameTransformGenerator4()
            ]);

            foreach (var gen in collection)
                gen.Settings.SyncFromPredicates();

            return collection;
        }
    }
}
