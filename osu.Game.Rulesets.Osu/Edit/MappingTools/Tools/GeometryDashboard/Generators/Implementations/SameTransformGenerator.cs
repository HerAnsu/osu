// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    /// <summary>
    /// Abstract base class for sequence continuation generators that predict successor points
    /// based on constant deltas, velocity scaling, or higher-order curvature.
    /// </summary>
    public abstract class SameTransformGenerator : RelevantObjectsGenerator
    {
        public override GeneratorType GeneratorType => GeneratorType.Advanced;
        public override GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.After;

        protected SameTransformGenerator()
        {
            ConfigureSettings(isSequential: true, isDeep: true, relevancyRatio: 0.4, minRelevancy: 0.5, needSelected: true);
            Settings.AddInputPredicate(needGeneratedByThis: true);
        }
    }
}
