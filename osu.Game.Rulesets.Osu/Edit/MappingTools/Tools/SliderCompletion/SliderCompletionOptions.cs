// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion
{
    public enum FreeVariable
    {
        Velocity,
        Length,
        Duration
    }

    public enum DurationUnit
    {
        Beats,
        Milliseconds
    }

    /// <summary>
    /// Parameters configuring slider completion calculation.
    /// </summary>
    public record SliderCompletionOptions(
        FreeVariable FreeVariable = FreeVariable.Velocity,
        DurationUnit DurationUnit = DurationUnit.Beats,
        double TargetDuration = 1.0,
        double TargetLength = 100.0,
        double TargetVelocity = 1.0
    );
}
