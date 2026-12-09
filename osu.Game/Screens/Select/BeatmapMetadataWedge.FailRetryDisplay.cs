// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Resources.Localisation.Web;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapMetadataWedge
    {
        public partial class FailRetryDisplay : CompositeDrawable
        {
            private readonly GraphDrawable retriesGraph;
            private readonly GraphDrawable failsGraph;

            private APIFailTimes? lastData;

            public APIFailTimes Data
            {
                set
                {
                    if (ReferenceEquals(lastData, value))
                        return;

                    lastData = value;
                    int[]? retries = value.Retries;
                    int[]? fails = value.Fails;

                    int retriesLength = retries?.Length ?? 0;
                    int failsLength = fails?.Length ?? 0;
                    int length = Math.Min(retriesLength, failsLength);

                    if (length == 0)
                    {
                        retriesGraph.ClearData();
                        failsGraph.ClearData();
                        return;
                    }

                    Span<int> total = length <= 128 ? stackalloc int[length] : new int[length];
                    int maximum = 0;

                    for (int i = 0; i < length; i++)
                    {
                        int sum = retries![i] + fails![i];
                        total[i] = sum;
                        if (sum > maximum)
                            maximum = sum;
                    }

                    float invMax = maximum > 0 ? 1f / maximum : 0f;

                    Span<float> retriesFloats = length <= 128 ? stackalloc float[length] : new float[length];
                    Span<float> failsFloats = failsLength <= 128 ? stackalloc float[failsLength] : new float[failsLength];

                    for (int i = 0; i < length; i++)
                        retriesFloats[i] = total[i] * invMax;

                    for (int i = 0; i < failsLength; i++)
                        failsFloats[i] = fails![i] * invMax;

                    retriesGraph.SetData(retriesFloats);
                    failsGraph.SetData(failsFloats);
                }
            }

            public FailRetryDisplay()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;

                InternalChild = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0f, 4f),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = BeatmapsetsStrings.ShowInfoPointsOfFailure,
                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                            Margin = new MarginPadding { Bottom = 4f },
                        },
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 65f,
                            Children = new[]
                            {
                                retriesGraph = new GraphDrawable { RelativeSizeAxes = Axes.Both, Y = -1f },
                                failsGraph = new GraphDrawable { RelativeSizeAxes = Axes.Both },
                            },
                        },
                    },
                };
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                retriesGraph.Colour = colours.Orange1;
                failsGraph.Colour = colours.DarkOrange2;
            }

            private partial class GraphDrawable : Drawable
            {
                private readonly float[] displayedData = new float[100];
                private readonly float[] data = new float[100];
                private bool isAnimating;

                public void ClearData()
                {
                    Array.Clear(data);
                    isAnimating = true;
                    Invalidate(Invalidation.DrawNode);
                }

                public void SetData(ReadOnlySpan<float> values)
                {
                    int copyLength = Math.Min(values.Length, data.Length);
                    values.Slice(0, copyLength).CopyTo(data);
                    if (copyLength < data.Length)
                        Array.Clear(data, copyLength, data.Length - copyLength);

                    isAnimating = true;
                    Invalidate(Invalidation.DrawNode);
                }

                private IShader shader = null!;

                [BackgroundDependencyLoader]
                private void load(ShaderManager shaders)
                {
                    shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "FastCircle");
                }

                protected override void Update()
                {
                    base.Update();

                    if (!isAnimating)
                        return;

                    bool changed = false;
                    bool stillAnimating = false;

                    for (int i = 0; i < displayedData.Length; i++)
                    {
                        float current = displayedData[i];
                        float target = (uint)i < (uint)data.Length ? data[i] : 0f;

                        if (current == target)
                            continue;

                        if (MathF.Abs(current - target) < 0.0005f)
                        {
                            displayedData[i] = target;
                            changed = true;
                        }
                        else
                        {
                            displayedData[i] = (float)Interpolation.DampContinuously(current, target, 40, Time.Elapsed);
                            if (displayedData[i] != current)
                                changed = true;

                            stillAnimating = true;
                        }
                    }

                    isAnimating = stillAnimating;

                    if (changed)
                        Invalidate(Invalidation.DrawNode);
                }

                protected override DrawNode CreateDrawNode() => new GraphDrawNode(this);

                // todo: consider integrating this with BarGraph
                // this is different from BarGraph since this displays each bar with corner radii applied.
                private class GraphDrawNode : DrawNode
                {
                    private readonly GraphDrawable source;

                    private Vector2 drawSize;
                    private float[] displayedData = null!;
                    private IShader shader = null!;
                    private IVertexBatch<TexturedVertex2D>? quadBatch;

                    public GraphDrawNode(GraphDrawable source)
                        : base(source)
                    {
                        this.source = source;
                    }

                    public override void ApplyState()
                    {
                        base.ApplyState();

                        drawSize = source.DrawSize;
                        displayedData = source.displayedData;
                        shader = source.shader;
                    }

                    protected override void Draw(IRenderer renderer)
                    {
                        base.Draw(renderer);

                        if (drawSize.X <= 0 || drawSize.Y <= 0 || displayedData == null || displayedData.Length <= 1)
                            return;

                        const float spacing_constant = 1.5f;

                        float position = 0;
                        float barWidth = drawSize.X / displayedData.Length / spacing_constant;

                        float totalSpacing = drawSize.X - barWidth * displayedData.Length;
                        float spacing = totalSpacing / (displayedData.Length - 1);

                        quadBatch ??= renderer.CreateQuadBatch<TexturedVertex2D>(displayedData.Length * 4, 1);
                        var addAction = quadBatch.AddAction;
                        var matrix = DrawInfo.Matrix;
                        var colour = DrawColourInfo.Colour;

                        shader.Bind();

                        for (int i = 0; i < displayedData.Length; i++)
                        {
                            float barHeight = MathF.Max(drawSize.Y * displayedData[i], barWidth);

                            drawBar(renderer, addAction, in matrix, in colour, position, barWidth, barHeight);

                            position += barWidth + spacing;
                        }

                        shader.Unbind();
                    }

                    private void drawBar(IRenderer renderer, Action<TexturedVertex2D> addAction, in Matrix3 matrix, in ColourInfo colour, float position, float width, float height)
                    {
                        // Since bars have corner radius, to avoid masking usage and draw all bars in a single draw call
                        // we are using FastCircle implementation.
                        // Not using FastCircle directly to minimize drawable count.

                        RectangleF drawRectangle = new RectangleF(new Vector2(position, drawSize.Y - height), new Vector2(width, height));
                        Vector4 textureRectangle = new Vector4(0, 0, drawRectangle.Width, drawRectangle.Height);
                        Quad screenSpaceDrawQuad = Quad.FromRectangle(drawRectangle) * matrix;

                        var blend = new Vector2(MathF.Min(drawRectangle.Width, drawRectangle.Height) / MathF.Min(screenSpaceDrawQuad.Width, screenSpaceDrawQuad.Height));

                        addAction(new TexturedVertex2D(renderer)
                        {
                            Position = screenSpaceDrawQuad.BottomLeft,
                            TexturePosition = new Vector2(0, drawRectangle.Height),
                            TextureRect = textureRectangle,
                            BlendRange = blend,
                            Colour = colour.BottomLeft.SRGB,
                        });
                        addAction(new TexturedVertex2D(renderer)
                        {
                            Position = screenSpaceDrawQuad.BottomRight,
                            TexturePosition = new Vector2(drawRectangle.Width, drawRectangle.Height),
                            TextureRect = textureRectangle,
                            BlendRange = blend,
                            Colour = colour.BottomRight.SRGB,
                        });
                        addAction(new TexturedVertex2D(renderer)
                        {
                            Position = screenSpaceDrawQuad.TopRight,
                            TexturePosition = new Vector2(drawRectangle.Width, 0),
                            TextureRect = textureRectangle,
                            BlendRange = blend,
                            Colour = colour.TopRight.SRGB,
                        });
                        addAction(new TexturedVertex2D(renderer)
                        {
                            Position = screenSpaceDrawQuad.TopLeft,
                            TexturePosition = Vector2.Zero,
                            TextureRect = textureRectangle,
                            BlendRange = blend,
                            Colour = colour.TopLeft.SRGB,
                        });
                    }

                    protected override void Dispose(bool isDisposing)
                    {
                        base.Dispose(isDisposing);

                        quadBatch?.Dispose();
                    }
                }
            }
        }
    }
}
