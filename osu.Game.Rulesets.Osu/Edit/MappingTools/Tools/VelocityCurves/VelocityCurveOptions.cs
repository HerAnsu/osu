// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves
{
    /// <summary>
    /// Configuration parameters for generating velocity curves and stream patterns.
    /// </summary>
    public record VelocityCurveOptions(
        VelocityCurveTarget Target = VelocityCurveTarget.Sliderator,
        CurveType CurveType = CurveType.EaseInOut,
        double StartVelocity = 0.5,
        double EndVelocity = 2.0,
        double LengthBeats = 4.0,
        double StepBeats = 0.25,
        double WaveFrequency = 1.0,
        float StreamAngleDeg = 45.0f,
        float StreamCurvatureDeg = 5.0f,
        double StreamBaseSpacing = 40.0
    );
}
