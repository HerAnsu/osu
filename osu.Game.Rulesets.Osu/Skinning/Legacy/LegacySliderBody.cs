// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Legacy
{
    public partial class LegacySliderBody : PlaySliderBody
    {
        protected override DrawableSliderPath CreateSliderPath() => new LegacyDrawableSliderPath();

        protected override Color4 GetBorderColour(ISkinSource skin)
            => skin.GetConfig<OsuSkinColour, Color4>(OsuSkinColour.SliderBorder)?.Value ?? Color4.White;

        private bool trackOverrideResolved;
        private Color4? cachedTrackOverride;

        protected override Color4 GetBodyAccentColour(ISkinSource skin, Color4 hitObjectAccentColour)
        {
            if (!trackOverrideResolved)
            {
                cachedTrackOverride = skin.GetConfig<OsuSkinColour, Color4>(OsuSkinColour.SliderTrackOverride)?.Value;
                trackOverrideResolved = true;
            }

            // legacy skins use a constant value for slider track alpha, regardless of the source colour.
            return (cachedTrackOverride ?? hitObjectAccentColour).Opacity(0.7f);
        }

        private partial class LegacyDrawableSliderPath : DrawableSliderPath
        {
            private const float shadow_alpha = 0.25f;
            private const float shadow_portion = 1 - (OsuLegacySkinTransformer.LEGACY_CIRCLE_RADIUS / OsuHitObject.OBJECT_RADIUS);
            private const float inv_shadow_portion = 1f / shadow_portion;
            private const float border_portion = 0.1875f;
            private const float inv_body_portion = 1f / (1f - border_portion);

            private Color4 lastAccentColour;
            private Color4 cachedOuterColour;
            private float cachedDeltaR;
            private float cachedDeltaG;
            private float cachedDeltaB;
            private float cachedDeltaA;

            protected override Color4 ColourAt(float position)
            {
                if (position <= shadow_portion)
                {
                    float shadowT = Math.Clamp(position * inv_shadow_portion, 0f, 1f);
                    return new Color4(0f, 0f, 0f, shadowT * shadow_alpha);
                }

                if (position <= border_portion)
                    return BorderColour;

                if (AccentColour != lastAccentColour)
                {
                    lastAccentColour = AccentColour;
                    cachedOuterColour = AccentColour.Darken(0.1f);
                    Color4 inner = lighten(AccentColour, 0.5f);
                    cachedDeltaR = inner.R - cachedOuterColour.R;
                    cachedDeltaG = inner.G - cachedOuterColour.G;
                    cachedDeltaB = inner.B - cachedOuterColour.B;
                    cachedDeltaA = inner.A - cachedOuterColour.A;
                }

                float t = Math.Clamp((position - border_portion) * inv_body_portion, 0f, 1f);
                return new Color4(
                    cachedOuterColour.R + t * cachedDeltaR,
                    cachedOuterColour.G + t * cachedDeltaG,
                    cachedOuterColour.B + t * cachedDeltaB,
                    cachedOuterColour.A + t * cachedDeltaA);
            }

            /// <summary>
            /// Lightens a colour in a way more friendly to dark or strong colours.
            /// </summary>
            private static Color4 lighten(Color4 color, float amount)
            {
                amount *= 0.5f;
                return new Color4(
                    Math.Min(1, color.R * (1 + 0.5f * amount) + 1 * amount),
                    Math.Min(1, color.G * (1 + 0.5f * amount) + 1 * amount),
                    Math.Min(1, color.B * (1 + 0.5f * amount) + 1 * amount),
                    color.A);
            }
        }
    }
}
