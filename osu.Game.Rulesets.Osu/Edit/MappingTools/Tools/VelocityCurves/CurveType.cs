// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.ComponentModel;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves
{
    public enum CurveType
    {
        [Description("Linear")]
        Linear,
        [Description("Ease In (Accelerating)")]
        EaseIn,
        [Description("Ease Out (Decelerating)")]
        EaseOut,
        [Description("Ease In-Out (Smooth S)")]
        EaseInOut,
        [Description("Exponential (Sharp Ramp)")]
        Exponential,
        [Description("Sine Wave")]
        SineWave
    }

    public enum VelocityCurveTarget
    {
        [Description("Sliderator (Variable Slider)")]
        Sliderator,
        [Description("Accelerating Stream")]
        AcceleratingStream
    }

    public enum StreamSnapDivisor
    {
        [Description("1/4 (Stream 16th)")]
        Beat1_4,
        [Description("1/3 (Triplet)")]
        Beat1_3,
        [Description("1/6 (Sextuplet)")]
        Beat1_6,
        [Description("1/8 (32nd Burst)")]
        Beat1_8,
        [Description("1/2 (Half Beat)")]
        Beat1_2,
        [Description("1/1 (Full Beat)")]
        Beat1_1,
    }

    public static class StreamSnapDivisorExtensions
    {
        public static double ToStepBeats(this StreamSnapDivisor divisor) => divisor switch
        {
            StreamSnapDivisor.Beat1_4 => 0.25,
            StreamSnapDivisor.Beat1_3 => 1.0 / 3.0,
            StreamSnapDivisor.Beat1_6 => 1.0 / 6.0,
            StreamSnapDivisor.Beat1_8 => 0.125,
            StreamSnapDivisor.Beat1_2 => 0.5,
            StreamSnapDivisor.Beat1_1 => 1.0,
            _ => 0.25
        };

        public static StreamSnapDivisor FromStepBeats(double stepBeats)
        {
            if (Math.Abs(stepBeats - 0.25) < 0.02) return StreamSnapDivisor.Beat1_4;
            if (Math.Abs(stepBeats - (1.0 / 3.0)) < 0.02) return StreamSnapDivisor.Beat1_3;
            if (Math.Abs(stepBeats - (1.0 / 6.0)) < 0.02) return StreamSnapDivisor.Beat1_6;
            if (Math.Abs(stepBeats - 0.125) < 0.02) return StreamSnapDivisor.Beat1_8;
            if (Math.Abs(stepBeats - 0.5) < 0.02) return StreamSnapDivisor.Beat1_2;
            if (Math.Abs(stepBeats - 1.0) < 0.02) return StreamSnapDivisor.Beat1_1;
            return StreamSnapDivisor.Beat1_4;
        }
    }
}
