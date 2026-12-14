// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Graphics
{
    /// <summary>
    /// An explosion of textured particles based on how osu-stable randomises the explosion pattern.
    /// </summary>
    public partial class ParticleExplosion : Sprite
    {
        private readonly int particleCount;
        private readonly double duration;
        private double startTime;
        private bool hasCompleted;
        private ulong partsVersion;

        private readonly ParticlePart[] parts;

        public ParticleExplosion(Texture texture, int particleCount, double duration)
        {
            Texture = texture;
            this.particleCount = particleCount;
            this.duration = duration;
            Blending = BlendingParameters.Additive;
            parts = new ParticlePart[particleCount];
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Restart();
        }

        /// <summary>
        /// Restart the animation from the current point in time.
        /// Supports transform time offset chaining.
        /// </summary>
        public void Restart()
        {
            startTime = TransformStartTime;
            hasCompleted = false;
            this.FadeOutFromOne(duration);

            for (int i = 0; i < particleCount; i++)
                parts[i] = new ParticlePart(duration);

            partsVersion++;
            Invalidate(Invalidation.DrawNode);
        }

        protected override void Update()
        {
            base.Update();

            if (Time.Current <= startTime + duration)
            {
                hasCompleted = false;
                Invalidate(Invalidation.DrawNode);
            }
            else if (!hasCompleted)
            {
                hasCompleted = true;
                Invalidate(Invalidation.DrawNode);
            }
        }

        protected override DrawNode CreateDrawNode() => new ParticleExplosionDrawNode(this);

        private class ParticleExplosionDrawNode : SpriteDrawNode
        {
            private ParticlePart[] parts = Array.Empty<ParticlePart>();
            private ulong lastPartsVersion;

            private ParticleExplosion source => (ParticleExplosion)Source;

            private double startTime;
            private double duration;
            private double currentTime;
            private Vector2 sourceSize;

            public ParticleExplosionDrawNode(Sprite source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                if (parts.Length != source.particleCount)
                    parts = new ParticlePart[source.particleCount];

                if (lastPartsVersion != source.partsVersion)
                {
                    Array.Copy(source.parts, parts, source.particleCount);
                    lastPartsVersion = source.partsVersion;
                }

                sourceSize = source.Size;
                startTime = source.startTime;
                duration = source.duration;
                currentTime = source.Time.Current;
            }

            protected override void Blit(IRenderer renderer)
            {
                double time = currentTime - startTime;
                if (time < 0 || time >= duration)
                    return;

                float halfWidth = Texture.DisplayWidth * 0.5f;
                float halfHeight = Texture.DisplayHeight * 0.5f;
                float srcX = sourceSize.X;
                float srcY = sourceSize.Y;
                var baseColour = DrawColourInfo.Colour;
                var inflation = new Vector2(InflationAmount.X / DrawRectangle.Width, InflationAmount.Y / DrawRectangle.Height);
                var matrix = DrawInfo.Matrix;

                Vector2 deltaX = new Vector2(halfWidth * matrix.Row0.X, halfWidth * matrix.Row0.Y);
                Vector2 deltaY = new Vector2(halfHeight * matrix.Row1.X, halfHeight * matrix.Row1.Y);
                Vector2 xBasis = new Vector2(srcX * matrix.Row0.X, srcX * matrix.Row0.Y);
                Vector2 yBasis = new Vector2(srcY * matrix.Row1.X, srcY * matrix.Row1.Y);
                Vector2 screenOrigin = new Vector2(matrix.Row2.X, matrix.Row2.Y) + (xBasis + yBasis) * 0.5f;

                ReadOnlySpan<ParticlePart> partsSpan = parts.AsSpan();

                for (int i = 0; i < partsSpan.Length; i++)
                {
                    ref readonly var p = ref partsSpan[i];
                    float progress = (float)(time * p.InvDuration);
                    if (progress >= 1f)
                        continue;

                    float alpha = 1f - progress;
                    Vector2 screenCenter = screenOrigin + (xBasis * p.ScaledDirection.X + yBasis * p.ScaledDirection.Y) * progress;

                    var quad = new Quad(
                        screenCenter - deltaX - deltaY,
                        screenCenter + deltaX - deltaY,
                        screenCenter - deltaX + deltaY,
                        screenCenter + deltaX + deltaY
                    );

                    renderer.DrawQuad(Texture, quad, baseColour.MultiplyAlpha(alpha),
                        inflationPercentage: inflation,
                        textureCoords: TextureCoords);
                }
            }

            protected override bool CanDrawOpaqueInterior => false;
        }

        private readonly struct ParticlePart
        {
            public readonly double InvDuration;
            public readonly Vector2 ScaledDirection;

            public ParticlePart(double availableDuration)
            {
                float distance = RNG.NextSingle(0.5f);
                InvDuration = 1.0 / RNG.NextDouble(availableDuration / 3, availableDuration);
                float direction = RNG.NextSingle(0, MathF.PI * 2);
                (float sin, float cos) = MathF.SinCos(direction);
                ScaledDirection = new Vector2(sin * distance, cos * distance);
            }
        }
    }
}
