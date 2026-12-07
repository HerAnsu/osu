// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Threading;
using osu.Framework.Bindables;
using osu.Game.Audio;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.Taiko.Objects
{
    /// <summary>
    /// Base class for taiko hitobjects that can become strong (large).
    /// </summary>
    public abstract class TaikoStrongableHitObject : TaikoHitObject
    {
        /// <summary>
        /// Scale multiplier for a strong drawable taiko hit object.
        /// </summary>
        public const float STRONG_SCALE = 1 / 0.65f;

        /// <summary>
        /// Default size of a strong drawable taiko hit object.
        /// </summary>
        public const float DEFAULT_STRONG_SIZE = DEFAULT_SIZE * STRONG_SCALE;

        private HitObjectProperty<bool> isStrong;
        private bool isStrongBindableSubscribed;

        public Bindable<bool> IsStrongBindable
        {
            get
            {
                var bindable = isStrong.Bindable;

                if (!isStrongBindableSubscribed)
                {
                    isStrongBindableSubscribed = true;
                    bindable.ValueChanged += _ => updateSamplesFromStrongState();
                }

                return bindable;
            }
        }

        /// <summary>
        /// Whether this HitObject is a "strong" type.
        /// Strong hit objects give more points for hitting the hit object with both keys.
        /// </summary>
        public bool IsStrong
        {
            get => isStrong.Value;
            set
            {
                if (isStrongBindableSubscribed)
                {
                    isStrong.Value = value;
                }
                else if (isStrong.Value != value)
                {
                    isStrong.Value = value;
                    updateSamplesFromStrongState();
                }
            }
        }

        protected override bool ObserveSampleChanges => true;

        protected TaikoStrongableHitObject()
        {
        }

        protected override void OnSamplesChanged()
        {
            base.OnSamplesChanged();
            updateTypeFromSamples();
        }

        private void updateTypeFromSamples()
        {
            bool strong = hasStrongSample();
            if (isStrong.Value != strong)
                isStrong.Value = strong;
        }

        private void updateSamplesFromStrongState()
        {
            bool hasStrong = hasStrongSample();
            bool shouldBeStrong = isStrong.Value;

            if (shouldBeStrong != hasStrong)
            {
                if (shouldBeStrong)
                {
                    Samples.Add(CreateHitSampleInfo(HitSampleInfo.HIT_FINISH));
                }
                else
                {
                    var samples = Samples;
                    for (int i = samples.Count - 1; i >= 0; i--)
                    {
                        if (samples[i].Name == HitSampleInfo.HIT_FINISH)
                            samples.RemoveAt(i);
                    }
                }
            }
        }

        private bool hasStrongSample()
        {
            int count = SampleCount;
            for (int i = 0; i < count; i++)
            {
                if (GetSample(i).Name == HitSampleInfo.HIT_FINISH)
                    return true;
            }

            return false;
        }

        protected override void CreateNestedHitObjects(CancellationToken cancellationToken)
        {
            base.CreateNestedHitObjects(cancellationToken);

            if (IsStrong)
                AddNested(CreateStrongNestedHit(this.GetEndTime()));
        }

        /// <summary>
        /// Creates a <see cref="StrongNestedHitObject"/> representing a second hit on this object.
        /// This is only called if <see cref="IsStrong"/> is true.
        /// </summary>
        /// <param name="startTime">The start time of the nested hit.</param>
        protected abstract StrongNestedHitObject CreateStrongNestedHit(double startTime);
    }
}
