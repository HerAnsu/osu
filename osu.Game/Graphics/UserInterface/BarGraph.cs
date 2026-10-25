// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Graphics.UserInterface
{
    public partial class BarGraph : Drawable
    {
        private const int resize_duration = 250;
        private const Easing easing = Easing.InOutCubic;

        /// <summary>
        /// Manually sets the max value, if null <see cref="Enumerable.Max(IEnumerable{float})"/> is instead used
        /// </summary>
        public float? MaxValue { get; set; }

        private BarDirection direction = BarDirection.BottomToTop;

        public BarDirection Direction
        {
            get => direction;
            set
            {
                if (direction == value)
                    return;

                direction = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private osu.Framework.Graphics.Colour.ColourInfo? capColour;

        /// <summary>
        /// An optional colour drawn as a highlighted cap along the edge of each bar.
        /// </summary>
        public osu.Framework.Graphics.Colour.ColourInfo? CapColour
        {
            get => capColour;
            set
            {
                if (!capColour.HasValue && !value.HasValue)
                    return;
                if (capColour.HasValue && value.HasValue && capColour.Value.Equals(value.Value))
                    return;

                capColour = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private bool continuous;

        /// <summary>
        /// Whether the graph is rendered as a continuous smoothed filled area rather than discrete stepped bars.
        /// </summary>
        public bool Continuous
        {
            get => continuous;
            set
            {
                if (continuous == value)
                    return;

                continuous = value;
                Invalidate(Invalidation.DrawNode);
            }
        }

        private readonly BarsInfo bars = new BarsInfo();

        /// <summary>
        /// A list of floats that defines the length of each <see cref="Bar"/>
        /// </summary>
        public IEnumerable<float> Values
        {
            set
            {
                if (!value.Any())
                {
                    bars.Clear();
                    Invalidate(Invalidation.DrawNode);
                    return;
                }

                float maxLength = MaxValue ?? value.Max();

                bars.SetLengths(value.Select(v => maxLength == 0 ? 0 : Math.Max(0f, v / maxLength)).ToArray());

                animationStartTime = Clock.CurrentTime;
                animationComplete = false;
            }
        }

        private double animationStartTime;
        private bool animationComplete;

        private IShader shader = null!;
        private Texture texture = null!;

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            texture = renderer.WhitePixel;
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
        }

        protected override void Update()
        {
            base.Update();

            if (!bars.Any)
                return;

            double currentTime = Clock.CurrentTime;

            if (currentTime < animationStartTime + resize_duration)
            {
                bars.Animate(animationStartTime, currentTime);
                Invalidate(Invalidation.DrawNode);
            }
            else if (!animationComplete)
            {
                bars.FinishAnimation();
                Invalidate(Invalidation.DrawNode);

                animationComplete = true;
            }
        }

        protected override DrawNode CreateDrawNode() => new BarGraphDrawNode(this);

        private class BarGraphDrawNode : DrawNode
        {
            public new BarGraph Source => (BarGraph)base.Source;

            public BarGraphDrawNode(BarGraph source)
                : base(source)
            {
            }

            private IShader shader = null!;
            private Texture texture = null!;
            private Vector2 drawSize;
            private BarDirection direction;
            private float barBreadth;
            private osu.Framework.Graphics.Colour.ColourInfo? capColour;
            private bool continuous;

            private readonly List<float> lengths = new List<float>();

            public override void ApplyState()
            {
                base.ApplyState();

                shader = Source.shader;
                texture = Source.texture;
                drawSize = Source.DrawSize;
                direction = Source.direction;
                barBreadth = Source.bars.Breadth;
                capColour = Source.capColour;
                continuous = Source.continuous;

                lengths.Clear();
                lengths.AddRange(Source.bars.InstantaneousLengths);
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                var lengthsSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lengths);
                if (lengthsSpan.IsEmpty)
                    return;

                shader.Bind();

                var matrix = DrawInfo.Matrix;
                var colour = DrawColourInfo.Colour;

                switch (direction)
                {
                    case BarDirection.BottomToTop:
                    {
                        float actualWidth = drawSize.X * barBreadth;
                        if (actualWidth != 0)
                        {
                            if (continuous && lengthsSpan.Length >= 2)
                            {
                                float stepX = drawSize.X / (lengthsSpan.Length - 1);
                                bool hasPrev = false;
                                int prevIndex = -1;
                                Vector2 tPrevTR = Vector2.Zero;
                                Vector2 tPrevBR = Vector2.Zero;
                                Vector2 tPrevCapBR = Vector2.Zero;

                                for (int i = 0; i < lengthsSpan.Length - 1; i++)
                                {
                                    float l0 = lengthsSpan[i];
                                    float l1 = lengthsSpan[i + 1];

                                    if (l0 <= 0.0001f && l1 <= 0.0001f)
                                    {
                                        hasPrev = false;
                                        continue;
                                    }

                                    float x0 = i * stepX;
                                    float x1 = (i + 1) * stepX;

                                    float h0 = Math.Clamp(drawSize.Y * l0, 0f, drawSize.Y);
                                    float h1 = Math.Clamp(drawSize.Y * l1, 0f, drawSize.Y);

                                    float y0 = drawSize.Y - h0;
                                    float y1 = drawSize.Y - h1;

                                    Vector2 tTL;
                                    Vector2 tBL;

                                    if (hasPrev && prevIndex == i - 1)
                                    {
                                        tTL = tPrevTR;
                                        tBL = tPrevBR;
                                    }
                                    else
                                    {
                                        tTL = Vector2Extensions.Transform(new Vector2(x0, y0), matrix);
                                        tBL = Vector2Extensions.Transform(new Vector2(x0, drawSize.Y), matrix);
                                    }

                                    Vector2 tTR = Vector2Extensions.Transform(new Vector2(x1, y1), matrix);
                                    Vector2 tBR = Vector2Extensions.Transform(new Vector2(x1, drawSize.Y), matrix);

                                    renderer.DrawQuad(
                                        texture,
                                        new Quad(tTL, tTR, tBL, tBR),
                                        colour);

                                    if (capColour.HasValue && (h0 > 0.5f || h1 > 0.5f))
                                    {
                                        Vector2 tCapBL;
                                        if (hasPrev && prevIndex == i - 1)
                                            tCapBL = tPrevCapBR;
                                        else
                                            tCapBL = Vector2Extensions.Transform(new Vector2(x0, Math.Min(drawSize.Y, y0 + 1.5f)), matrix);

                                        Vector2 tCapBR = Vector2Extensions.Transform(new Vector2(x1, Math.Min(drawSize.Y, y1 + 1.5f)), matrix);

                                        renderer.DrawQuad(
                                            texture,
                                            new Quad(tTL, tTR, tCapBL, tCapBR),
                                            capColour.Value);

                                        tPrevCapBR = tCapBR;
                                    }

                                    tPrevTR = tTR;
                                    tPrevBR = tBR;
                                    prevIndex = i;
                                    hasPrev = true;
                                }
                            }
                            else
                            {
                                float renderWidth = Math.Max(actualWidth, 1.0f);
                                for (int i = 0; i < lengthsSpan.Length; i++)
                                {
                                    float length = lengthsSpan[i];
                                    if (length == 0) continue;

                                    float barHeight = Math.Max(drawSize.Y * length, 1.5f);
                                    Vector2 topLeft = new Vector2(i * actualWidth, drawSize.Y - barHeight);

                                    renderer.DrawQuad(
                                        texture,
                                        new Quad(
                                            Vector2Extensions.Transform(topLeft, matrix),
                                            Vector2Extensions.Transform(new Vector2(topLeft.X + renderWidth, topLeft.Y), matrix),
                                            Vector2Extensions.Transform(new Vector2(topLeft.X, topLeft.Y + barHeight), matrix),
                                            Vector2Extensions.Transform(new Vector2(topLeft.X + renderWidth, topLeft.Y + barHeight), matrix)
                                        ),
                                        colour);

                                    if (capColour.HasValue && barHeight > 2.0f)
                                    {
                                        renderer.DrawQuad(
                                            texture,
                                            new Quad(
                                                Vector2Extensions.Transform(topLeft, matrix),
                                                Vector2Extensions.Transform(new Vector2(topLeft.X + renderWidth, topLeft.Y), matrix),
                                                Vector2Extensions.Transform(new Vector2(topLeft.X, topLeft.Y + 2.0f), matrix),
                                                Vector2Extensions.Transform(new Vector2(topLeft.X + renderWidth, topLeft.Y + 2.0f), matrix)
                                            ),
                                            capColour.Value);
                                    }
                                }
                            }
                        }
                        break;
                    }

                    case BarDirection.TopToBottom:
                    {
                        float barWidth = drawSize.X * barBreadth;
                        if (barWidth != 0)
                        {
                            barWidth = Math.Max(barWidth, 1.5f);
                            for (int i = 0; i < lengthsSpan.Length; i++)
                            {
                                float length = lengthsSpan[i];
                                if (length == 0) continue;

                                float barHeight = Math.Max(drawSize.Y * length, 1.5f);
                                Vector2 topLeft = new Vector2(i * barWidth, 0);

                                renderer.DrawQuad(
                                    texture,
                                    new Quad(
                                        Vector2Extensions.Transform(topLeft, matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X, topLeft.Y + barHeight), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y + barHeight), matrix)
                                    ),
                                    colour);
                            }
                        }
                        break;
                    }

                    case BarDirection.LeftToRight:
                    {
                        float barHeight = drawSize.Y * barBreadth;
                        if (barHeight != 0)
                        {
                            barHeight = Math.Max(barHeight, 1.5f);
                            for (int i = 0; i < lengthsSpan.Length; i++)
                            {
                                float length = lengthsSpan[i];
                                if (length == 0) continue;

                                float barWidth = Math.Max(drawSize.X * length, 1.5f);
                                Vector2 topLeft = new Vector2(0, i * barHeight);

                                renderer.DrawQuad(
                                    texture,
                                    new Quad(
                                        Vector2Extensions.Transform(topLeft, matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X, topLeft.Y + barHeight), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y + barHeight), matrix)
                                    ),
                                    colour);
                            }
                        }
                        break;
                    }

                    case BarDirection.RightToLeft:
                    {
                        float barHeight = drawSize.Y * barBreadth;
                        if (barHeight != 0)
                        {
                            barHeight = Math.Max(barHeight, 1.5f);
                            for (int i = 0; i < lengthsSpan.Length; i++)
                            {
                                float length = lengthsSpan[i];
                                if (length == 0) continue;

                                float barWidth = Math.Max(drawSize.X * length, 1.5f);
                                Vector2 topLeft = new Vector2(drawSize.X - barWidth, i * barHeight);

                                renderer.DrawQuad(
                                    texture,
                                    new Quad(
                                        Vector2Extensions.Transform(topLeft, matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X, topLeft.Y + barHeight), matrix),
                                        Vector2Extensions.Transform(new Vector2(topLeft.X + barWidth, topLeft.Y + barHeight), matrix)
                                    ),
                                    colour);
                            }
                        }
                        break;
                    }
                }

                shader.Unbind();
            }
        }

        private class BarsInfo
        {
            public bool Any => Count > 0;

            public int Count { get; private set; }

            public float Breadth { get; private set; }

            public List<float> InstantaneousLengths { get; } = new List<float>();

            private readonly List<float> initialLengths = new List<float>();
            private readonly List<float> finalLengths = new List<float>();

            public void Clear() => SetLengths(Array.Empty<float>());

            public void SetLengths(float[] newLengths)
            {
                int newCount = newLengths.Length;

                for (int i = 0; i < newCount; i++)
                {
                    // If we have an old bar at this index - change it's length
                    if (i < Count)
                    {
                        initialLengths[i] = finalLengths[i];
                        finalLengths[i] = newLengths[i];

                        continue;
                    }

                    // If exceeded old bars count - add new one
                    initialLengths.Add(0);
                    finalLengths.Add(newLengths[i]);
                    InstantaneousLengths.Add(0);
                }

                // Remove excessive bars
                if (Count > newCount)
                {
                    int barsToRemove = Count - newCount;

                    initialLengths.RemoveRange(newCount, barsToRemove);
                    finalLengths.RemoveRange(newCount, barsToRemove);
                    InstantaneousLengths.RemoveRange(newCount, barsToRemove);
                }

                Count = newCount;
                Breadth = Count == 0 ? 0 : (1f / Count);
            }

            public void Animate(double animationStartTime, double currentTime)
            {
                for (int i = 0; i < Count; i++)
                    InstantaneousLengths[i] = Interpolation.ValueAt(currentTime, initialLengths[i], finalLengths[i], animationStartTime, animationStartTime + resize_duration, easing);
            }

            public void FinishAnimation()
            {
                for (int i = 0; i < Count; i++)
                    InstantaneousLengths[i] = finalLengths[i];
            }
        }
    }
}
