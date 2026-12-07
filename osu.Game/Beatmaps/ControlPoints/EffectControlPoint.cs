// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.Graphics;
using osuTK.Graphics;

namespace osu.Game.Beatmaps.ControlPoints
{
    public class EffectControlPoint : ControlPoint, IEquatable<EffectControlPoint>
    {
        public static readonly EffectControlPoint DEFAULT = new EffectControlPoint
        {
            KiaiModeBindable = { Disabled = true },
            ScrollSpeedBindable = { Disabled = true }
        };

        private const double min_scroll_speed = 0.01;
        private const double max_scroll_speed = 10;

        private double scrollSpeed = 1;
        private BindableDouble? scrollSpeedBindable;

        /// <summary>
        /// The relative scroll speed at this control point.
        /// </summary>
        public BindableDouble ScrollSpeedBindable
        {
            get
            {
                if (scrollSpeedBindable == null)
                {
                    scrollSpeedBindable = new BindableDouble(1)
                    {
                        MinValue = min_scroll_speed,
                        MaxValue = max_scroll_speed,
                        Value = scrollSpeed
                    };
                    scrollSpeedBindable.ValueChanged += e =>
                    {
                        scrollSpeed = e.NewValue;
                        RaiseChanged();
                    };
                }

                return scrollSpeedBindable;
            }
        }

        /// <summary>
        /// The relative scroll speed.
        /// </summary>
        public double ScrollSpeed
        {
            get => scrollSpeedBindable != null ? scrollSpeedBindable.Value : scrollSpeed;
            set
            {
                if (scrollSpeedBindable != null)
                {
                    scrollSpeedBindable.Value = value;
                }
                else
                {
                    double clamped = Math.Clamp(value, min_scroll_speed, max_scroll_speed);
                    if (scrollSpeed != clamped)
                    {
                        scrollSpeed = clamped;
                        RaiseChanged();
                    }
                }
            }
        }

        public override Color4 GetRepresentingColour(OsuColour colours) => colours.Orange1;

        private bool kiaiMode;
        private BindableBool? kiaiModeBindable;

        /// <summary>
        /// Whether this control point enables Kiai mode.
        /// </summary>
        public BindableBool KiaiModeBindable
        {
            get
            {
                if (kiaiModeBindable == null)
                {
                    kiaiModeBindable = new BindableBool { Value = kiaiMode };
                    kiaiModeBindable.ValueChanged += e =>
                    {
                        kiaiMode = e.NewValue;
                        RaiseChanged();
                    };
                }

                return kiaiModeBindable;
            }
        }

        /// <summary>
        /// Whether this control point enables Kiai mode.
        /// </summary>
        public bool KiaiMode
        {
            get => kiaiModeBindable != null ? kiaiModeBindable.Value : kiaiMode;
            set
            {
                if (kiaiModeBindable != null)
                {
                    kiaiModeBindable.Value = value;
                }
                else if (kiaiMode != value)
                {
                    kiaiMode = value;
                    RaiseChanged();
                }
            }
        }

        public EffectControlPoint()
        {
        }

        public override ControlPoint DeepClone()
        {
            var copy = new EffectControlPoint
            {
                kiaiMode = KiaiMode,
                scrollSpeed = ScrollSpeed,
            };
            copy.SetTimeDirect(Time);
            return copy;
        }

        public override bool IsRedundant(ControlPoint? existing)
            => existing is EffectControlPoint existingEffect
               && KiaiMode == existingEffect.KiaiMode
               && ScrollSpeed == existingEffect.ScrollSpeed;

        public override void CopyFrom(ControlPoint other)
        {
            KiaiMode = ((EffectControlPoint)other).KiaiMode;
            ScrollSpeed = ((EffectControlPoint)other).ScrollSpeed;

            base.CopyFrom(other);
        }

        public override bool Equals(ControlPoint? other)
            => other is EffectControlPoint otherEffectControlPoint
               && Equals(otherEffectControlPoint);

        public bool Equals(EffectControlPoint? other)
            => base.Equals(other)
               && ScrollSpeed == other.ScrollSpeed
               && KiaiMode == other.KiaiMode;

        public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), ScrollSpeed, KiaiMode);
    }
}
