// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion
{
    /// <summary>
    /// Immutable calculation output representing the resolved slider dimensions.
    /// </summary>
    public readonly record struct SliderCompletionResult(
        double Length,
        double DurationMs,
        double DurationBeats,
        double SliderVelocity,
        bool IsValid,
        string? ErrorMessage = null
    )
    {
        public static SliderCompletionResult Invalid(string message) =>
            new(0, 0, 0, 0, false, message);

        public static SliderCompletionResult Valid(double length, double durationMs, double durationBeats, double velocity) =>
            new(length, durationMs, durationBeats, velocity, true);
    }

    /// <summary>
    /// [Domain of Execution E]: Pure, deterministic mathematical calculations for slider kinematics.
    ///
    /// [Doc Triad]:
    /// - Why: Enables precise, millisecond-accurate realignment between slider length, duration, and velocity.
    /// - What: Solves the kinematic relation: Duration = (Length * BeatLength) / (100 * SliderMultiplier * Velocity).
    /// - How: Evaluates the designated FreeVariable, enforces strict positive boundary limits, and yields immutable results.
    /// </summary>
    public static class SliderCompletionMath
    {
        private const double base_distance = 100.0;
        private const double min_epsilon = 1e-5;

        /// <summary>
        /// Calculates the resolved slider properties given the input constraints.
        /// </summary>
        /// <param name="beatLength">Milliseconds per beat from timing point.</param>
        /// <param name="sliderMultiplier">Beatmap base slider multiplier.</param>
        /// <param name="options">Target configuration and free variable selection.</param>
        /// <returns>A validated <see cref="SliderCompletionResult"/>.</returns>
        public static SliderCompletionResult Calculate(double beatLength, double sliderMultiplier, SliderCompletionOptions options)
        {
            if (options == null)
                return SliderCompletionResult.Invalid("Options cannot be null.");

            if (beatLength <= min_epsilon)
                return SliderCompletionResult.Invalid($"Invalid timing beat length: {beatLength:F2}ms (must be > 0).");

            if (sliderMultiplier <= min_epsilon)
                return SliderCompletionResult.Invalid($"Invalid slider multiplier: {sliderMultiplier:F2} (must be > 0).");

            // Normalize duration input to both Milliseconds and Beats
            double targetDurationMs;
            double targetDurationBeats;

            if (options.DurationUnit == DurationUnit.Beats)
            {
                targetDurationBeats = options.TargetDuration;
                targetDurationMs = targetDurationBeats * beatLength;
            }
            else
            {
                targetDurationMs = options.TargetDuration;
                targetDurationBeats = targetDurationMs / beatLength;
            }

            double length = options.TargetLength;
            double sv = options.TargetVelocity;

            switch (options.FreeVariable)
            {
                case FreeVariable.Velocity:
                    if (targetDurationMs <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target duration must be greater than zero when calculating velocity.");
                    if (length <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target length must be greater than zero when calculating velocity.");

                    // SV = (Length * BeatLength) / (100 * SliderMultiplier * DurationMs)
                    sv = (length * beatLength) / (base_distance * sliderMultiplier * targetDurationMs);
                    break;

                case FreeVariable.Length:
                    if (targetDurationMs <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target duration must be greater than zero when calculating length.");
                    if (sv <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target velocity must be greater than zero when calculating length.");

                    // Length = (100 * SliderMultiplier * SV * DurationMs) / BeatLength
                    length = (base_distance * sliderMultiplier * sv * targetDurationMs) / beatLength;
                    break;

                case FreeVariable.Duration:
                    if (length <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target length must be greater than zero when calculating duration.");
                    if (sv <= min_epsilon)
                        return SliderCompletionResult.Invalid("Target velocity must be greater than zero when calculating duration.");

                    // DurationMs = (Length * BeatLength) / (100 * SliderMultiplier * SV)
                    targetDurationMs = (length * beatLength) / (base_distance * sliderMultiplier * sv);
                    targetDurationBeats = targetDurationMs / beatLength;
                    break;

                default:
                    return SliderCompletionResult.Invalid($"Unsupported free variable: {options.FreeVariable}");
            }

            if (double.IsNaN(sv) || double.IsInfinity(sv) || sv <= 0)
                return SliderCompletionResult.Invalid("Calculated slider velocity resulted in an invalid non-positive or infinite value.");

            if (double.IsNaN(length) || double.IsInfinity(length) || length <= 0)
                return SliderCompletionResult.Invalid("Calculated length resulted in an invalid non-positive or infinite value.");

            if (double.IsNaN(targetDurationMs) || double.IsInfinity(targetDurationMs) || targetDurationMs <= 0)
                return SliderCompletionResult.Invalid("Calculated duration resulted in an invalid non-positive or infinite value.");

            return SliderCompletionResult.Valid(
                Math.Round(length, 3),
                Math.Round(targetDurationMs, 2),
                Math.Round(targetDurationBeats, 4),
                Math.Round(sv, 4)
            );
        }
    }
}
