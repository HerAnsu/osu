// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves
{
    public readonly record struct CurveSample(
        double TimeOffsetMs,
        double BeatOffset,
        double Velocity,
        double NormalizedProgress
    );

    public readonly record struct StreamCirclePlacement(
        Vector2 Position,
        double TimeOffsetMs,
        double Velocity
    );

    /// <summary>
    /// [Domain of Execution E]: Pure deterministic mathematical calculations for Velocity Curves and Stream Generation.
    ///
    /// [Doc Triad]:
    /// - Why: Enables mathematical synthesis of smooth acceleration/deceleration curves and geometric streams.
    /// - What: Computes discrete velocity samples and stream coordinates along mathematical easing/wave functions.
    /// - How: Evaluates parametric functions over normalized time intervals and projects 2D kinematic stream trajectories.
    /// </summary>
    public static class VelocityCurveMath
    {
        private const double min_epsilon = 1e-4;

        /// <summary>
        /// Evaluates easing factor f(p) in range [0, 1] based on selected curve type.
        /// </summary>
        public static double EvaluateEasing(double progress, CurveType curveType, double frequency = 1.0)
        {
            double p = Math.Clamp(progress, 0.0, 1.0);

            switch (curveType)
            {
                case CurveType.Linear:
                    return p;

                case CurveType.EaseIn:
                    return p * p;

                case CurveType.EaseOut:
                    return 1.0 - (1.0 - p) * (1.0 - p);

                case CurveType.EaseInOut:
                    return p < 0.5 ? 2.0 * p * p : 1.0 - Math.Pow(-2.0 * p + 2.0, 2) / 2.0;

                case CurveType.Exponential:
                    return p <= 0 ? 0 : Math.Pow(2.0, 10.0 * (p - 1.0));

                case CurveType.SineWave:
                    // Oscillates between 0 and 1 starting at 0
                    return 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * Math.Max(0.1, frequency) * p);

                default:
                    return p;
            }
        }

        /// <summary>
        /// Generates discrete curve samples across the configured duration.
        /// </summary>
        public static List<CurveSample> SampleCurve(double beatLength, VelocityCurveOptions options)
        {
            if (options == null || beatLength <= min_epsilon || options.LengthBeats <= min_epsilon || options.StepBeats <= min_epsilon)
                return new List<CurveSample>();

            int count = (int)Math.Round(options.LengthBeats / options.StepBeats);
            if (count < 1)
                count = 1;

            var samples = new List<CurveSample>(count + 1);

            for (int i = 0; i <= count; i++)
            {
                double progress = (double)i / count;
                double beatOffset = i * options.StepBeats;
                double timeOffsetMs = beatOffset * beatLength;

                double factor = EvaluateEasing(progress, options.CurveType, options.WaveFrequency);
                double velocity = options.StartVelocity + (options.EndVelocity - options.StartVelocity) * factor;

                velocity = Math.Max(0.01, Math.Round(velocity, 4));

                samples.Add(new CurveSample(
                    Math.Round(timeOffsetMs, 2),
                    Math.Round(beatOffset, 4),
                    velocity,
                    Math.Round(progress, 4)
                ));
            }

            return samples;
        }

        /// <summary>
        /// Generates 2D coordinates for an accelerating/curved stream of hit circles.
        /// </summary>
        public static List<StreamCirclePlacement> SampleStreamPositions(Vector2 origin, double beatLength, VelocityCurveOptions options)
        {
            var samples = SampleCurve(beatLength, options);
            var placements = new List<StreamCirclePlacement>(samples.Count);

            Vector2 currentPos = origin;
            float currentAngleDeg = options.StreamAngleDeg;

            // osu! playfield bounds: 512x384
            const float min_x = 10f;
            const float max_x = 502f;
            const float min_y = 10f;
            const float max_y = 374f;

            for (int i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];

                if (i == 0)
                {
                    placements.Add(new StreamCirclePlacement(currentPos, sample.TimeOffsetMs, sample.Velocity));
                    continue;
                }

                // Spacing scales dynamically with velocity
                double stepDistance = Math.Max(10.0, options.StreamBaseSpacing * sample.Velocity);
                float rad = MathHelper.DegreesToRadians(currentAngleDeg);

                Vector2 direction = new Vector2((float)Math.Cos(rad), (float)Math.Sin(rad));
                Vector2 nextPos = currentPos + direction * (float)stepDistance;

                // Bounce or clamp off playfield walls to ensure stream remains playable
                if (nextPos.X < min_x || nextPos.X > max_x)
                {
                    direction.X = -direction.X;
                    currentAngleDeg = MathHelper.RadiansToDegrees((float)Math.Atan2(direction.Y, direction.X));
                    nextPos.X = Math.Clamp(nextPos.X, min_x, max_x);
                }

                if (nextPos.Y < min_y || nextPos.Y > max_y)
                {
                    direction.Y = -direction.Y;
                    currentAngleDeg = MathHelper.RadiansToDegrees((float)Math.Atan2(direction.Y, direction.X));
                    nextPos.Y = Math.Clamp(nextPos.Y, min_y, max_y);
                }

                currentPos = nextPos;
                currentAngleDeg += options.StreamCurvatureDeg;

                placements.Add(new StreamCirclePlacement(currentPos, sample.TimeOffsetMs, sample.Velocity));
            }

            return placements;
        }
    }
}
