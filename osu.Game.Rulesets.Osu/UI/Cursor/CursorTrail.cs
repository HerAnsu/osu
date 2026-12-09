// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.Visualisation;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Timing;
using osuTK;
using osuTK.Graphics;
using osuTK.Graphics.ES30;

namespace osu.Game.Rulesets.Osu.UI.Cursor
{
    [DrawVisualiserHidden]
    public partial class CursorTrail : Drawable, IRequireHighFrequencyMousePosition
    {
        private const int max_sprites = 2048;

        /// <summary>
        /// An exponentiating factor to ease the trail fade.
        /// </summary>
        protected virtual float FadeExponent => 1.7f;

        /// <summary>
        /// The scale used on creation of a new trail part.
        /// </summary>
        public Vector2 NewPartScale { get; set; } = Vector2.One;

        /// <summary>
        /// The rotation (in degrees) to apply to trail parts when <see cref="AllowPartRotation"/> is <c>true</c>.
        /// </summary>
        public float PartRotation { get; set; }

        /// <summary>
        /// Whether to rotate trail parts based on the value of <see cref="PartRotation"/>.
        /// </summary>
        protected bool AllowPartRotation { get; set; }

        private Vector2 cursorScale = Vector2.One;

        public Vector2 CursorScale
        {
            get => cursorScale;
            set
            {
                cursorScale = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        /// <summary>
        /// The trail part texture origin.
        /// </summary>
        protected Anchor TrailOrigin
        {
            get => trailOrigin;
            set
            {
                trailOrigin = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private readonly TrailPart[] parts = new TrailPart[max_sprites];
        private Anchor trailOrigin = Anchor.Centre;
        private int currentIndex;
        private int oldestActiveIndex;
        private int activeCount;
        private bool hadActivePartsLastFrame;
        private IShader shader;
        private double timeOffset;
        private float time;

        public CursorTrail()
        {
            // as we are currently very dependent on having a running clock, let's make our own clock for the time being.
            Clock = new FramedClock();

            RelativeSizeAxes = Axes.Both;

            for (int i = 0; i < max_sprites; i++)
            {
                // -1 signals that the part is unusable, and should not be drawn
                parts[i].InvalidationID = -1;
            }
        }

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            texture ??= renderer.WhitePixel;
            shader = shaders.Load(@"CursorTrail", FragmentShaderDescriptor.TEXTURE);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            resetTime();
        }

        private Texture texture;

        public Texture Texture
        {
            get => texture;
            set
            {
                if (texture == value)
                    return;

                texture = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        /// <summary>
        /// The amount of time to fade the cursor trail pieces.
        /// </summary>
        protected virtual double FadeDuration => 300;

        public override bool IsPresent => true;

        protected override void Update()
        {
            base.Update();

            const int fade_clock_reset_threshold = 1000000;

            time = (float)((Time.Current - timeOffset) / FadeDuration);

            // Prune expired parts from the head of the ring buffer before copying or resetting time.
            while (activeCount > 0 && time - parts[oldestActiveIndex].Time >= 1)
            {
                parts[oldestActiveIndex].InvalidationID = -1;
                oldestActiveIndex = (oldestActiveIndex + 1) & (max_sprites - 1);
                activeCount--;
            }

            if (time > fade_clock_reset_threshold)
                resetTime();

            if (activeCount > 0)
            {
                hadActivePartsLastFrame = true;
                Invalidate(Invalidation.DrawNode);
            }
            else if (hadActivePartsLastFrame)
            {
                hadActivePartsLastFrame = false;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private void resetTime()
        {
            for (int i = 0; i < activeCount; ++i)
            {
                int idx = (oldestActiveIndex + i) & (max_sprites - 1);
                parts[idx].Time -= time;

                if (parts[idx].InvalidationID != -1)
                    ++parts[idx].InvalidationID;
            }

            time = 0;
            timeOffset = Time.Current;
        }

        /// <summary>
        /// Whether to interpolate mouse movements and add trail pieces at intermediate points.
        /// </summary>
        protected virtual bool InterpolateMovements => true;

        protected virtual float IntervalMultiplier => 1.0f;
        protected virtual bool AvoidDrawingNearCursor => false;

        private Vector2? lastPosition;
        private readonly InputResampler resampler = new InputResampler();

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true;

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            AddTrail(e.ScreenSpaceMousePosition);
            return base.OnMouseMove(e);
        }

        protected void AddTrail(Vector2 position)
        {
            position = ToLocalSpace(position);

            if (InterpolateMovements)
            {
                if (!lastPosition.HasValue)
                {
                    lastPosition = position;
                    resampler.AddPosition(lastPosition.Value);
                    return;
                }

                foreach (Vector2 pos2 in resampler.AddPosition(position))
                {
                    Trace.Assert(lastPosition.HasValue);

                    Vector2 pos1 = lastPosition.Value;
                    Vector2 diff = pos2 - pos1;
                    float distance = diff.Length;
                    Vector2 direction = diff / distance;

                    float interval = Texture.DisplayWidth * CursorScale.X / 2.5f * IntervalMultiplier;
                    float stopAt = distance - (AvoidDrawingNearCursor ? interval : 0);

                    for (float d = interval; d < stopAt; d += interval)
                    {
                        lastPosition = pos1 + direction * d;
                        addPart(lastPosition.Value);
                    }
                }
            }
            else
            {
                lastPosition = position;
                addPart(lastPosition.Value);
            }
        }

        private void addPart(Vector2 localSpacePosition)
        {
            parts[currentIndex].Position = localSpacePosition;
            parts[currentIndex].Time = time + 1;
            parts[currentIndex].Scale = NewPartScale;
            ++parts[currentIndex].InvalidationID;

            currentIndex = (currentIndex + 1) & (max_sprites - 1);

            if (activeCount < max_sprites)
                activeCount++;
            else
                oldestActiveIndex = currentIndex;

            hadActivePartsLastFrame = true;
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new TrailDrawNode(this);

        private struct TrailPart
        {
            public Vector2 Position;
            public float Time;
            public Vector2 Scale;
            public long InvalidationID;
        }

        private class TrailDrawNode : DrawNode
        {
            protected new CursorTrail Source => (CursorTrail)base.Source;

            private IShader shader;
            private Texture texture;

            private float time;
            private float fadeExponent;
            private float angle;
            private Vector2 cursorScale;

            private readonly TrailPart[] parts = new TrailPart[max_sprites];
            private int partCount;
            private Vector2 originPosition;

            private IVertexBatch<TexturedTrailVertex> vertexBatch;

            public TrailDrawNode(CursorTrail source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                shader = Source.shader;
                texture = Source.texture;
                time = Source.time;
                fadeExponent = Source.FadeExponent;
                angle = Source.AllowPartRotation ? float.DegreesToRadians(Source.PartRotation) : 0;
                cursorScale = Source.cursorScale;

                originPosition = Vector2.Zero;

                if (Source.TrailOrigin.HasFlag(Anchor.x1))
                    originPosition.X = 0.5f;
                else if (Source.TrailOrigin.HasFlag(Anchor.x2))
                    originPosition.X = 1f;

                if (Source.TrailOrigin.HasFlag(Anchor.y1))
                    originPosition.Y = 0.5f;
                else if (Source.TrailOrigin.HasFlag(Anchor.y2))
                    originPosition.Y = 1f;

                partCount = Source.activeCount;

                if (partCount > 0)
                {
                    int start = Source.oldestActiveIndex;
                    int firstLen = Math.Min(partCount, max_sprites - start);
                    Array.Copy(Source.parts, start, parts, 0, firstLen);

                    int remaining = partCount - firstLen;
                    if (remaining > 0)
                        Array.Copy(Source.parts, 0, parts, firstLen, remaining);
                }
            }

            private IUniformBuffer<CursorTrailParameters> cursorTrailParameters;

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (partCount == 0)
                    return;

                bool hasActiveParts = false;
                for (int i = 0; i < partCount; i++)
                {
                    ref readonly var part = ref parts[i];
                    if (part.InvalidationID != -1 && time - part.Time < 1)
                    {
                        hasActiveParts = true;
                        break;
                    }
                }

                if (!hasActiveParts)
                    return;

                vertexBatch ??= renderer.CreateQuadBatch<TexturedTrailVertex>(max_sprites, 1);

                cursorTrailParameters ??= renderer.CreateUniformBuffer<CursorTrailParameters>();
                var newParams = new CursorTrailParameters
                {
                    FadeClock = time,
                    FadeExponent = fadeExponent
                };
                if (!cursorTrailParameters.Data.Equals(newParams))
                    cursorTrailParameters.Data = newParams;

                shader.Bind();
                shader.BindUniformBlock("m_CursorTrailParameters", cursorTrailParameters);

                texture.Bind();

                RectangleF textureRect = texture.GetTextureRect();

                renderer.PushLocalMatrix(DrawInfo.Matrix);

                float widthBase = texture.DisplayWidth * cursorScale.X;
                float heightBase = texture.DisplayHeight * cursorScale.Y;

                float leftFactor = -widthBase * originPosition.X;
                float rightFactor = widthBase * (1 - originPosition.X);
                float bottomFactor = heightBase * (1 - originPosition.Y);
                float topFactor = -heightBase * originPosition.Y;

                Color4 colourBL = DrawColourInfo.Colour.BottomLeft.Linear;
                Color4 colourBR = DrawColourInfo.Colour.BottomRight.Linear;
                Color4 colourTR = DrawColourInfo.Colour.TopRight.Linear;
                Color4 colourTL = DrawColourInfo.Colour.TopLeft.Linear;

                Vector2 texBL = textureRect.BottomLeft;
                Vector2 texBR = textureRect.BottomRight;
                Vector2 texTR = textureRect.TopRight;
                Vector2 texTL = textureRect.TopLeft;
                Vector4 texRect = new Vector4(0, 0, 1, 1);

                if (angle == 0)
                {
                    for (int i = 0; i < partCount; i++)
                    {
                        ref readonly var part = ref parts[i];
                        if (part.InvalidationID == -1 || time - part.Time >= 1)
                            continue;

                        float scaleX = part.Scale.X;
                        float scaleY = part.Scale.Y;
                        float px = part.Position.X;
                        float py = part.Position.Y;

                        float l = px + leftFactor * scaleX;
                        float r = px + rightFactor * scaleX;
                        float b = py + bottomFactor * scaleY;
                        float t = py + topFactor * scaleY;
                        float partTime = part.Time;

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(l, b),
                            TexturePosition = texBL,
                            TextureRect = texRect,
                            Colour = colourBL,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(r, b),
                            TexturePosition = texBR,
                            TextureRect = texRect,
                            Colour = colourBR,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(r, t),
                            TexturePosition = texTR,
                            TextureRect = texRect,
                            Colour = colourTR,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(l, t),
                            TexturePosition = texTL,
                            TextureRect = texRect,
                            Colour = colourTL,
                            Time = partTime
                        });
                    }
                }
                else
                {
                    (float sin, float cos) = MathF.SinCos(angle);

                    for (int i = 0; i < partCount; i++)
                    {
                        ref readonly var part = ref parts[i];
                        if (part.InvalidationID == -1 || time - part.Time >= 1)
                            continue;

                        float scaleX = part.Scale.X;
                        float scaleY = part.Scale.Y;
                        float left = leftFactor * scaleX;
                        float right = rightFactor * scaleX;
                        float bottom = bottomFactor * scaleY;
                        float top = topFactor * scaleY;
                        Vector2 pos = part.Position;
                        float partTime = part.Time;

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(left * cos - bottom * sin, left * sin + bottom * cos) + pos,
                            TexturePosition = texBL,
                            TextureRect = texRect,
                            Colour = colourBL,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(right * cos - bottom * sin, right * sin + bottom * cos) + pos,
                            TexturePosition = texBR,
                            TextureRect = texRect,
                            Colour = colourBR,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(right * cos - top * sin, right * sin + top * cos) + pos,
                            TexturePosition = texTR,
                            TextureRect = texRect,
                            Colour = colourTR,
                            Time = partTime
                        });

                        vertexBatch.Add(new TexturedTrailVertex
                        {
                            Position = new Vector2(left * cos - top * sin, left * sin + top * cos) + pos,
                            TexturePosition = texTL,
                            TextureRect = texRect,
                            Colour = colourTL,
                            Time = partTime
                        });
                    }
                }

                renderer.PopLocalMatrix();

                vertexBatch.Draw();
                shader.Unbind();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                vertexBatch?.Dispose();
                cursorTrailParameters?.Dispose();
            }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            private record struct CursorTrailParameters
            {
                public UniformFloat FadeClock;
                public UniformFloat FadeExponent;
                private readonly UniformPadding8 pad1;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct TexturedTrailVertex : IEquatable<TexturedTrailVertex>, IVertex
        {
            [VertexMember(2, VertexAttribPointerType.Float)]
            public Vector2 Position;

            [VertexMember(4, VertexAttribPointerType.Float)]
            public Color4 Colour;

            [VertexMember(2, VertexAttribPointerType.Float)]
            public Vector2 TexturePosition;

            [VertexMember(4, VertexAttribPointerType.Float)]
            public Vector4 TextureRect;

            [VertexMember(1, VertexAttribPointerType.Float)]
            public float Time;

            public bool Equals(TexturedTrailVertex other)
            {
                return Position.Equals(other.Position)
                       && TexturePosition.Equals(other.TexturePosition)
                       && Colour.Equals(other.Colour)
                       && Time.Equals(other.Time);
            }
        }
    }
}
