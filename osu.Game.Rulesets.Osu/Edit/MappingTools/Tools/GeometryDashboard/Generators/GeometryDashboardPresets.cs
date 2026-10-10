// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public static class GeometryDashboardPresets
    {
        public static void ApplyPreset(RelevantObjectsGeneratorCollection generators, GeneratorPreset preset)
        {
            switch (preset)
            {
                case GeneratorPreset.FlowAndJumps:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or LinearLineGenerator
                                                      or SliderTailFlowGenerator
                                                      or LineGenerator
                                                      or AveragePointGenerator2
                                                      or EqualSpacingGenerator
                                                      or AngleBisectorGenerator
                                                      or SymmetryGenerator);
                    break;

                case GeneratorPreset.BlanketsAndCircles:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or AnchorPointGenerator
                                                      or PerfectCircleBlanketGenerator
                                                      or PerfectCircleGenerator
                                                      or CircumcircleGenerator
                                                      or DiameterCircleGenerator
                                                      or TangentCircleGenerator);
                    break;

                case GeneratorPreset.PolygonsAndSymmetry:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or LineGenerator
                                                      or TriangleGenerator
                                                      or SquareGenerator
                                                      or CircumcircleGenerator
                                                      or SymmetryGenerator);
                    break;

                case GeneratorPreset.PatternTransforms:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or LineGenerator
                                                      or AveragePointGenerator2
                                                      or SameTransformGenerator2
                                                      or SameTransformGenerator3
                                                      or SameTransformGenerator3Reversed
                                                      or SameTransformGenerator4
                                                      or ScaleRotateGenerator
                                                      or SymmetryGenerator
                                                      or IntersectionGenerator);
                    break;

                case GeneratorPreset.MinimalLines:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or LineGenerator
                                                      or AveragePointGenerator2);
                    break;

                case GeneratorPreset.Default:
                default:
                    setGenerators(generators, gen => gen is StartPointGenerator
                                                      or SliderEndGenerator
                                                      or AnchorPointGenerator
                                                      or LastAnchorGenerator
                                                      or PerfectCircleBlanketGenerator
                                                      or PerfectCircleGenerator
                                                      or LinearLineGenerator
                                                      or LineGenerator
                                                      or IntersectionGenerator);
                    break;
            }
        }

        private static void setGenerators(RelevantObjectsGeneratorCollection generators, Func<RelevantObjectsGenerator, bool> predicate)
        {
            foreach (var gen in generators)
                gen.Settings.IsActive.Value = predicate(gen);
        }
    }
}
