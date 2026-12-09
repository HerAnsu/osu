// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Graphics.Backgrounds
{
    public partial class TrianglesV2 : Drawable
    {
        private const float triangle_size = 100;
        private const float base_velocity = 50;

        /// <summary>
        /// sqrt(3) / 2
        /// </summary>
        private const float equilateral_triangle_ratio = 0.866f;

        private float thickness = 0.02f;

        public float Thickness
        {
            get => thickness;
            set
            {
                if (thickness == value)
                    return;

                thickness = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private float scaleAdjust = 1;

        public float ScaleAdjust
        {
            get => scaleAdjust;
            set
            {
                if (scaleAdjust == value)
                    return;

                scaleAdjust = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        /// <summary>
        /// Whether particle animation is paused. When paused, particle positions are not updated and draw node is not invalidated.
        /// </summary>
        public bool Paused { get; set; }

        /// <summary>
        /// Whether we should create new triangles as others expire.
        /// </summary>
        protected virtual bool CreateNewTriangles => true;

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

        private readonly BindableFloat spawnRatio = new BindableFloat(1f);

        /// <summary>
        /// The amount of triangles we want compared to the default distribution.
        /// </summary>
        public float SpawnRatio
        {
            get => spawnRatio.Value;
            set => spawnRatio.Value = value;
        }

        /// <summary>
        /// The relative velocity of the triangles. Default is 1.
        /// </summary>
        public float Velocity = 1;

        private readonly List<TriangleParticle> parts = new List<TriangleParticle>();

        private Random? stableRandom;

        private IShader shader = null!;
        private Texture texture = null!;

        /// <summary>
        /// Construct a new triangle visualisation.
        /// </summary>
        /// <param name="seed">An optional seed to stabilise random positions / attributes. Note that this does not guarantee stable playback when seeking in time.</param>
        public TrianglesV2(int? seed = null)
        {
            if (seed != null)
                stableRandom = new Random(seed.Value);
        }

        [BackgroundDependencyLoader]
        private void load(ShaderManager shaders, IRenderer renderer)
        {
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "TriangleBorder");
            texture = renderer.WhitePixel;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            spawnRatio.BindValueChanged(_ => Reset(), true);
        }

        protected override void Update()
        {
            base.Update();

            if (Paused)
                return;

            if (CreateNewTriangles)
                addTriangles(false);

            if (parts.Count == 0 || Velocity == 0)
                return;

            float drawHeight = DrawHeight;
            if (drawHeight <= 0)
                return;

            float elapsedSeconds = (float)Time.Elapsed / 1000;

            if (elapsedSeconds == 0)
                return;

            // Since position is relative, the velocity needs to scale inversely with DrawHeight.
            float invDrawHeight = 1f / drawHeight;
            float movedDistance = -elapsedSeconds * Velocity * base_velocity * invDrawHeight;
            float bottomOffset = triangle_size * scaleAdjust * equilateral_triangle_ratio * invDrawHeight;

            var span = CollectionsMarshal.AsSpan(parts);
            int removeCount = 0;

            for (int i = 0; i < span.Length; i++)
            {
                ref var particle = ref span[i];
                float newY = particle.Position.Y + Math.Max(0.5f, particle.SpeedMultiplier) * movedDistance;

                if (newY + bottomOffset < 0)
                {
                    removeCount++;
                    continue;
                }

                particle.Position.Y = newY;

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

            parts.Clear();
            addTriangles(true);
        }

        protected int AimCount { get; private set; }

        private void addTriangles(bool randomY)
        {
            // Limited by the maximum size of QuadVertexBuffer for safety.
            const int max_triangles = ushort.MaxValue / (IRenderer.VERTICES_PER_QUAD + 2);

            AimCount = (int)Math.Clamp(DrawWidth * 0.02f * SpawnRatio, 1, max_triangles);

            int currentCount = parts.Count;

            if (AimCount - currentCount == 0)
                return;

            for (int i = 0; i < AimCount - currentCount; i++)
                parts.Add(createTriangle(randomY));

            Invalidate(Invalidation.DrawNode);
        }

        private TriangleParticle createTriangle(bool randomY)
        {
            TriangleParticle particle = CreateTriangle();

            float y = 1;

            if (randomY)
            {
                // since triangles are drawn from the top - allow them to be positioned a bit above the screen
                float maxOffset = triangle_size * ScaleAdjust * equilateral_triangle_ratio / DrawHeight;
                y = Interpolation.ValueAt(nextRandom(), -maxOffset, 1f, 0f, 1f);
            }

            particle.Position = new Vector2(nextRandom(), y);

            return particle;
        }

        /// <summary>
        /// Creates a triangle particle with a random speed multiplier.
        /// </summary>
        /// <returns>The triangle particle.</returns>
        protected virtual TriangleParticle CreateTriangle()
        {
            const float std_dev = 0.16f;
            const float mean = 0.5f;

            float u1 = 1 - nextRandom(); //uniform(0,1] random floats
            float u2 = 1 - nextRandom();
            float randStdNormal = MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Sin(2.0f * MathF.PI * u2); // random normal(0,1)
            float speedMultiplier = MathF.Max(mean + std_dev * randStdNormal, 0.1f); // random normal(mean,stdDev^2)

            return new TriangleParticle { SpeedMultiplier = speedMultiplier };
        }

        private float nextRandom() => (float)(stableRandom?.NextDouble() ?? RNG.NextSingle());

        protected override DrawNode CreateDrawNode() => new TrianglesDrawNode(this);

        private class TrianglesDrawNode : DrawNode
        {
            protected new TrianglesV2 Source => (TrianglesV2)base.Source;

            private IShader shader = null!;
            private Texture texture = null!;

            private readonly List<TriangleParticle> parts = new List<TriangleParticle>();

            private Vector2 triangleSize;

            private Vector2 size;
            private float thickness;
            private float texelSize;
            private Axes clampAxes;
            private int aimCount;

            private static readonly RectangleF unit_rect = new RectangleF(0, 0, 1, 1);

            public TrianglesDrawNode(TrianglesV2 source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                shader = Source.shader;
                texture = Source.texture;
                size = Source.DrawSize;
                thickness = Source.Thickness;
                clampAxes = Source.ClampAxes;
                aimCount = Source.AimCount;
                triangleSize = new Vector2(1f, equilateral_triangle_ratio) * triangle_size * Source.ScaleAdjust;

                Vector2 origin = Vector2Extensions.Transform(Vector2.Zero, DrawInfo.Matrix);
                Vector2 bottomLeft = Vector2Extensions.Transform(new Vector2(0f, triangleSize.Y), DrawInfo.Matrix);
                texelSize = 1.5f / Vector2.Distance(origin, bottomLeft);

                parts.Clear();
                parts.AddRange(CollectionsMarshal.AsSpan(Source.parts));
            }

            private IUniformBuffer<TriangleBorderData>? borderDataBuffer;

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (aimCount == 0 || thickness == 0 || parts.Count == 0 || size.X <= 0 || size.Y <= 0)
                    return;

                borderDataBuffer ??= renderer.CreateUniformBuffer<TriangleBorderData>();
                var newBorderData = new TriangleBorderData
                {
                    Thickness = thickness,
                    TexelSize = texelSize
                };
                if (!borderDataBuffer.Data.Equals(newBorderData))
                    borderDataBuffer.Data = newBorderData;

                shader.Bind();
                shader.BindUniformBlock(@"m_BorderData", borderDataBuffer);

                float relW = triangleSize.X / size.X;
                float relH = triangleSize.Y / size.Y;
                float halfRelX = relW * 0.5f;
                float invRelX = 1f / relW;
                float invRelY = 1f / relH;
                bool clampX = (clampAxes & Axes.X) != 0;
                bool clampY = (clampAxes & Axes.Y) != 0;

                var matrix = DrawInfo.Matrix;
                Vector2 origin = Vector2Extensions.Transform(Vector2.Zero, matrix);
                Vector2 xBasis = Vector2Extensions.Transform(new Vector2(size.X, 0f), matrix) - origin;
                Vector2 yBasis = Vector2Extensions.Transform(new Vector2(0f, size.Y), matrix) - origin;

                var colour = DrawColourInfo.Colour;
                bool singleColour = colour.HasSingleColour;

                ReadOnlySpan<TriangleParticle> partsSpan = CollectionsMarshal.AsSpan(parts);

                for (int i = 0; i < partsSpan.Length; i++)
                {
                    ref readonly var particle = ref partsSpan[i];
                    float tlX = particle.Position.X - halfRelX;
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

                    RectangleF textureCoords = new RectangleF(
                        (cx - tlX) * invRelX,
                        (cy - tlY) * invRelY,
                        cw * invRelX,
                        ch * invRelY
                    );

                    var drawColour = singleColour ? colour : colour.Interpolate(new Quad(cx, cy, cw, ch));

                    renderer.DrawQuad(texture, drawQuad, drawColour, unit_rect, textureCoords: textureCoords);
                }

                shader.Unbind();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                borderDataBuffer?.Dispose();
            }
        }

        protected struct TriangleParticle
        {
            /// <summary>
            /// The position of the top vertex of the triangle.
            /// </summary>
            public Vector2 Position;

            /// <summary>
            /// The speed multiplier of the triangle.
            /// </summary>
            public float SpeedMultiplier;
        }
    }
}
