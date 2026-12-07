// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Audio;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Taiko.Objects
{
    public class Hit : TaikoStrongableHitObject, IHasDisplayColour
    {
        private HitObjectProperty<HitType> type;
        private bool typeBindableSubscribed;

        public Bindable<HitType> TypeBindable
        {
            get
            {
                var bindable = type.Bindable;

                if (!typeBindableSubscribed)
                {
                    typeBindableSubscribed = true;
                    bindable.ValueChanged += _ => onTypeChanged();
                }

                return bindable;
            }
        }

        /// <summary>
        /// The <see cref="HitType"/> that actuates this <see cref="Hit"/>.
        /// </summary>
        public HitType Type
        {
            get => type.Value;
            set
            {
                if (typeBindableSubscribed)
                {
                    type.Value = value;
                }
                else if (type.Value != value)
                {
                    type.Value = value;
                    onTypeChanged();
                }
            }
        }

        private HitObjectProperty<Color4> displayColour = new HitObjectProperty<Color4>(COLOUR_CENTRE);

        public Bindable<Color4> DisplayColour => displayColour.Bindable;

        public static readonly Color4 COLOUR_CENTRE = Color4Extensions.FromHex(@"bb1177");
        public static readonly Color4 COLOUR_RIM = Color4Extensions.FromHex(@"2299bb");

        public Hit()
        {
        }

        protected override void OnSamplesChanged()
        {
            base.OnSamplesChanged();
            updateTypeFromSamples();
        }

        private void onTypeChanged()
        {
            updateSamplesFromType();
            displayColour.Value = Type == HitType.Centre ? COLOUR_CENTRE : COLOUR_RIM;
        }

        private void updateTypeFromSamples()
        {
            HitType targetType = hasRimSample() ? HitType.Rim : HitType.Centre;

            if (type.Value != targetType)
            {
                type.Value = targetType;
                displayColour.Value = targetType == HitType.Centre ? COLOUR_CENTRE : COLOUR_RIM;
            }
        }

        private bool hasRimSample()
        {
            int count = SampleCount;
            for (int i = 0; i < count; i++)
            {
                string name = GetSample(i).Name;
                if (name == HitSampleInfo.HIT_CLAP || name == HitSampleInfo.HIT_WHISTLE)
                    return true;
            }

            return false;
        }

        private void updateSamplesFromType()
        {
            bool hasRim = hasRimSample();
            bool isRimType = Type == HitType.Rim;

            if (isRimType != hasRim)
            {
                if (isRimType)
                {
                    Samples.Add(CreateHitSampleInfo(HitSampleInfo.HIT_CLAP));
                }
                else
                {
                    var samples = Samples;
                    for (int i = samples.Count - 1; i >= 0; i--)
                    {
                        string name = samples[i].Name;
                        if (name == HitSampleInfo.HIT_CLAP || name == HitSampleInfo.HIT_WHISTLE)
                            samples.RemoveAt(i);
                    }
                }
            }
        }

        protected override StrongNestedHitObject CreateStrongNestedHit(double startTime) => new StrongNestedHit(this)
        {
            StartTime = startTime,
            Samples = Samples
        };

        public class StrongNestedHit : StrongNestedHitObject
        {
            public StrongNestedHit(TaikoHitObject parent)
                : base(parent)
            {
            }
        }
    }
}
