// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Toolkit.HighPerformance;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Graphics.Backgrounds
{
    public partial class Triangles : Drawable
    {
        private const float triangle_size = 100;
        private const float base_velocity = 50;

        /// <summary>
        /// sqrt(3) / 2
        /// </summary>
        private const float equilateral_triangle_ratio = 0.866f;

        private Color4 colourLight = Color4.White;

        public Color4 ColourLight
        {
            get => colourLight;
            set
            {
                if (colourLight == value) return;

                colourLight = value;
                updateColours();
            }
        }

        private Color4 colourDark = Color4.Black;

        public Color4 ColourDark
        {
            get => colourDark;
            set
            {
                if (colourDark == value) return;

                colourDark = value;
                updateColours();
            }
        }

        /// <summary>
        /// Whether we should create new triangles as others expire.
        /// </summary>
        protected virtual bool CreateNewTriangles => true;

        /// <summary>
        /// The amount of triangles we want compared to the default distribution.
        /// </summary>
        public float SpawnRatio { get; set; } = 1;

        private readonly BindableFloat triangleScale = new BindableFloat(1f);

        public float TriangleScale
        {
            get => triangleScale.Value;
            set => triangleScale.Value = value;
        }

        private Axes clampAxes = Axes.Both;

        /// <summary>
        /// Controls on which <see cref="Axes"/> the portion of triangles that falls within this <see cref="Drawable"/>'s
        /// shape is drawn to the screen. Default is Axes.Both.
        /// </summary>
        public Axes ClampAxes
        {
            get => clampAxes;
            set
            {
                if (clampAxes == value)
                    return;

                clampAxes = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        /// <summary>
        /// Whether we should drop-off alpha values of triangles more quickly to improve
        /// the visual appearance of fading. This defaults to on as it is generally more
        /// aesthetically pleasing, but should be turned off in buffered containers.
        /// </summary>
        public bool HideAlphaDiscrepancies = true;

        /// <summary>
        /// The relative velocity of the triangles. Default is 1.
        /// </summary>
        public float Velocity = 1;

        private readonly List<TriangleParticle> parts = new List<TriangleParticle>();

        private float lastAdjustedAlpha = float.NaN;
        private Random stableRandom;
        private IShader shader;
        private Texture texture;

        /// <summary>
        /// Construct a new triangle visualisation.
        /// </summary>
        /// <param name="seed">An optional seed to stabilise random positions / attributes. Note that this does not guarantee stable playback when seeking in time.</param>
        public Triangles(int? seed = null)
        {
            if (seed != null)
                stableRandom = new Random(seed.Value);
        }

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            texture = renderer.WhitePixel;
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "TriangleBorder");
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            triangleScale.BindValueChanged(_ => Reset(), true);
        }

        protected override void Update()
        {
            base.Update();

            if (parts.Count == 0)
                return;

            float elapsedSeconds = (float)Time.Elapsed / 1000;

            if (elapsedSeconds == 0)
                return;

            float adjustedAlpha;
            if (HideAlphaDiscrepancies)
            {
                // Cubically scale alpha to make it drop off more sharply.
                float alpha = DrawColourInfo.Colour.AverageColour.Linear.A;
                adjustedAlpha = alpha * alpha * alpha;
            }
            else
            {
                adjustedAlpha = 1;
            }

            float drawHeight = DrawHeight;
            if (drawHeight <= 0)
                return;

            if (Velocity == 0 && adjustedAlpha == lastAdjustedAlpha)
                return;

            lastAdjustedAlpha = adjustedAlpha;

            // Since position is relative, the velocity needs to scale inversely with DrawHeight.
            // Since we will later multiply by the scale of individual triangles we normalize by
            // dividing by triangleScale.
            float invDrawHeight = 1f / drawHeight;
            float movedDistance = -elapsedSeconds * Velocity * base_velocity * invDrawHeight / TriangleScale;
            float bottomFactor = triangle_size * equilateral_triangle_ratio * invDrawHeight;
            bool createNew = CreateNewTriangles;

            var span = CollectionsMarshal.AsSpan(parts);
            int removeCount = 0;

            for (int i = 0; i < span.Length; i++)
            {
                ref var particle = ref span[i];

                // Scale moved distance by the size of the triangle. Smaller triangles should move more slowly.
                float newY = particle.Position.Y + Math.Max(0.5f, particle.Scale) * movedDistance;
                float bottomY = newY + particle.Scale * bottomFactor;

                if (bottomY < 0)
                {
                    if (!createNew)
                    {
                        removeCount++;
                        continue;
                    }

                    particle.Position = getRandomPosition(false, particle.Scale);
                }
                else
                {
                    particle.Position.Y = newY;
                }

                particle.Colour.A = adjustedAlpha;

                if (removeCount > 0)
                    span[i - removeCount] = particle;
            }

            if (removeCount > 0)
                parts.RemoveRange(parts.Count - removeCount, removeCount);

            Invalidate(Invalidation.DrawNode);
        }

        /// <summary>
        /// Clears and re-initialises triangles according to a given seed.
        /// </summary>
        /// <param name="seed">An optional seed to stabilise random positions / attributes. Note that this does not guarantee stable playback when seeking in time.</param>
        public void Reset(int? seed = null)
        {
            if (seed != null)
                stableRandom = new Random(seed.Value);

            // Limited by the maximum size of QuadVertexBuffer for safety.
            const int max_triangles = ushort.MaxValue / (IRenderer.VERTICES_PER_QUAD + 2);

            AimCount = (int)Math.Min(max_triangles, DrawWidth * DrawHeight * 0.002f / (TriangleScale * TriangleScale) * SpawnRatio);

            if (parts.Count == AimCount)
            {
                var span = parts.AsSpan();

                for (int i = 0; i < span.Length; i++)
                    span[i].Position = getRandomPosition(true, span[i].Scale);
            }
            else
            {
                parts.Clear();

                for (int i = 0; i < AimCount; i++)
                    parts.Add(createTriangle(true));

                parts.Sort(Comparer<TriangleParticle>.Default);
            }

            lastAdjustedAlpha = float.NaN;
            Invalidate(Invalidation.DrawNode);
        }

        protected int AimCount { get; private set; }

        private TriangleParticle createTriangle(bool randomY)
        {
            TriangleParticle particle = CreateTriangle();

            particle.Position = getRandomPosition(randomY, particle.Scale);
            particle.ColourShade = nextRandom();
            particle.Colour = CreateTriangleShade(particle.ColourShade);

            return particle;
        }

        private Vector2 getRandomPosition(bool randomY, float scale)
        {
            float y = 1;

            if (randomY)
            {
                // since triangles are drawn from the top - allow them to be positioned a bit above the screen
                float maxOffset = triangle_size * scale * equilateral_triangle_ratio / DrawHeight;
                y = Interpolation.ValueAt(nextRandom(), -maxOffset, 1f, 0f, 1f);
            }

            return new Vector2(nextRandom(), y);
        }

        /// <summary>
        /// Creates a triangle particle with a random scale.
        /// </summary>
        /// <returns>The triangle particle.</returns>
        protected virtual TriangleParticle CreateTriangle()
        {
            const float std_dev = 0.16f;
            const float mean = 0.5f;

            float u1 = 1 - nextRandom(); //uniform(0,1] random floats
            float u2 = 1 - nextRandom();
            float randStdNormal = MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Sin(2.0f * MathF.PI * u2); // random normal(0,1)
            float scale = MathF.Max(TriangleScale * (mean + std_dev * randStdNormal), 0.1f); // random normal(mean,stdDev^2)

            return new TriangleParticle { Scale = scale };
        }

        /// <summary>
        /// Creates a shade of colour for the triangles.
        /// </summary>
        /// <returns>The colour.</returns>
        protected virtual Color4 CreateTriangleShade(float shade) => Interpolation.ValueAt(shade, colourDark, colourLight, 0, 1);

        private void updateColours()
        {
            var span = CollectionsMarshal.AsSpan(parts);
            for (int i = 0; i < span.Length; i++)
                span[i].Colour = CreateTriangleShade(span[i].ColourShade);

            lastAdjustedAlpha = float.NaN;
            Invalidate(Invalidation.DrawNode);
        }

        private float nextRandom() => (float)(stableRandom?.NextDouble() ?? RNG.NextSingle());

        protected override DrawNode CreateDrawNode() => new TrianglesDrawNode(this);

        private class TrianglesDrawNode : DrawNode
        {
            private const float fill = 1f;

            protected new Triangles Source => (Triangles)base.Source;

            private IShader shader;
            private Texture texture;
            private Axes clampAxes;

            private readonly List<TriangleParticle> parts = new List<TriangleParticle>();
            private readonly Vector2 triangleSize = new Vector2(1f, equilateral_triangle_ratio) * triangle_size;

            private Vector2 size;

            public TrianglesDrawNode(Triangles source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                shader = Source.shader;
                texture = Source.texture;
                size = Source.DrawSize;
                clampAxes = Source.ClampAxes;

                parts.Clear();
                parts.AddRange(CollectionsMarshal.AsSpan(Source.parts));
            }

            private static readonly RectangleF unit_rect = new RectangleF(0, 0, 1, 1);

            private static readonly TriangleBorderData default_border_data = new TriangleBorderData
            {
                Thickness = fill,
                // Due to triangles having various sizes we would need to set a different "TexelSize" value for each of them, which is insanely expensive, thus we should use one single value.
                // TexelSize computed for an average triangle (size 100) will result in big triangles becoming blurry, so we may just use 0 for all of them.
                TexelSize = 0
            };

            private IUniformBuffer<TriangleBorderData> borderDataBuffer;

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (parts.Count == 0 || fill == 0 || size.X <= 0 || size.Y <= 0)
                    return;

                borderDataBuffer ??= renderer.CreateUniformBuffer<TriangleBorderData>();
                if (!borderDataBuffer.Data.Equals(default_border_data))
                    borderDataBuffer.Data = default_border_data;

                shader.Bind();
                shader.BindUniformBlock(@"m_BorderData", borderDataBuffer);

                var matrix = DrawInfo.Matrix;
                Vector2 origin = new Vector2(matrix.Row2.X, matrix.Row2.Y);
                Vector2 xBasis = new Vector2(matrix.Row0.X * size.X, matrix.Row0.Y * size.X);
                Vector2 yBasis = new Vector2(matrix.Row1.X * size.Y, matrix.Row1.Y * size.Y);

                var baseColour = DrawColourInfo.Colour;
                float baseRelX = triangleSize.X / size.X;
                float halfBaseRelX = baseRelX * 0.5f;
                float baseRelY = triangleSize.Y / size.Y;
                float invBaseRelX = size.X / triangleSize.X;
                float invBaseRelY = size.Y / triangleSize.Y;
                bool clampX = (clampAxes & Axes.X) != 0;
                bool clampY = (clampAxes & Axes.Y) != 0;

                ReadOnlySpan<TriangleParticle> partsSpan = CollectionsMarshal.AsSpan(parts);

                for (int i = 0; i < partsSpan.Length; i++)
                {
                    ref readonly var particle = ref partsSpan[i];
                    float scale = particle.Scale;
                    float relW = baseRelX * scale;
                    float relH = baseRelY * scale;

                    float tlX = particle.Position.X - halfBaseRelX * scale;
                    float tlY = particle.Position.Y;

                    float cx = tlX;
                    float cw = relW;
                    if (clampX)
                    {
                        cx = Math.Clamp(tlX, 0f, 1f);
                        cw = Math.Clamp(tlX + relW, 0f, 1f) - cx;
                        if (cw <= 0f)
                            continue;
                    }
                    else if (cw <= 0f)
                    {
                        continue;
                    }

                    float cy = tlY;
                    float ch = relH;
                    if (clampY)
                    {
                        cy = Math.Clamp(tlY, 0f, 1f);
                        ch = Math.Clamp(tlY + relH, 0f, 1f) - cy;
                        if (ch <= 0f)
                            continue;
                    }
                    else if (ch <= 0f)
                    {
                        continue;
                    }

                    Vector2 tl = origin + xBasis * cx + yBasis * cy;
                    Vector2 dx = xBasis * cw;
                    Vector2 dy = yBasis * ch;

                    var drawQuad = new Quad(tl, tl + dx, tl + dy, tl + dx + dy);

                    ColourInfo colourInfo = baseColour;
                    colourInfo.ApplyChild(particle.Colour);

                    float invScale = 1f / scale;
                    float invRelX = invBaseRelX * invScale;
                    float invRelY = invBaseRelY * invScale;

                    RectangleF textureCoords = new RectangleF(
                        (cx - tlX) * invRelX,
                        (cy - tlY) * invRelY,
                        cw * invRelX,
                        ch * invRelY
                    );

                    renderer.DrawQuad(texture, drawQuad, colourInfo, unit_rect, textureCoords: textureCoords);
                }

                shader.Unbind();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                borderDataBuffer?.Dispose();
            }
        }

        protected struct TriangleParticle : IComparable<TriangleParticle>
        {
            /// <summary>
            /// The position of the top vertex of the triangle.
            /// </summary>
            public Vector2 Position;

            /// <summary>
            /// The colour shade of the triangle.
            /// This is needed for colour recalculation of visible triangles when <see cref="ColourDark"/> or <see cref="ColourLight"/> is changed.
            /// </summary>
            public float ColourShade;

            /// <summary>
            /// The colour of the triangle.
            /// </summary>
            public Color4 Colour;

            /// <summary>
            /// The scale of the triangle.
            /// </summary>
            public float Scale;

            /// <summary>
            /// Compares two <see cref="TriangleParticle"/>s. This is a reverse comparer because when the
            /// triangles are added to the particles list, they should be drawn from largest to smallest
            /// such that the smaller triangles appear on top.
            /// </summary>
            /// <param name="other"></param>
            public int CompareTo(TriangleParticle other) => other.Scale.CompareTo(Scale);
        }
    }
}
