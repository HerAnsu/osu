// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.Graphics;
using osuTK.Graphics;

namespace osu.Game.Beatmaps.ControlPoints
{
    /// <remarks>
    /// Note that going forward, this control point type should always be assigned directly to HitObjects.
    /// </remarks>
    public class DifficultyControlPoint : ControlPoint, IEquatable<DifficultyControlPoint>
    {
        public static readonly DifficultyControlPoint DEFAULT = new DifficultyControlPoint
        {
            SliderVelocityBindable = { Disabled = true },
        };

        private const double min_slider_velocity = 0.1;
        private const double max_slider_velocity = 10;

        private double sliderVelocity = 1;
        private BindableDouble? sliderVelocityBindable;

        /// <summary>
        /// The slider velocity at this control point.
        /// </summary>
        public BindableDouble SliderVelocityBindable
        {
            get
            {
                if (sliderVelocityBindable == null)
                {
                    sliderVelocityBindable = new BindableDouble(1)
                    {
                        MinValue = min_slider_velocity,
                        MaxValue = max_slider_velocity,
                        Value = sliderVelocity
                    };
                    sliderVelocityBindable.ValueChanged += e =>
                    {
                        sliderVelocity = e.NewValue;
                        RaiseChanged();
                    };
                }

                return sliderVelocityBindable;
            }
        }

        /// <summary>
        /// Whether or not slider ticks should be generated at this control point.
        /// This exists for backwards compatibility with maps that abuse NaN slider velocity behavior on osu!stable (e.g. /b/2628991).
        /// </summary>
        public bool GenerateTicks { get; set; } = true;

        public override Color4 GetRepresentingColour(OsuColour colours) => colours.Lime1;

        /// <summary>
        /// The slider velocity at this control point.
        /// </summary>
        public double SliderVelocity
        {
            get => sliderVelocityBindable != null ? sliderVelocityBindable.Value : sliderVelocity;
            set
            {
                if (sliderVelocityBindable != null)
                {
                    sliderVelocityBindable.Value = value;
                }
                else
                {
                    double clamped = Math.Clamp(value, min_slider_velocity, max_slider_velocity);
                    if (sliderVelocity != clamped)
                    {
                        sliderVelocity = clamped;
                        RaiseChanged();
                    }
                }
            }
        }

        public DifficultyControlPoint()
        {
        }

        public override ControlPoint DeepClone()
        {
            var copy = new DifficultyControlPoint
            {
                sliderVelocity = SliderVelocity,
                GenerateTicks = GenerateTicks,
            };
            copy.SetTimeDirect(Time);
            return copy;
        }

        public override bool IsRedundant(ControlPoint? existing)
            => existing is DifficultyControlPoint existingDifficulty
               && GenerateTicks == existingDifficulty.GenerateTicks
               && SliderVelocity == existingDifficulty.SliderVelocity;

        public override void CopyFrom(ControlPoint other)
        {
            SliderVelocity = ((DifficultyControlPoint)other).SliderVelocity;
            GenerateTicks = ((DifficultyControlPoint)other).GenerateTicks;

            base.CopyFrom(other);
        }

        public override bool Equals(ControlPoint? other)
            => other is DifficultyControlPoint otherDifficultyControlPoint
               && Equals(otherDifficultyControlPoint);

        public bool Equals(DifficultyControlPoint? other)
            => base.Equals(other)
               && GenerateTicks == other.GenerateTicks
               && SliderVelocity == other.SliderVelocity;

        // ReSharper disable once NonReadonlyMemberInGetHashCode
        public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), SliderVelocity, GenerateTicks);
    }
}
