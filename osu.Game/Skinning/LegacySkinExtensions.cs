// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osuTK;
using static osu.Game.Skinning.SkinConfiguration;

namespace osu.Game.Skinning
{
    public static partial class LegacySkinExtensions
    {
        public static Drawable? GetAnimation(this ISkin? source, string componentName, bool animatable, bool looping, bool applyConfigFrameRate = false, string animationSeparator = "-",
                                             bool startAtCurrentTime = true, double? frameLength = null, Vector2? maxSize = null)
            => source.GetAnimation(componentName, default, default, animatable, looping, applyConfigFrameRate, animationSeparator, startAtCurrentTime, frameLength, maxSize);

        public static Drawable? GetAnimation(this ISkin? source, string componentName, WrapMode wrapModeS, WrapMode wrapModeT, bool animatable, bool looping, bool applyConfigFrameRate = false,
                                             string animationSeparator = "-", bool startAtCurrentTime = true, double? frameLength = null, Vector2? maxSize = null)
        {
            if (source == null)
                return null;

            var textures = GetTextures(source, componentName, wrapModeS, wrapModeT, animatable, animationSeparator, maxSize, out var retrievalSource);

            switch (textures.Length)
            {
                case 0:
                    return null;

                case 1:
                    return new Sprite { Texture = textures[0] };

                default:
                    Debug.Assert(retrievalSource != null);

                    var animation = new SkinnableTextureAnimation(startAtCurrentTime)
                    {
                        DefaultFrameLength = frameLength ?? getFrameLength(retrievalSource, applyConfigFrameRate, textures),
                        Loop = looping,
                    };

                    foreach (var t in textures)
                        animation.AddFrame(t);

                    return animation;
            }
        }

        private static readonly string[] cached_frame_indices = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15"];

        public static Texture[] GetTextures(this ISkin? source, string componentName, WrapMode wrapModeS, WrapMode wrapModeT, bool animatable, string animationSeparator, Vector2? maxSize,
                                            out ISkin? retrievalSource)
        {
            retrievalSource = null;

            if (source == null)
                return Array.Empty<Texture>();

            Texture? firstFrameTexture = null;
            Texture? singleTexture = null;
            string frame0Name = animatable ? getFrameName(0) : string.Empty;

            // Find the first source which provides either the animated or non-animated version,
            // capturing frame 0 / the single texture during the probe to avoid duplicate lookups.
            retrievalSource = (source as ISkinSource)?.FindProvider(s =>
            {
                if (animatable)
                {
                    firstFrameTexture = s.GetTexture(frame0Name, wrapModeS, wrapModeT);
                    if (firstFrameTexture != null)
                        return true;
                }

                singleTexture = s.GetTexture(componentName, wrapModeS, wrapModeT);
                return singleTexture != null;
            }) ?? source;

            if (animatable && (firstFrameTexture != null || singleTexture == null))
            {
                firstFrameTexture ??= retrievalSource.GetTexture(frame0Name, wrapModeS, wrapModeT);

                if (firstFrameTexture != null)
                {
                    var textures = new List<Texture>(4)
                    {
                        maxSize != null ? firstFrameTexture.WithMaximumSize(maxSize.Value) : firstFrameTexture
                    };

                    for (int i = 1; true; i++)
                    {
                        var texture = retrievalSource.GetTexture(getFrameName(i), wrapModeS, wrapModeT);
                        if (texture == null)
                            break;

                        textures.Add(maxSize != null ? texture.WithMaximumSize(maxSize.Value) : texture);
                    }

                    return textures.ToArray();
                }
            }

            // If an animation was not allowed or not found, fall back to a sprite retrieval.
            singleTexture ??= retrievalSource.GetTexture(componentName, wrapModeS, wrapModeT);

            if (singleTexture != null && maxSize != null)
                singleTexture = singleTexture.WithMaximumSize(maxSize.Value);

            return singleTexture != null
                ? new[] { singleTexture }
                : Array.Empty<Texture>();

            string getFrameName(int frameIndex) =>
                (uint)frameIndex < (uint)cached_frame_indices.Length
                    ? string.Concat(componentName, animationSeparator, cached_frame_indices[frameIndex])
                    : $"{componentName}{animationSeparator}{frameIndex}";
        }

        public static Texture WithMaximumSize(this Texture texture, Vector2 maxSize)
        {
            if (texture.DisplayWidth <= maxSize.X && texture.DisplayHeight <= maxSize.Y)
                return texture;

            maxSize *= texture.ScaleAdjust;

            // Importantly, check per-axis for the minimum dimension to avoid accidentally inflating
            // textures with weird aspect ratios.
            float newWidth = Math.Min(texture.Width, maxSize.X);
            float newHeight = Math.Min(texture.Height, maxSize.Y);

            var croppedTexture = texture.Crop(new RectangleF(
                texture.Width / 2f - newWidth / 2f,
                texture.Height / 2f - newHeight / 2f,
                newWidth,
                newHeight
            ));

            croppedTexture.ScaleAdjust = texture.ScaleAdjust;
            return croppedTexture;
        }

        public static bool HasFont(this ISkin source, LegacyFont font)
        {
            return source.GetTexture($"{source.GetFontPrefix(font)}-0") != null;
        }

        public static string GetFontPrefix(this ISkin source, LegacyFont font)
        {
            switch (font)
            {
                case LegacyFont.ScoreEntry:
                    return "scoreentry";

                case LegacyFont.Score:
                    return source.GetConfig<LegacySetting, string>(LegacySetting.ScorePrefix)?.Value ?? "score";

                case LegacyFont.Combo:
                    return source.GetConfig<LegacySetting, string>(LegacySetting.ComboPrefix)?.Value ?? "score";

                case LegacyFont.HitCircle:
                    return source.GetConfig<LegacySetting, string>(LegacySetting.HitCirclePrefix)?.Value ?? "default";

                default:
                    throw new ArgumentOutOfRangeException(nameof(font));
            }
        }

        /// <summary>
        /// Returns the numeric overlap of number sprites to use.
        /// A positive number will bring the number sprites closer together, while a negative number
        /// will split them apart more.
        /// </summary>
        public static float GetFontOverlap(this ISkin source, LegacyFont font)
        {
            switch (font)
            {
                case LegacyFont.ScoreEntry:
                    return 1;

                case LegacyFont.Score:
                    return source.GetConfig<LegacySetting, float>(LegacySetting.ScoreOverlap)?.Value ?? 0f;

                case LegacyFont.Combo:
                    return source.GetConfig<LegacySetting, float>(LegacySetting.ComboOverlap)?.Value ?? 0f;

                case LegacyFont.HitCircle:
                    return source.GetConfig<LegacySetting, float>(LegacySetting.HitCircleOverlap)?.Value ?? -2f;

                default:
                    throw new ArgumentOutOfRangeException(nameof(font));
            }
        }

        public partial class SkinnableTextureAnimation : TextureAnimation
        {
            [Resolved(canBeNull: true)]
            private IAnimationTimeReference? timeReference { get; set; }

            private readonly Bindable<double> animationStartTime = new BindableDouble();

            public SkinnableTextureAnimation(bool startAtCurrentTime = true)
                : base(startAtCurrentTime)
            {
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (timeReference != null)
                {
                    Clock = timeReference.Clock;
                    animationStartTime.BindTo(timeReference.AnimationStartTime);
                }

                animationStartTime.BindValueChanged(_ => updatePlaybackPosition(), true);
            }

            private void updatePlaybackPosition()
            {
                if (timeReference == null)
                    return;

                PlaybackPosition = timeReference.Clock.CurrentTime - timeReference.AnimationStartTime.Value;
            }
        }

        /// <summary>
        /// The frame length of each frame at a 60 FPS rate.
        /// Default frame rate for legacy skin animations.
        /// </summary>
        public const double SIXTY_FRAME_TIME = 1000 / 60d;

        private static double getFrameLength(ISkin source, bool applyConfigFrameRate, Texture[] textures)
        {
            if (applyConfigFrameRate)
            {
                var iniRate = source.GetConfig<LegacySetting, int>(LegacySetting.AnimationFramerate);

                if (iniRate?.Value > 0)
                    return 1000f / iniRate.Value;

                return 1000f / textures.Length;
            }

            return SIXTY_FRAME_TIME;
        }
    }
}
