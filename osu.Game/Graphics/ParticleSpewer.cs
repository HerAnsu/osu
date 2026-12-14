// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Graphics
{
    public abstract partial class ParticleSpewer : Sprite
    {
        private readonly FallingParticle[] particles;
        private int currentIndex;
        private double? lastParticleAdded;
        private bool wasActiveOrHasParticles;
        private ulong particlesVersion;

        private readonly double timeBetweenSpawns;
        private readonly double maxDuration;

        /// <summary>
        /// Determines whether particles are being spawned.
        /// </summary>
        public readonly BindableBool Active = new BindableBool();

        public override bool IsPresent => base.IsPresent && hasActiveParticles;

        protected virtual bool CanSpawnParticles => true;
        protected virtual float ParticleGravity => 0;

        private bool hasActiveParticles => Active.Value || (lastParticleAdded + maxDuration) > Time.Current;

        protected ParticleSpewer(Texture texture, int perSecond, double maxDuration)
        {
            Texture = texture;
            Blending = BlendingParameters.Additive;

            particles = new FallingParticle[perSecond * (int)Math.Ceiling(maxDuration / 1000)];

            timeBetweenSpawns = 1000f / perSecond;
            this.maxDuration = maxDuration;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Active.BindValueChanged(active =>
            {
                // ensure that particles can be spawned immediately after the spewer becomes active.
                if (active.NewValue)
                    lastParticleAdded = null;
            });
        }

        protected override void Update()
        {
            base.Update();

            bool active = hasActiveParticles;

            if (active)
            {
                wasActiveOrHasParticles = true;
                Invalidate(Invalidation.DrawNode);
            }
            else if (wasActiveOrHasParticles)
            {
                wasActiveOrHasParticles = false;
                Invalidate(Invalidation.DrawNode);
            }

            if (!Active.Value || !CanSpawnParticles)
                return;

            if (lastParticleAdded == null)
            {
                lastParticleAdded = Time.Current;
                spawnParticle();
                return;
            }

            double timeElapsed = Time.Current - lastParticleAdded.Value;

            // Avoid spawning too many particles if a long amount of time has passed.
            if (Math.Abs(timeElapsed) > maxDuration)
            {
                lastParticleAdded = Time.Current;
                spawnParticle();
                return;
            }

            Debug.Assert(lastParticleAdded != null);

            for (int i = 0; i < timeElapsed / timeBetweenSpawns; i++)
            {
                lastParticleAdded += timeBetweenSpawns;
                spawnParticle();
            }
        }

        private void spawnParticle()
        {
            Debug.Assert(lastParticleAdded != null);

            var newParticle = CreateParticle();

            newParticle.StartTime = (float)lastParticleAdded.Value;

            particles[currentIndex] = newParticle;

            currentIndex = (currentIndex + 1) % particles.Length;
            particlesVersion++;
        }

        /// <summary>
        /// Called each time a new particle should be spawned.
        /// </summary>
        protected virtual FallingParticle CreateParticle() => new FallingParticle();

        protected override DrawNode CreateDrawNode() => new ParticleSpewerDrawNode(this);

        #region DrawNode

        private class ParticleSpewerDrawNode : SpriteDrawNode
        {
            private readonly FallingParticle[] particles;
            private ulong lastParticlesVersion;

            protected new ParticleSpewer Source => (ParticleSpewer)base.Source;

            private readonly float maxDuration;

            private float currentTime;
            private float gravity;
            private Axes relativePositionAxes;
            private Vector2 sourceSize;

            public ParticleSpewerDrawNode(ParticleSpewer source)
                : base(source)
            {
                particles = new FallingParticle[Source.particles.Length];
                maxDuration = (float)Source.maxDuration;
            }

            public override void ApplyState()
            {
                base.ApplyState();

                if (lastParticlesVersion != Source.particlesVersion)
                {
                    Array.Copy(Source.particles, particles, particles.Length);
                    lastParticlesVersion = Source.particlesVersion;
                }

                currentTime = (float)Source.Time.Current;
                gravity = Source.ParticleGravity;
                relativePositionAxes = Source.RelativePositionAxes;
                sourceSize = Source.DrawSize;
            }

            protected override void Blit(IRenderer renderer)
            {
                float halfTexW = Texture.DisplayWidth * 0.5f;
                float halfTexH = Texture.DisplayHeight * 0.5f;
                bool relX = (relativePositionAxes & Axes.X) != 0;
                bool relY = (relativePositionAxes & Axes.Y) != 0;
                float srcX = sourceSize.X;
                float srcY = sourceSize.Y;
                float invMaxDuration = 1f / maxDuration;
                float gravityInvMax = gravity * invMaxDuration;
                var baseColour = DrawColourInfo.Colour;
                var inflation = new Vector2(InflationAmount.X / DrawRectangle.Width, InflationAmount.Y / DrawRectangle.Height);
                var matrix = DrawInfo.Matrix;
                float m11 = matrix.Row0.X, m12 = matrix.Row0.Y;
                float m21 = matrix.Row1.X, m22 = matrix.Row1.Y;
                float m31 = matrix.Row2.X, m32 = matrix.Row2.Y;

                for (int i = 0; i < particles.Length; i++)
                {
                    ref readonly var p = ref particles[i];
                    if (p.Duration == 0)
                        continue;

                    float timeSinceStart = currentTime - p.StartTime;

                    // ignore particles from the future.
                    // these can appear when seeking in replays.
                    if (timeSinceStart < 0) continue;

                    float progress = Math.Clamp(timeSinceStart / p.Duration, 0f, 1f);
                    float alpha = 1f - progress;
                    if (alpha <= 0) continue;

                    float timeRatio = timeSinceStart * invMaxDuration;
                    float posX = p.StartPosition.X + p.Velocity.X * timeRatio;
                    float posY = p.StartPosition.Y + (p.Velocity.Y + gravityInvMax * p.Duration * progress) * timeRatio;
                    if (relX) posX *= srcX;
                    if (relY) posY *= srcY;

                    float scale = 1f + (p.EndScale - 1f) * progress;
                    float hw = halfTexW * scale;
                    float hh = halfTexH * scale;

                    float angle = p.StartAngle + (p.EndAngle - p.StartAngle) * progress;
                    (float sin, float cos) = MathF.SinCos(angle);

                    float dxCos = hw * cos;
                    float dxSin = hw * sin;
                    float dyCos = hh * cos;
                    float dySin = hh * sin;

                    Vector2 rx = new Vector2(dxCos * m11 - dxSin * m21, dxCos * m12 - dxSin * m22);
                    Vector2 ry = new Vector2(dySin * m11 + dyCos * m21, dySin * m12 + dyCos * m22);
                    Vector2 screenCenter = new Vector2(posX * m11 + posY * m21 + m31, posX * m12 + posY * m22 + m32);

                    var quad = new Quad(
                        screenCenter - rx - ry,
                        screenCenter + rx - ry,
                        screenCenter - rx + ry,
                        screenCenter + rx + ry
                    );

                    renderer.DrawQuad(Texture, quad, baseColour.MultiplyAlpha(alpha),
                        inflationPercentage: inflation,
                        textureCoords: TextureCoords);
                }
            }

            protected override bool CanDrawOpaqueInterior => false;
        }

        #endregion

        protected struct FallingParticle
        {
            public float StartTime;
            public Vector2 StartPosition;
            public Vector2 Velocity;
            public float Duration;
            public float StartAngle;
            public float EndAngle;
            public float EndScale;

            public float AlphaAtTime(float timeSinceStart) => 1 - progressAtTime(timeSinceStart);

            public float ScaleAtTime(float timeSinceStart) => (float)Interpolation.Lerp(1, EndScale, progressAtTime(timeSinceStart));

            public float AngleAtTime(float timeSinceStart) => (float)Interpolation.Lerp(StartAngle, EndAngle, progressAtTime(timeSinceStart));

            public Vector2 PositionAtTime(float timeSinceStart, float gravity, float maxDuration)
            {
                float progress = progressAtTime(timeSinceStart);
                var currentGravity = new Vector2(0, gravity * Duration / maxDuration * progress);

                return StartPosition + (Velocity + currentGravity) * timeSinceStart / maxDuration;
            }

            private float progressAtTime(float timeSinceStart) => Math.Clamp(timeSinceStart / Duration, 0, 1);
        }
    }
}
